using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The narrow set of Windows facts and actions this adapter needs.
/// </summary>
/// <remarks>
/// Kept in one file so that everything platform specific is visible at once rather
/// than sprinkled through the executor. Nothing here decides anything - it answers
/// questions and performs asked for actions, and the decisions live above it.
///
/// The platform declaration sits on THIS type and on the executor, never on the
/// assembly. Marking the assembly was tried first and the compiler rejected it for a
/// good reason: ScsiAnswers is byte arithmetic with no operating system in it, and
/// declaring it Windows only would have been a false statement that also stopped its
/// tests compiling. The analyser drew the line between the pure and the impure half
/// of this adapter more sharply than the file layout did.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsStorage
{
    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;

    /// <summary>Highest physical drive number this adapter will look at.</summary>
    /// <remarks>
    /// A bound rather than an enumeration, because enumerating disks properly needs a
    /// dependency this adapter does not have. Named here rather than left implicit:
    /// a device that lands above this number is NOT FOUND rather than silently missed,
    /// and not found is refused by the guard.
    /// </remarks>
    private const int HighestDriveNumberSearched = 63;

    /// <summary>Whether this process holds administrator rights.</summary>
    /// <remarks>
    /// 🔴 Asked directly rather than inferred from a failure, and that is the whole
    /// point. Measured on the test machine: a process without these rights asking
    /// about the iSCSI service is told "Cannot find any service with service name
    /// 'MSiSCSI'" - the system claims the service DOES NOT EXIST. A tool that passed
    /// that message on would tell the user something false about their own computer.
    /// </remarks>
    public static bool IsAdministrator()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// Finds the physical drive whose unit serial number matches, or -1.
    /// </summary>
    /// <remarks>
    /// Identity is the per run serial and nothing else - decided as ADR-18. The
    /// alternatives were measured and rejected: a friendly name is what a stranger
    /// says about itself, and the field literally called a unique identifier COLLIDES
    /// between different devices because it is built from vendor, product, enumeration
    /// key and host name rather than from anything about this run.
    ///
    /// Every drive is opened for READING ONLY and only to ask for a descriptor. No
    /// handle here is ever opened for write - the writing path is separate, and it is
    /// the one the rule 17 guard stands in front of.
    ///
    /// Returns -1 when nothing matches, and -1 must be reported as "I do not know"
    /// rather than turned into a guess. A previous run's abandoned device is exactly
    /// the case that produces it.
    /// </remarks>
    public static int FindDriveBySerial(string serial)
    {
        ArgumentNullException.ThrowIfNull(serial);

        for (int number = 0; number <= HighestDriveNumberSearched; number++)
        {
            string? found = TryReadSerial(number);

            if (found is not null && string.Equals(found, serial, StringComparison.Ordinal))
            {
                return number;
            }
        }

        return -1;
    }

    /// <summary>Reads one drive's unit serial number, or null when it has none or cannot be opened.</summary>
    public static string? TryReadSerial(int driveNumber)
    {
        using SafeFileHandleWrapper handle = Open($@"\\.\PhysicalDrive{driveNumber}", GenericRead);
        if (handle.IsInvalid)
        {
            return null;
        }

        // STORAGE_PROPERTY_QUERY: property id 0 is the device property, query type 0
        // is the standard query. Twelve bytes covers both plus the one byte of
        // additional parameters the structure declares.
        var query = new byte[12];
        var descriptor = new byte[1024];

        bool ok = DeviceIoControl(
            handle.Handle,
            IoctlStorageQueryProperty,
            query,
            query.Length,
            descriptor,
            descriptor.Length,
            out _,
            IntPtr.Zero);

        if (!ok)
        {
            return null;
        }

        // Offset 24 in STORAGE_DEVICE_DESCRIPTOR is SerialNumberOffset, and zero there
        // means the device reports no serial at all. That is a real answer and not an
        // error - it is what every device we did not create looks like.
        uint serialOffset = BitConverter.ToUInt32(descriptor, 24);
        if (serialOffset == 0 || serialOffset >= descriptor.Length)
        {
            return null;
        }

        int end = (int)serialOffset;
        while (end < descriptor.Length && descriptor[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(descriptor, (int)serialOffset, end - (int)serialOffset).Trim();
    }

    /// <summary>Writes bytes to a physical drive at a sector aligned offset.</summary>
    /// <remarks>
    /// Reached ONLY through the guarded executor. This method itself checks nothing,
    /// and that is deliberate rather than an oversight: a second check here would
    /// invite the first one to be removed as redundant. The rule 17 mechanism is one
    /// object standing between the caller and this call, and it stays that way.
    /// </remarks>
    public static void WriteRaw(int driveNumber, long offset, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        using var stream = new FileStream(
            $@"\\.\PhysicalDrive{driveNumber}",
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.ReadWrite,
            bufferSize: 1,
            useAsync: false);

        stream.Seek(offset, SeekOrigin.Begin);
        stream.Write(data, 0, data.Length);
        stream.Flush();
    }

    /// <summary>
    /// Starts the iSCSI initiator service and WAITS for it to be running.
    /// </summary>
    /// <remarks>
    /// 🔴 THE WAIT IS THE POINT AND IT WAS MEASURED THE HARD WAY. Starting a service
    /// returns as soon as the request is accepted, not when the service is ready. The
    /// first live run of this adapter started the service, immediately asked the
    /// initiator to add a portal, and got nothing - the service was still coming up.
    /// The symptom was maximally misleading: the service ended up RUNNING, so every
    /// check afterwards looked healthy, and the only trace was zero portals.
    ///
    /// Polled rather than waited on properly because doing it properly needs a package
    /// this adapter does not otherwise want. The cost of polling is a few hundred
    /// milliseconds once per run, on a path that already waits for a disk to appear.
    /// </remarks>
    public static bool StartInitiatorService(TimeSpan timeout)
    {
        Run("sc.exe", "start", "MSiSCSI");

        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            (int code, string output) = Run("sc.exe", "query", "MSiSCSI");

            if (code == 0 && output.Contains("RUNNING", StringComparison.Ordinal))
            {
                return true;
            }

            Thread.Sleep(250);
        }

        return false;
    }

    /// <summary>
    /// The initiator's session id for one target name, or null when there is none.
    /// </summary>
    /// <remarks>
    /// 🔴 NEEDED BECAUSE REMOVING A PORTAL DOES NOT LOG ANYTHING OUT, measured on the
    /// first live run: the portal went away, the tool reported the device released,
    /// and the disk and the session were both still there. Logging out takes a session
    /// id and there is no way to ask for one by target name, so the list is read and
    /// matched.
    ///
    /// Parsed from a tool's printed output, which is fragile and is the honest cost of
    /// staying on one tool rather than adding a dependency. A parse that finds nothing
    /// returns null, and null means the caller reports the session as NOT cleaned up
    /// rather than assuming it was.
    /// </remarks>
    public static string? FindSessionId(string targetName)
    {
        ArgumentNullException.ThrowIfNull(targetName);

        (int code, string output) = Run("iscsicli.exe", "SessionList");
        if (code != 0)
        {
            return null;
        }

        string? candidate = null;

        foreach (string line in output.Split('\n'))
        {
            int separator = line.IndexOf(':', StringComparison.Ordinal);
            if (separator < 0)
            {
                continue;
            }

            string label = line[..separator].Trim();
            string value = line[(separator + 1)..].Trim();

            if (label.Equals("Session Id", StringComparison.OrdinalIgnoreCase))
            {
                // Remembered rather than returned. The session id comes BEFORE the
                // target name it belongs to, so it is only usable once the name that
                // follows it has been checked.
                candidate = value;
            }
            else if (label.Equals("Target Name", StringComparison.OrdinalIgnoreCase)
                     && value.Equals(targetName, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Runs a Windows tool and returns its exit code and combined output.</summary>
    /// <remarks>
    /// Every argument passed through here is a constant or a value this tool itself
    /// generated - an address of our own loopback, an IQN we composed. NOTHING from a
    /// scenario file reaches a command line, which is what keeps the six input
    /// surfaces away from process creation.
    /// </remarks>
    public static (int ExitCode, string Output) Run(string fileName, params string[] arguments)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using Process? process = Process.Start(info);
        if (process is null)
        {
            return (-1, string.Empty);
        }

        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static SafeFileHandleWrapper Open(string path, uint access) =>
        new(CreateFileW(path, access, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero));

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        IntPtr device,
        uint controlCode,
        byte[] inBuffer,
        int inBufferSize,
        byte[] outBuffer,
        int outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    private sealed class SafeFileHandleWrapper(IntPtr handle) : IDisposable
    {
        public IntPtr Handle { get; } = handle;

        public bool IsInvalid => Handle == IntPtr.Zero || Handle == new IntPtr(-1);

        public void Dispose()
        {
            if (!IsInvalid)
            {
                CloseHandle(Handle);
            }
        }
    }
}
