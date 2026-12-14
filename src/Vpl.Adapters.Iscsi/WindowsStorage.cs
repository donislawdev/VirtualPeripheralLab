using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using ObservedLayout = Vpl.Core.Devices.ObservedLayout;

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

    /// <summary>Tells Windows to answer this handle from the device, not from its cache.</summary>
    /// <remarks>
    /// 🔴 THE ONE FLAG THIS PRODUCT CANNOT DO WITHOUT, and it is here because of a
    /// measurement rather than a preference. The same content read from the same device
    /// gave 0 differing bytes through the file system and 8 through a raw sector read
    /// carrying this flag - the cache masked a fault we had injected ourselves (ADR-2).
    /// </remarks>
    private const uint FileFlagNoBuffering = 0x20000000;

    /// <summary>
    /// Alignment the buffer of an unbuffered read must satisfy.
    /// </summary>
    /// <remarks>
    /// 4096 rather than 512, because it covers both sector sizes this product supports
    /// and over aligning costs nothing on a buffer allocated once per verifying read.
    ///
    /// ⚠️ THE PROBE GOT AWAY WITHOUT THIS AND THAT IS NOT A REASON TO SKIP IT. The
    /// ADR-2 probe read into an ordinary managed array and worked, which proves the
    /// mechanism and not that an unaligned buffer is safe: Windows documents alignment
    /// as a requirement of this flag, and the failure it produces is ERROR_INVALID_
    /// PARAMETER - a failure that would read as "the unbuffered path does not work"
    /// rather than as "the buffer moved".
    /// </remarks>
    private const int UnbufferedAlignment = 4096;

    /// <summary>Highest physical drive number this adapter will look at.</summary>
    /// <remarks>
    /// A bound rather than an enumeration, and since W19 that is a measured choice rather
    /// than a missing dependency. Measured 2026-11-03 on the test machine: all sixty four
    /// numbers with no match cost 0.08 to 0.15 ms, a number with no disk behind it failing to
    /// open in under a microsecond, while listing the disk numbers through the storage
    /// management classes cost 19 to 27 ms. Named here rather than left implicit: a device
    /// that lands above this number is NOT FOUND rather than silently missed, and not found
    /// is refused by the guard.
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
    public static int FindDriveBySerial(string serial) => FindDriveBySerial(serial, lookHereFirst: -1);

    /// <summary>
    /// The same search, told where the answer was last time.
    /// </summary>
    /// <remarks>
    /// 🔴 IT OPENS HANDLES ON THE USER'S PHYSICAL DISKS, AND THE COUNT IS THE POINT.
    /// Sixty four per scan, and the scan runs after a device is put down to check that it
    /// really went. Asking the number this run already knows turns that scan into one
    /// open in the ordinary case, and the ordinary case is the one that happens on every
    /// release.
    ///
    /// ⚠️ IT IS A HINT AND NEVER AN ANSWER. A wrong or stale number falls through to the
    /// full search, because a device that moved is exactly the situation where guessing
    /// would be worst - and because the answer here decides whether a run reports the
    /// device as still attached.
    /// </remarks>
    public static int FindDriveBySerial(string serial, int lookHereFirst)
    {
        ArgumentNullException.ThrowIfNull(serial);

        if (lookHereFirst >= 0
            && lookHereFirst <= HighestDriveNumberSearched
            && TryReadSerial(lookHereFirst) is { } hinted
            && string.Equals(hinted, serial, StringComparison.Ordinal))
        {
            return lookHereFirst;
        }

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
        using SafeFileHandle handle = Open($@"\\.\PhysicalDrive{driveNumber}", GenericRead);
        return handle.IsInvalid ? null : ReadSerial(handle);
    }

    /// <summary>The unit serial number reported through an open handle, or null.</summary>
    /// <remarks>
    /// Asked of a HANDLE rather than of a number, so that an operation can ask the very handle
    /// it is about to act through - W16. A volume handle answers for the disk beneath it:
    /// measured 2026-10-28 on the test machine and on the owner's, every volume reported its
    /// disk's serial, opened with no access rights and opened for reading and writing alike.
    /// </remarks>
    private static string? ReadSerial(SafeFileHandle handle)
    {
        // STORAGE_PROPERTY_QUERY: property id 0 is the device property, query type 0
        // is the standard query. Twelve bytes covers both plus the one byte of
        // additional parameters the structure declares.
        var query = new byte[12];
        var descriptor = new byte[1024];

        bool ok = DeviceIoControl(
            handle,
            IoctlStorageQueryProperty,
            query,
            query.Length,
            descriptor,
            descriptor.Length,
            out uint written,
            IntPtr.Zero);

        return ok ? DriveIdentity.SerialFrom(descriptor, (int)written) : null;
    }

    /// <summary>
    /// Opens this run's disk by number, and hands the handle back only if it reports this
    /// run's serial.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SERIAL IS READ ON THE HANDLE THAT IS RETURNED, NOT ON ONE OPENED BEFORE IT.
    /// Checking a number and then opening it again leaves the gap W16 measured: the number
    /// can pass to another disk in between, and a second handle opened by number would
    /// reach that disk. A handle does not change which device it refers to once it is open.
    ///
    /// This is not a second rule 17 guard and must not be read as one. The guard decides
    /// whether the caller may touch the device at all, by asking our own claim. This can
    /// only refuse, and it answers something the guard cannot know: whether the number this
    /// run remembered still points at the device it found.
    /// </remarks>
    /// <exception cref="IOException">The disk could not be opened, carrying the system's code.</exception>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    private static SafeFileHandle OpenOurDrive(
        int driveNumber, string expectedSerial, uint access, uint flags, string openFailure)
    {
        SafeFileHandle handle = Open($@"\\.\PhysicalDrive{driveNumber}", access, flags);

        if (handle.IsInvalid)
        {
            // Built before the handle is released, because releasing it can overwrite the
            // error the open left behind.
            IOException failure = LastWin32AsIoException(openFailure);
            handle.Dispose();
            throw failure;
        }

        if (!DriveIdentity.IsOurs(ReadSerial(handle), expectedSerial))
        {
            handle.Dispose();
            throw new NotOurDriveException();
        }

        return handle;
    }

    /// <summary>Writes bytes to this run's disk at a sector aligned offset.</summary>
    /// <remarks>
    /// Reached ONLY through the guarded executor. The rule 17 mechanism is one object
    /// standing between the caller and this call, and it stays that way - what happens here
    /// first is <see cref="OpenOurDrive"/> refusing a disk that is no longer ours, which can
    /// narrow what the guard allowed and never widen it.
    ///
    /// A stream over the confirmed handle rather than over a path, because a stream opened
    /// by path would be a second, unconfirmed open of whatever holds the number by then.
    /// </remarks>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static void WriteRaw(int driveNumber, string expectedSerial, long offset, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        using SafeFileHandle handle = OpenOurDrive(
            driveNumber, expectedSerial, GenericRead | GenericWrite, flags: 0,
            "Opening the device for writing failed.");

        using var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 1);

        stream.Seek(offset, SeekOrigin.Begin);
        stream.Write(data, 0, data.Length);
        stream.Flush();
    }

    /// <summary>Asks the system to flush a physical drive, the way an application's Flush(true) does.</summary>
    /// <remarks>
    /// ⚠️ Flush(true) IS NOT Flush(). The stream's own Flush empties the .NET buffer and
    /// stops there - WriteRaw above calls it and sends nothing to the device. The
    /// flushToDisk form calls FlushFileBuffers, which the disk class driver turns into
    /// SYNCHRONIZE CACHE for a device that advertises a write cache. Measured 2026-09-22
    /// on a freshly opened handle, which is what this is.
    ///
    /// Reached ONLY through the guarded executor, like the write above it, and through a
    /// handle confirmed the same way.
    /// </remarks>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static void FlushRaw(int driveNumber, string expectedSerial)
    {
        using SafeFileHandle handle = OpenOurDrive(
            driveNumber, expectedSerial, GenericRead | GenericWrite, flags: 0,
            "Opening the device for a flush failed.");

        using var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 1);

        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Reads bytes back from a physical drive WITHOUT the system cache in the way.
    /// </summary>
    /// <remarks>
    /// 🔴 THE WHOLE POINT IS THE ROUTE, NOT THE BYTES. An ordinary read of this device
    /// can be answered from the system's own cache, and when it is, an injected
    /// corruption is invisible - measured on our own device: 0 differing bytes that
    /// way, 8 this way. Anything built on the assumption that a read reaches the medium
    /// is built on a measurement that came out the other way (ADR-2).
    ///
    /// Written with the raw API rather than a FileStream because the flag has to be on
    /// the handle and the buffer has to be aligned, and neither is expressible through
    /// the stream constructor.
    ///
    /// Offset and length must both be multiples of the sector size. They are NOT
    /// checked here: Windows refuses them with ERROR_INVALID_PARAMETER, which reaches
    /// the caller as a failed read carrying that code, and a second check here would
    /// invite the caller's own alignment to be dropped as redundant.
    /// </remarks>
    /// <exception cref="IOException">The device refused the read, carrying its code.</exception>
    /// <exception cref="NotOurDriveException">The disk under this number is not this run's.</exception>
    public static byte[] ReadRaw(int driveNumber, string expectedSerial, long offset, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        using SafeFileHandle handle = OpenOurDrive(
            driveNumber, expectedSerial, GenericRead, FileFlagNoBuffering,
            "Opening the device for an unbuffered read failed.");

        if (!SetFilePointerEx(handle, offset, IntPtr.Zero, FileBegin))
        {
            throw LastWin32AsIoException("Seeking to the verifying read offset failed.");
        }

        // Over allocated by one alignment and then rounded up inside the block, which
        // is the whole trick: the runtime gives no alignment guarantee and this flag
        // demands one. Plain allocation plus pointer arithmetic keeps the method free
        // of unsafe code, so the project's compiler settings do not have to change for
        // one read.
        IntPtr allocated = Marshal.AllocHGlobal(length + UnbufferedAlignment);

        try
        {
            IntPtr buffer = AlignUp(allocated, UnbufferedAlignment);

            if (!ReadFile(handle, buffer, (uint)length, out uint read, IntPtr.Zero))
            {
                throw LastWin32AsIoException("The unbuffered read failed.");
            }

            // A short read comes back as the bytes that ARRIVED rather than padded out
            // to the length asked for. Padding would hand the comparison above a buffer
            // that looks complete, and "the device returned less than it was asked for"
            // is a finding rather than a detail to smooth over.
            var result = new byte[read];
            Marshal.Copy(buffer, result, 0, (int)read);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(allocated);
        }
    }

    /// <summary>Rounds a pointer up to the next multiple of an alignment.</summary>
    private static IntPtr AlignUp(IntPtr pointer, int alignment)
    {
        long value = pointer.ToInt64();
        return new IntPtr((value + alignment - 1) & ~((long)alignment - 1));
    }

    /// <summary>The last Win32 error as an exception carrying its code.</summary>
    /// <remarks>
    /// The code has to survive the trip. The caller turns it into the delivered error
    /// code of the outcome, and evidence that says only "it failed" takes away the
    /// evaluation's ability to tell causes apart.
    /// </remarks>
    private static IOException LastWin32AsIoException(string message) =>
        new(message, Marshal.GetHRForLastWin32Error());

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

        // 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK. Time of day jumps - a machine
        // syncing at boot is the ordinary case, and QA machines are rebooted often -
        // and a jump backwards stretches this wait far past its limit while a jump
        // forwards ends it early. Neither failure looks like a clock problem: one
        // reads as a hang, the other as a device that never appeared.
        Stopwatch elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < timeout)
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
    ///
    /// 🔴 THE PARSE ITSELF LIVES IN <see cref="InitiatorSessionList"/> AND THAT MOVE HAS
    /// A REASON. Until 2026-09-03 it matched the printed LABELS, which are translated,
    /// so it found nothing on any machine whose interface language is not English and
    /// released devices without ever logging them out. A defect reachable only by running
    /// the tool in another language is a defect nothing guards, so the part that can be
    /// wrong now sits where a test can reach it without a machine at all.
    /// </remarks>
    public static string? FindSessionId(string targetName)
    {
        ArgumentNullException.ThrowIfNull(targetName);

        (int code, string output) = Run("iscsicli.exe", "SessionList");
        if (code != 0)
        {
            return null;
        }

        return InitiatorSessionList.SessionIdFor(output, targetName);
    }

    /// <summary>
    /// The volume path for a partition on this physical drive, if there is one.
    /// </summary>
    /// <remarks>
    /// 🔴 A VOLUME PATH RATHER THAN A DRIVE LETTER, and that is measured rather than
    /// stylistic. Windows does NOT give a drive letter to a partition with no file
    /// system on REMOVABLE media - measured 2026-08-23 on the test machine, where the
    /// identical scenario with removable set to false was formatted successfully and
    /// the removable one waited for a letter that never came. Since this product is
    /// about removable media, a letter is not something creation can wait for.
    ///
    /// The volume itself does exist. The same measurement showed the partition
    /// carrying an access path of the form \\?\Volume{...}\ with an empty file
    /// system - so there is something to format, and only the naming was missing.
    ///
    /// Volumes are enumerated and matched by DISK NUMBER through the storage stack,
    /// so a volume belonging to somebody else's disk answers with their number and is
    /// skipped. Nothing here trusts a name, a size or a shape.
    ///
    /// 🔴 AND THE NUMBER ALONE IS NOT ENOUGH - W16. A number our device let go of passes to
    /// the next disk attached, measured 2026-10-28, so a volume is ours only when its own
    /// handle also reports this run's serial (<see cref="DriveIdentity"/>).
    /// </remarks>
    public static string? FindVolumePath(int driveNumber, string expectedSerial) =>
        FindVolumePath(driveNumber, expectedSerial, out _);

    /// <summary>
    /// The volume path on this drive, and whether looking for it failed outright.
    /// </summary>
    /// <remarks>
    /// 🔴 "NO VOLUME HERE" AND "COULD NOT LOOK" ARE DIFFERENT ANSWERS AND THEY SEND THE
    /// READER SOMEWHERE DIFFERENT. The loop ends the same way for both, so without the
    /// second answer a person whose volume enumeration broke is told the file system was
    /// not created, and goes looking at their scenario.
    ///
    /// The caller that waits also needs it: waiting thirty seconds for a volume to appear
    /// makes sense while volumes can be listed at all, and is pure delay once they cannot.
    /// </remarks>
    public static string? FindVolumePath(int driveNumber, string expectedSerial, out bool enumerationFailed)
    {
        enumerationFailed = false;

        // Long enough for the guid form this enumeration returns plus room to spare.
        // A name that does not fit comes back as ERROR_FILENAME_EXCED_RANGE, which the
        // check below reports as a failed enumeration rather than as an absent volume.
        var name = new StringBuilder(VolumeNameCapacity);
        IntPtr search = FindFirstVolumeW(name, name.Capacity);

        // 🔴 BOTH INVALID FORMS, NOT ONLY MINUS ONE. The documented failure value is
        // INVALID_HANDLE_VALUE, and a zero here would have been walked with as if it
        // were a live enumeration.
        if (search == new IntPtr(-1) || search == IntPtr.Zero)
        {
            enumerationFailed = true;
            return null;
        }

        try
        {
            do
            {
                string path = name.ToString();
                if (VolumeSitsOnDisk(path, driveNumber, expectedSerial))
                {
                    return path;
                }
            }
            while (FindNextVolumeW(search, name, name.Capacity));

            // 🔴 RUNNING OUT OF VOLUMES AND FAILING TO LOOK LOOK IDENTICAL FROM HERE, and
            // they call for opposite repairs. The loop ends the same way for both, so
            // without this the person is told the file system was not created when what
            // really happened is that enumerating volumes broke - and they go looking at
            // their scenario. Anything other than "no more files" is a failure.
            // ⚠️ REPORTED, NEVER THROWN. This method is called by the teardown, and an
            // exception from there abandons the steps that follow - which is the exact
            // defect the teardown was rewritten to remove. A failed enumeration is an
            // answer the caller can act on; a thrown one is a device left attached.
            enumerationFailed = Marshal.GetLastWin32Error() != ErrorNoMoreFiles;
        }
        finally
        {
            FindVolumeClose(search);
        }

        return null;
    }

    /// <summary>The kernel's name of a volume, from the path FindVolumePath gives, or null when the system does not say.</summary>
    /// <remarks>
    /// QueryDosDevice takes the volume's guid name without the \\?\ prefix and the trailing
    /// separator, and answers with the device the kernel names its files by.
    /// </remarks>
    public static string? DeviceNameOf(string volumePath)
    {
        ArgumentNullException.ThrowIfNull(volumePath);

        const string Prefix = @"\\?\";
        string name = volumePath.StartsWith(Prefix, StringComparison.Ordinal) ? volumePath[Prefix.Length..] : volumePath;
        name = name.TrimEnd('\\');

        var target = new char[VolumeNameCapacity];
        uint written = QueryDosDeviceW(name, target, (uint)target.Length);

        if (written == 0)
        {
            return null;
        }

        // A list of strings, each ended by a zero. The first is the device.
        int end = Array.IndexOf(target, '\0');
        return end > 0 ? new string(target, 0, end) : null;
    }

    /// <summary>The error that means an enumeration finished normally.</summary>
    private const int ErrorNoMoreFiles = 18;

    /// <summary>Characters reserved for one volume name.</summary>
    private const int VolumeNameCapacity = 260;

    /// <summary>Whether this volume's storage lives on the given physical drive, and that drive is ours.</summary>
    /// <remarks>
    /// The trailing separator has to come off before opening: the path with it is a
    /// directory, the path without it is the device. Opening the wrong one fails in a
    /// way that reads as "no such volume".
    ///
    /// The serial is asked last and only of a volume that already matched by number, so a
    /// lookup costs one more query rather than one per volume on the machine.
    /// </remarks>
    private static bool VolumeSitsOnDisk(string volumePath, int driveNumber, string expectedSerial)
    {
        string device = volumePath.TrimEnd('\\');

        using SafeFileHandle handle = Open(device, 0);
        if (handle.IsInvalid)
        {
            return false;
        }

        // Room for the header and one extent. One is enough for our devices, which
        // carry a single partition, and asking about the first is the honest limit of
        // the question being asked.
        var buffer = new byte[ExtentsBufferBytes];

        bool ok = DeviceIoControl(
            handle, IoctlVolumeGetVolumeDiskExtents,
            null!, 0, buffer, buffer.Length, out _, IntPtr.Zero);

        if (!ok)
        {
            return false;
        }

        uint extentCount = BitConverter.ToUInt32(buffer, 0);
        uint diskNumber = BitConverter.ToUInt32(buffer, FirstExtentOffset);
        long extentLength = BitConverter.ToInt64(buffer, FirstExtentOffset + ExtentLengthOffset);

        // 🔴 A LENGTH OF ZERO IS NOT A VOLUME YET. Measured 2026-08-23: the first
        // volume the system registers for a freshly attached removable device answers
        // with our disk number and an extent of zero bytes at offset zero. The real
        // volume, with the partition's offset and size, appears about a second later.
        // Taking the first answer means formatting something that is not there.
        return extentCount > 0 && diskNumber == driveNumber && extentLength > 0
            && DriveIdentity.IsOurs(ReadSerial(handle), expectedSerial);
    }

    /// <summary>
    /// Where the first extent begins inside VOLUME_DISK_EXTENTS.
    /// </summary>
    /// <remarks>
    /// 🔴 EIGHT, NOT FOUR, AND THE DIFFERENCE COST A LIVE RUN. The header is one
    /// DWORD, but an extent begins with a DWORD followed by two 64 bit values, so it
    /// aligns to eight and the array starts there. Reading from four returns the
    /// padding, every volume answers zero, and that looks exactly like "no volume is
    /// on our disk".
    /// </remarks>
    private const int FirstExtentOffset = 8;

    /// <summary>Where a single extent keeps its length, counted from its own start.</summary>
    private const int ExtentLengthOffset = 16;

    /// <summary>Header plus one extent, which is all this asks for.</summary>
    private const int ExtentsBufferBytes = 32;

    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolumeW(StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextVolumeW(IntPtr search, StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindVolumeClose(IntPtr search);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern uint QueryDosDeviceW(string deviceName, [Out] char[] targetPath, uint max);

    /// <summary>
    /// Creates a file system on a volume, and says whether it actually happened.
    /// </summary>
    /// <remarks>
    /// 🔴 THROUGH THE STORAGE MANAGEMENT CLASSES RATHER THAN FormatEx, and that is a
    /// measurement rather than a preference - ADR-26, corrected 2026-08-23.
    ///
    /// FormatEx needs no package and REQUIRES A DRIVE LETTER. Measured: it refuses a
    /// volume path, and it refuses it on a FIXED disk too, so the letter is the
    /// obstacle rather than removability. Windows does not give a letter to a
    /// partition with no file system on removable media, and this product is about
    /// removable media - so waiting for a letter waits forever. MSFT_Volume.Format
    /// works on the volume, which exists from about a second after the device
    /// attaches.
    ///
    /// THE INJECTION ARGUMENT SURVIVES THE CHANGE. Every value here travels as a
    /// typed CIM property, so no command text is assembled out of anything a scenario
    /// carries. volumeLabel comes from a scenario file and has no validation - in a
    /// diskpart script a newline inside it would be extra commands, and here it is a
    /// string property and nothing else.
    ///
    /// The query asks for ALL volumes and the match is made in code. A WQL filter
    /// would mean building a query string containing a path, which is the shape this
    /// method exists to avoid, even though the path is one we generated ourselves.
    /// </remarks>
    public static bool FormatVolume(string volumePath, string fileSystem, string? label)
    {
        ManagementObject? volume = FindVolume(volumePath);
        if (volume is null)
        {
            return false;
        }

        using (volume)
        {
            // 🔴 THE FAILURE HERE USED TO LEAVE THE PROCESS THROUGH THE TOP. Asking the
            // provider for parameters or invoking a method throws when the management
            // service is in a bad state, and nothing on the way out caught it: the
            // exception passed through creating a device, through the command, and into
            // an entry point with no handler - abandoning a device that already existed
            // and was already attached. Not creating a file system is a failure the
            // caller already knows how to report.
            try
            {
                using ManagementBaseObject arguments = volume.GetMethodParameters("Format");
                arguments["FileSystem"] = fileSystem;
                arguments["FileSystemLabel"] = label ?? string.Empty;

                // Quick rather than full. A full format writes every sector, which on a
                // device whose whole purpose is injected faults would be a long run of
                // exactly the operations under test.
                arguments["Full"] = false;
                arguments["Force"] = true;

                using ManagementBaseObject result = volume.InvokeMethod("Format", arguments, null);

                // Zero is success. Anything else is a status code, and treating a missing
                // value as success would report a formatted device on every failure.
                return result?["ReturnValue"] is uint code && code == 0;
            }
            catch (Exception failure) when (IsManagementFailure(failure))
            {
                return false;
            }
        }
    }

    /// <summary>Whether a failure came from the management service rather than from us.</summary>
    /// <remarks>
    /// 🔴 THREE TYPES, NOT ONE, AND THE OTHER TWO ARE THE POINT. Catching only the
    /// management exception reads as complete and is not: connecting to a scope throws
    /// an access failure when the account may not, and a COM failure when the service
    /// itself is unwell. Both used to travel all the way out.
    ///
    /// Named rather than repeated in each catch clause, so the three stay one list.
    /// </remarks>
    private static bool IsManagementFailure(Exception failure) =>
        failure is ManagementException or UnauthorizedAccessException or COMException;

    /// <summary>
    /// The file system a volume really carries, or null when it has none.
    /// </summary>
    /// <remarks>
    /// 🔴 ASKED AFTER FORMATTING RATHER THAN ASSUMED. The scenario vocabulary
    /// distinguishes FAT12 from FAT16 and no formatting interface takes either - the
    /// width follows the volume size. So a scenario asking for FAT12 on a large
    /// enough device gets FAT16, and without this the tool would report having
    /// delivered what was asked for.
    ///
    /// This is inviolable rule 1 where the product is most tempted to skip it: the
    /// operation SUCCEEDED and still did not do quite what the scenario said.
    /// </remarks>
    public static string? ReadFileSystemName(string volumePath)
    {
        using ManagementObject? volume = FindVolume(volumePath);
        if (volume is null)
        {
            return null;
        }

        // 🔴 FileSystem, NOT FileSystemType. The type property is a numeric enum and
        // reporting it puts "16" in a field whose whole job is to name the file system
        // - measured 2026-08-23 on the first live run through this path.
        string? name = volume["FileSystem"]?.ToString();

        // Windows reports an unformatted volume as "Unknown" rather than as nothing.
        // Passing that through would put the word Unknown in a report where the
        // honest answer is that there is no file system.
        if (string.IsNullOrWhiteSpace(name)
            || name.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return name;
    }

    /// <summary>
    /// Dismounts a volume so the device under it can be released.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED, NOT PRECAUTIONARY. The first live run that successfully created a
    /// file system then reported "released": false - Windows had mounted the new
    /// volume and would not let the device go while it held it. Creating a file
    /// system is exactly what makes releasing harder, so the two belong together.
    ///
    /// A failure here is not fatal and is not reported as a separate complaint: the
    /// release that follows VERIFIES whether the device actually went away, and that
    /// check is the one that tells the truth. Reporting a failed dismount as well
    /// would name the same fact twice.
    ///
    /// 🔴 A FORCED DISMOUNT INVALIDATES EVERY HANDLE OPEN ON THE VOLUME, which makes this the
    /// most dangerous call in the teardown if it lands on the wrong disk - and the teardown
    /// runs after the application, which is the longest a number has to pass to another disk.
    /// So the serial is asked of the handle the dismount then goes through (W16).
    /// </remarks>
    public static bool DismountVolume(string volumePath, string expectedSerial)
    {
        string device = volumePath.TrimEnd('\\');

        using SafeFileHandle handle = Open(device, GenericRead | GenericWrite);
        if (handle.IsInvalid || !DriveIdentity.IsOurs(ReadSerial(handle), expectedSerial))
        {
            return false;
        }

        return DeviceIoControl(
            handle, FsctlDismountVolume, null!, 0, null!, 0, out _, IntPtr.Zero);
    }

    private const uint FsctlDismountVolume = 0x00090020;
    private const uint GenericWrite = 0x40000000;

    /// <summary>
    /// Writes everything the file system holds in memory for a volume of ours to the device, now.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED, NOT PRECAUTIONARY - 2026-12-01, the no-space proof on NTFS. Deleting the ballast
    /// right before the teardown left NTFS metadata dirty in the cache, and two releases out of three
    /// failed: the volume vetoed the device's removal on behalf of the System process (Kernel-PnP 225,
    /// MSiSCSI 116), and a minute later the system reported a delayed write of $Mft as lost (Ntfs 50).
    /// FlushFileBuffers on a VOLUME handle writes every file's data and the file system's metadata,
    /// so nothing is left for the lazy writer to hold the volume for.
    ///
    /// 🔴 THE SERIAL IS ASKED OF THE HANDLE THE FLUSH GOES THROUGH, as for the dismount above (W16).
    /// A flush destroys nothing, and it still makes somebody else's disk do work this tool was never
    /// pointed at - inviolable rule 17.
    ///
    /// Reported, never thrown: it runs on the way to a release, and an exception there abandons the
    /// steps that follow.
    /// </remarks>
    /// <returns>Whether the flush reached the volume, false also when the volume is not ours.</returns>
    public static bool FlushVolume(string volumePath, string expectedSerial)
    {
        string device = volumePath.TrimEnd('\\');

        using SafeFileHandle handle = Open(device, GenericRead | GenericWrite);
        if (handle.IsInvalid || !DriveIdentity.IsOurs(ReadSerial(handle), expectedSerial))
        {
            return false;
        }

        return FlushFileBuffers(handle);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushFileBuffers(SafeFileHandle handle);

    /// <summary>
    /// Whether a drive letter is free right now, asked before anything is created.
    /// </summary>
    /// <remarks>
    /// 🔴 ASKED EARLY SO THE REFUSAL IS CHEAP AND THE MESSAGE IS GOOD. Without it, a
    /// scenario naming a letter somebody else's disk holds would create a device, log in
    /// an iSCSI session, format a volume, and only then be told 42002 by the storage
    /// layer - leaving a person with a status code and a device to clean up.
    ///
    /// ⚠️ IT IS NOT A GUARANTEE AND MUST NOT BE READ AS ONE. Between this answer and the
    /// assignment, any process on the machine can take the letter - a memory card, a
    /// mapped network drive, another tool. That race is real, it is why the assignment
    /// still handles "already in use", and neither check replaces the other.
    ///
    /// Every letter currently in use appears here, including ones held by an empty card
    /// reader or a disconnected network drive, because those hold the letter just as
    /// firmly as a disk with files on it.
    /// </remarks>
    public static bool IsDriveLetterFree(char letter)
    {
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.Name.Length > 0
                && char.ToUpperInvariant(drive.Name[0]) == char.ToUpperInvariant(letter))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the partition on a disk a drive letter, either a named one or any free one.
    /// </summary>
    /// <remarks>
    /// 🔴 THE TWO ARGUMENTS ARE MUTUALLY EXCLUSIVE AND THE DOCUMENTATION SAYS SO - giving
    /// both produces Invalid Parameter. So this sets exactly one of them and leaves the
    /// other untouched rather than passing a neutral value, because "not specified" and
    /// "specified as false" are not obviously the same thing to the provider.
    ///
    /// The status codes are the provider's own and they are worth keeping whole rather
    /// than collapsing into a boolean: 42002 says the letter is taken, 42007 says it is
    /// not a letter at all, 40001 says this process may not do it. Those are three
    /// different repairs for the person reading the report.
    ///
    /// The query asks for every partition and matches in code, for the same reason
    /// FormatVolume does: a WQL filter would mean building a query string around a value.
    /// </remarks>
    /// <returns>
    /// The provider's status code, or null when the partition could not be found at all -
    /// which is a different failure from any code it could have returned.
    /// </returns>
    public static uint? AssignDriveLetter(int driveNumber, string expectedSerial, char? letter)
    {
        using ManagementObject? partition = FindPartition(driveNumber, expectedSerial);
        if (partition is null)
        {
            return null;
        }

        try
        {
            using ManagementBaseObject arguments =
                partition.GetMethodParameters("AddAccessPath");

            if (letter is { } named)
            {
                // "E:" rather than "E:\". The documentation says the trailing backslash
                // is not required, and the shorter form has one less thing to get wrong.
                arguments["AccessPath"] = named + ":";
            }
            else
            {
                arguments["AssignDriveLetter"] = true;
            }

            using ManagementBaseObject result =
                partition.InvokeMethod("AddAccessPath", arguments, null);

            // A missing return value is a failure rather than a success. Reading it as
            // zero would report an assigned letter on every call that answered nothing.
            return result?["ReturnValue"] as uint? ?? UnknownAssignmentFailure;
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return UnknownAssignmentFailure;
        }
    }

    /// <summary>
    /// A status code of our own, for a failure the provider has no code for.
    /// </summary>
    /// <remarks>
    /// Chosen outside the documented range - the provider uses 0 to 5 and the 40000 and
    /// 42000 bands - so it can never be mistaken for one of its answers.
    /// </remarks>
    public const uint UnknownAssignmentFailure = 99999;

    /// <summary>
    /// Takes a drive letter away from the partition on a disk.
    /// </summary>
    /// <remarks>
    /// 🔴 IT EXISTS BECAUSE OF A MEASUREMENT, not because the design called for it. On
    /// 2026-09-01 a scenario asking for a named letter failed with status 42012 - "cannot
    /// assign multiple drive letters to a partition" - which means Windows had already
    /// given the volume one of its own choosing before we asked. A tool that only ever
    /// ADDS an access path cannot honour a scenario naming a letter, because by the time
    /// it asks, the partition is already spoken for. Since W18 it also takes away the letter
    /// Windows gave a device whose scenario asked for none.
    ///
    /// ⚠️ 42012 IS NOT IN THE AddAccessPath RETURN TABLE. It is in the storage
    /// management API's common return codes, one page away. Reading only the method's
    /// own documented list would have left this as an unexplained number.
    /// </remarks>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? RemoveDriveLetter(int driveNumber, string expectedSerial, char letter)
    {
        using ManagementObject? partition = FindPartition(driveNumber, expectedSerial);
        if (partition is null)
        {
            return null;
        }

        try
        {
            using ManagementBaseObject arguments =
                partition.GetMethodParameters("RemoveAccessPath");

            arguments["AccessPath"] = letter + ":";

            using ManagementBaseObject result =
                partition.InvokeMethod("RemoveAccessPath", arguments, null);

            return result?["ReturnValue"] as uint? ?? UnknownAssignmentFailure;
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return UnknownAssignmentFailure;
        }
    }

    /// <summary>Mounts the partition on a disk in an empty folder as well - ADR-64.</summary>
    /// <remarks>
    /// The same method as a letter, with a folder for the access path. The trailing separator is
    /// written because the AddAccessPath reference asks for one on a folder, though the m1 probe
    /// measured both forms accepted.
    /// </remarks>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? AddMountPath(int driveNumber, string expectedSerial, string folder) =>
        ChangeFolderAccessPath("AddAccessPath", driveNumber, expectedSerial, folder);

    /// <summary>Takes the folder access path off the partition on a disk - ADR-64.</summary>
    /// <returns>The provider's status code, or null when the partition was not found.</returns>
    public static uint? RemoveMountPath(int driveNumber, string expectedSerial, string folder) =>
        ChangeFolderAccessPath("RemoveAccessPath", driveNumber, expectedSerial, folder);

    /// <summary>Whether the partition on a disk carries this folder among its access paths, read back.</summary>
    /// <remarks>Read back rather than echoed, for the reason ReadDriveLetter gives: the mount can have failed.</remarks>
    public static bool CarriesMountPath(int driveNumber, string expectedSerial, string folder)
    {
        using ManagementObject? partition = FindPartition(driveNumber, expectedSerial);

        if (partition?["AccessPaths"] is not string[] paths)
        {
            return false;
        }

        string wanted = Path.TrimEndingDirectorySeparator(folder);
        return paths.Any(path => string.Equals(Path.TrimEndingDirectorySeparator(path), wanted, StringComparison.OrdinalIgnoreCase));
    }

    private static uint? ChangeFolderAccessPath(string method, int driveNumber, string expectedSerial, string folder)
    {
        using ManagementObject? partition = FindPartition(driveNumber, expectedSerial);
        if (partition is null)
        {
            return null;
        }

        try
        {
            using ManagementBaseObject arguments = partition.GetMethodParameters(method);
            arguments["AccessPath"] = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;

            using ManagementBaseObject result = partition.InvokeMethod(method, arguments, null);
            return result?["ReturnValue"] as uint? ?? UnknownAssignmentFailure;
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return UnknownAssignmentFailure;
        }
    }

    /// <summary>
    /// The drive letter a disk's partition actually carries, or null when it has none.
    /// </summary>
    /// <remarks>
    /// 🔴 READ BACK RATHER THAN ECHOED, and for the same reason the file system name is:
    /// with "auto" nobody knows the answer in advance, and with a named letter the
    /// assignment can have failed. A report repeating what was asked for would state the
    /// wrong thing on exactly the runs where it matters.
    ///
    /// The property is Char16 and is NULL when unassigned. It arrives here as a char, as
    /// a number, or as nothing at all depending on how the provider marshals it, so all
    /// three are handled and a zero character counts as no letter.
    /// </remarks>
    public static char? ReadDriveLetter(int driveNumber, string expectedSerial)
    {
        using ManagementObject? partition = FindPartition(driveNumber, expectedSerial);

        object? value = partition?["DriveLetter"];

        char letter = value switch
        {
            char c => c,
            ushort u => (char)u,
            _ => '\0',
        };

        return letter == '\0' ? null : letter;
    }

    /// <summary>The storage management object for the first partition of this run's disk, or null.</summary>
    /// <remarks>
    /// Null for a failed query and for a disk that is not ours alike, which its callers read
    /// as "no partition" - the right answer for both, since neither leaves a letter to touch.
    /// </remarks>
    private static ManagementObject? FindPartition(int driveNumber, string expectedSerial)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using ManagementObject? disk = FindDisk(scope, driveNumber, expectedSerial);
            return disk is null ? null : FindPartitionOf(scope, driveNumber, disk);
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return null;
        }
    }

    /// <summary>The first partition on a disk already confirmed as ours, or null when it has none.</summary>
    /// <remarks>
    /// 🔴 MATCHED TO THE DISK OBJECT, NOT ONLY TO ITS NUMBER - W16. A partition carries the
    /// number of the disk it sits on and the path of that disk, and the path is the one this
    /// run's disk object answered with when its serial was confirmed. Measured 2026-10-28:
    /// only the partition of our disk carried our disk's path, and asking the disk object for
    /// its partitions directly cost about three times as much (109 to 116 ms warm, 574 cold,
    /// against 34 to 41 ms for this one query) for the same binding.
    ///
    /// Throws when the query fails rather than answering null. Both callers catch, and only
    /// one of them collapses the failure - the other one has to tell it apart.
    /// </remarks>
    private static ManagementObject? FindPartitionOf(ManagementScope scope, int driveNumber, ManagementObject disk)
    {
        if (disk["Path"] is not string diskPath || diskPath.Length == 0)
        {
            return null;
        }

        using var searcher = new ManagementObjectSearcher(
            scope, new ObjectQuery("SELECT * FROM MSFT_Partition"));

        // The collection is disposable too and was never released. One leaked
        // enumeration per lookup, on a path called once per created device and again
        // per release, is small and is exactly the kind of small that adds up on a
        // machine somebody leaves a test suite running on.
        using ManagementObjectCollection matches = searcher.Get();

        foreach (ManagementBaseObject found in matches)
        {
            var candidate = (ManagementObject)found;

            if (candidate["DiskNumber"] is uint number && number == (uint)driveNumber
                && string.Equals(candidate["DiskId"] as string, diskPath, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }

            candidate.Dispose();
        }

        return null;
    }

    /// <summary>Turns the system's read only attribute on or off for one disk.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE HALF OF write-protect THAT ACTUALLY BITES, and the split is
    /// measured rather than designed. The write protect bit the target sets in its
    /// MODE SENSE answer makes the medium SAY it is protected, and Get-Disk believes
    /// it - but writes keep landing, because a mounted volume decided whether it was
    /// read only when it mounted and never asks again. Measured on 2026-09-06: twenty
    /// nine writes reached the medium across two runs with that bit set, surviving a
    /// UNIT ATTENTION, a forced rescan, an offline and online cycle, and a drive letter
    /// removed and re added. This attribute refuses on the first attempt.
    ///
    /// SetAttributes rather than the Set-Disk cmdlet, and that is not a stylistic
    /// choice. The cmdlet was measured first, and "a cmdlet works" is a different claim
    /// from "the method this code calls works" - so the method and its parameter name
    /// were read out of Get-CimClass and measured on their own arm. Return value 0,
    /// read back True, an application write refused with ERROR_WRITE_PROTECT 19, and
    /// reversible.
    ///
    /// Reached ONLY through the guarded executor, like the raw write above, and like it the
    /// disk object it acts through has to report this run's serial first. 🔴 THIS IS THE
    /// CALL W16 CAUGHT ON A FOREIGN DISK: the teardown took the attribute off a disk that had
    /// taken our number after our device went, because the object was found by number alone.
    /// </remarks>
    /// <returns><c>true</c> when the system accepted the change.</returns>
    public static bool SetDiskReadOnly(int driveNumber, string expectedSerial, bool readOnly)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using ManagementObject? disk = FindDisk(scope, driveNumber, expectedSerial);
            if (disk is null)
            {
                return false;
            }

            using ManagementBaseObject arguments = disk.GetMethodParameters("SetAttributes");
            arguments["IsReadOnly"] = readOnly;

            using ManagementBaseObject result = disk.InvokeMethod("SetAttributes", arguments, null);

            // Zero is success for this family of methods, the same convention the format
            // and access path calls already read. Anything else is reported as a refusal
            // rather than swallowed - a fault the system declined to apply must not be
            // described as armed.
            return result["ReturnValue"] is uint status && status == 0;
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return false;
        }
    }

    /// <summary>Asks the system whether it now holds this disk as read only.</summary>
    /// <remarks>
    /// 🔴 A SECOND QUESTION, NOT A RESTATEMENT OF THE FIRST. SetDiskReadOnly returns
    /// what the call answered; this returns what the system believes afterwards, and a
    /// report may only rest on the second. The difference is the one this project
    /// already paid for on hardware, where a release reported success without asking
    /// and left a disk attached.
    ///
    /// Null when the disk cannot be found or the storage service cannot be reached,
    /// which is deliberately not false. "I could not ask" and "the answer is no" call
    /// for different sentences, and collapsing them would let an unreachable service
    /// read as a fault that failed to arm.
    /// </remarks>
    public static bool? ReadDiskIsReadOnly(int driveNumber, string expectedSerial)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using ManagementObject? disk = FindDisk(scope, driveNumber, expectedSerial);
            if (disk is null)
            {
                return null;
            }

            return disk["IsReadOnly"] as bool?;
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return null;
        }
    }

    /// <summary>The storage object for this run's disk, or null when the number holds no disk of ours.</summary>
    /// <remarks>
    /// Shared by every method that acts on a disk object so that they cannot come to
    /// disagree about which disk they mean. Reaching the end of the enumeration without a
    /// match is an answer, and it is told apart from a failure to enumerate by the caller's
    /// catch rather than by a value that means both.
    ///
    /// 🔴 THE NUMBER FINDS A CANDIDATE AND THE SERIAL DECIDES - W16. A disk that took our
    /// number after our device went answers to the number exactly as ours did, and an
    /// operation on it is an operation on somebody else's disk. Measured 2026-10-28: the
    /// management classes report our serial exactly as the descriptor does, and pad other
    /// devices' serials with spaces, which <see cref="DriveIdentity.IsOurs"/> allows for.
    ///
    /// EVERY OBJECT FETCHED AND FILTERED HERE, NOT A WHERE CLAUSE, and the same holds for the
    /// partition and volume lookups. Measured 2026-11-03 on the test machine (W19, R16): the
    /// filtered query cost what the full one did for disks and partitions (21 to 40 ms either
    /// way) and more for volumes (54 to 72 ms against 45 to 59), because the time goes to the
    /// connection and the provider rather than to the objects. ⚠️ Measured with one disk and
    /// four volumes - a machine with hundreds of volumes has not been measured.
    /// </remarks>
    private static ManagementObject? FindDisk(ManagementScope scope, int driveNumber, string expectedSerial)
    {
        using var searcher = new ManagementObjectSearcher(
            scope, new ObjectQuery("SELECT * FROM MSFT_Disk"));

        using ManagementObjectCollection found = searcher.Get();

        foreach (ManagementBaseObject disk in found)
        {
            var candidate = (ManagementObject)disk;

            if (candidate["Number"] is uint number && number == (uint)driveNumber
                && DriveIdentity.IsOurs(candidate["SerialNumber"] as string, expectedSerial))
            {
                return candidate;
            }

            candidate.Dispose();
        }

        return null;
    }

    /// <summary>What the system reports for a disk, or that it could not be asked.</summary>
    /// <remarks>
    /// 🔴 DOES NOT GO THROUGH FindPartition, AND THAT IS THE POINT OF THIS METHOD. That
    /// helper collapses a failed query into null, which its callers correctly read as "no
    /// partition". Here the difference matters: a device with no partition is a finding
    /// about the device, while a query that failed is a finding about this tool, and the
    /// caller has three answers precisely so the two never merge. This is the same
    /// distinction W5 drew for the volume list.
    ///
    /// THE STYLE IS NAMED THE WAY AN OPERATOR SEES IT. The stored value is a number and
    /// zero is documented as Unknown, but every tool a reader will compare this against
    /// prints RAW for it. A report using the other word would send somebody looking for
    /// a difference that is not there. An unrecognised number stays null rather than
    /// being guessed at.
    ///
    /// A number that holds no disk of ours is "could not be asked" rather than an empty
    /// layout: the layout of whatever disk answers instead would be evidence about the wrong
    /// medium (W16).
    /// </remarks>
    public static ObservedLayout ReadObservedLayout(int driveNumber, string expectedSerial)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using ManagementObject? disk = FindDisk(scope, driveNumber, expectedSerial);
            if (disk is null)
            {
                return ObservedLayout.Unknown;
            }

            string? style = StyleName(disk["PartitionStyle"]);

            using ManagementObject? partition = FindPartitionOf(scope, driveNumber, disk);

            // No match is an answer rather than a failure: this disk carries no partition
            // the system will admit to.
            return partition is null
                ? ObservedLayout.Read(style, null, null)
                : ObservedLayout.Read(style, AsLong(partition["Offset"]), AsLong(partition["Size"]));
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            return ObservedLayout.Unknown;
        }
    }

    /// <summary>The partition style under the name every operator tool prints for it.</summary>
    private static string? StyleName(object? value)
    {
        ushort style = value switch
        {
            ushort raw => raw,
            uint raw when raw <= ushort.MaxValue => (ushort)raw,
            int raw when raw is >= 0 and <= ushort.MaxValue => (ushort)raw,
            _ => ushort.MaxValue,
        };

        return style switch
        {
            0 => "RAW",
            1 => "MBR",
            2 => "GPT",
            _ => null,
        };
    }

    /// <summary>A management value as a signed length, or null when it is not one.</summary>
    private static long? AsLong(object? value) => value switch
    {
        ulong raw when raw <= long.MaxValue => (long)raw,
        long raw => raw,
        uint raw => raw,
        int raw => raw,
        _ => null,
    };

    /// <summary>The storage management object for a volume path, or null.</summary>
    private static ManagementObject? FindVolume(string volumePath)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(
                scope, new ObjectQuery("SELECT * FROM MSFT_Volume"));

            // The collection is disposable too and was never released. One leaked
            // enumeration per lookup, on a path called once per created device and again
            // per release, is small and is exactly the kind of small that adds up on a
            // machine somebody leaves a test suite running on.
            using ManagementObjectCollection matches = searcher.Get();

            foreach (ManagementBaseObject found in matches)
            {
                var candidate = (ManagementObject)found;
                string? path = candidate["Path"]?.ToString();

                if (string.Equals(path, volumePath, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }

                candidate.Dispose();
            }
        }
        catch (Exception failure) when (IsManagementFailure(failure))
        {
            // The management service can be unavailable, and that is a failure to
            // create the file system rather than a crash. The caller reports it.
            return null;
        }

        return null;
    }

    /// <summary>How long a Windows tool may take before this run stops waiting for it.</summary>
    /// <remarks>
    /// 🔴 THE LIMIT EXISTS BECAUSE THE CALLER IS SOMETIMES THE CLEANUP PATH. Releasing a
    /// device logs a session out by running one of these tools, so a tool that hangs -
    /// and the initiator does hang when its service is in a bad state - used to hang the
    /// release, and a release that never finishes leaves the device attached. An
    /// unbounded wait inside cleanup is the one place where patience is the failure.
    ///
    /// Thirty seconds rather than a measured number, and saying so plainly is better
    /// than implying a measurement: it matches the attach timeout this adapter already
    /// uses, and every tool called here answers in well under a second when the machine
    /// is healthy. It bounds a failure, it does not pace a success.
    /// </remarks>
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Runs a Windows tool and returns its exit code and combined output.</summary>
    /// <remarks>
    /// Every argument passed through here is a constant or a value this tool itself
    /// generated - an address of our own loopback, an IQN we composed. NOTHING from a
    /// scenario file reaches a command line, which is what keeps the six input
    /// surfaces away from process creation.
    ///
    /// 🔴 BOTH STREAMS ARE READ AT ONCE AND THAT IS NOT TIDINESS. Reading one to the end
    /// and then the other deadlocks whenever the child fills the pipe buffer of the one
    /// not being read: it blocks writing, we block reading, and neither ever moves. The
    /// buffer is a few kilobytes, so one chatty driver warning on standard error is
    /// enough. Started before the wait, awaited after it, which is the shape that has no
    /// such window.
    ///
    /// A failure to start comes back as a RESULT rather than an exception, because every
    /// caller already handles a non-zero code and none of them handles being thrown
    /// through - least of all the cleanup path, where an exception would abandon the
    /// remaining steps.
    /// </remarks>
    public static (int ExitCode, string Output) Run(string fileName, params string[] arguments) =>
        Run(ToolTimeout, fileName, arguments);

    /// <summary>The same, with the limit named by the caller.</summary>
    /// <remarks>
    /// Exists for the tests: the limit is what K02 is about, and a test waiting thirty seconds
    /// for it would be a test nobody runs. Every caller in the product goes through the
    /// overload above.
    ///
    /// 🔴 THE LIMIT COVERS THE OUTPUT TOO, NOT ONLY THE EXIT - K02. A tool that leaves a child
    /// of its own holding our pipes has exited while its output has not ended, and reading
    /// that output to its end waited for the child, with no limit at all. Neither tool called
    /// here starts such a child, so this bounds a failure nobody has seen rather than one
    /// that happens - the same footing the limit itself stands on.
    /// </remarks>
    internal static (int ExitCode, string Output) Run(TimeSpan limit, string fileName, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        // 🔴 REFUSED RATHER THAN SEARCHED FOR - S04. The caller is elevated and the search
        // path a bare name goes through starts with the directories a planted file can sit
        // in, so a tool missing from the system directory is a tool this run does not start.
        if (ResolveSystemTool(fileName) is not { } fullPath)
        {
            return (-1, NotInSystemDirectoryMarker);
        }

        Stopwatch elapsed = Stopwatch.StartNew();

        var info = new ProcessStartInfo(fullPath)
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

        Process? process;
        try
        {
            process = Process.Start(info);
        }
        catch (Win32Exception exception)
        {
            // The tool is not there, or this account may not start it. Both are things
            // the caller reports; neither is a reason to end the run from here.
            return (-1, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return (-1, exception.Message);
        }

        if (process is null)
        {
            return (-1, string.Empty);
        }

        using (process)
        {
            Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
            Task<string> standardError = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(limit))
            {
                // Killed with its children, because the tools called here start helpers
                // of their own and an orphan holding our pipes would keep the reads
                // below waiting for a process nobody is watching any more.
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It exited between the wait giving up and the kill. Nothing to do.
                }
                catch (Win32Exception)
                {
                    // Access to the process was refused. The run continues and reports
                    // the timeout, which is the fact the caller needs either way.
                }

                return (-1, TimedOutMarker);
            }

            // The output gets what is left of the same limit. Both reads end the moment the
            // tool exits in every normal case, so this waits for nothing then - and a pipe
            // still held open by a child the tool left behind is a tool this run stops
            // waiting for, exactly like one that never exited.
            TimeSpan left = limit - elapsed.Elapsed;
            if (!Task.WaitAll([standardOutput, standardError], left > TimeSpan.Zero ? left : TimeSpan.Zero))
            {
                return (-1, TimedOutMarker);
            }

            return (process.ExitCode, standardOutput.Result + standardError.Result);
        }
    }

    /// <summary>What the combined output says when this run stopped waiting for a tool.</summary>
    /// <remarks>
    /// A marker rather than a translated sentence, because this string is EVIDENCE that
    /// travels into the initiator transcript, not a message shown on its own. The tool's
    /// own wording for the failure comes from the message catalogue at the surface.
    /// </remarks>
    internal const string TimedOutMarker = "(timed out)";

    /// <summary>What the combined output says when a tool was not started because it is not where it belongs.</summary>
    /// <remarks>Evidence for the transcript, like the marker above.</remarks>
    internal const string NotInSystemDirectoryMarker = "(not in the system directory, not started)";

    /// <summary>The full path to a Windows tool, or null when it is not in the system directory.</summary>
    /// <remarks>
    /// 🔴 A BARE NAME IS RESOLVED THROUGH THE SEARCH PATH, AND THE WORKING DIRECTORY IS
    /// ON IT. That makes a file dropped next to a scenario a candidate for being run as
    /// sc.exe, which is a door this tool has no reason to leave open when the real
    /// location is known.
    ///
    /// 🔴 NO FALLBACK TO THE BARE NAME SINCE W16 (S04), and that reverses a choice this
    /// comment used to defend. The fallback was meant for a machine laying its system files
    /// out unusually, and it reopened the same door on exactly that machine, in a process
    /// with administrator rights. Every tool called here ships in the system directory of
    /// every supported Windows, so a missing one is reported as a failed call - which every
    /// caller already handles - rather than looked for somewhere a stranger can put it.
    /// </remarks>
    private static string? ResolveSystemTool(string fileName)
    {
        string directory = Environment.SystemDirectory;

        if (directory.Length == 0)
        {
            return null;
        }

        string full = Path.Combine(directory, fileName);
        return File.Exists(full) ? full : null;
    }

    /// <summary>Opens a device handle, or an invalid one when it cannot be opened.</summary>
    /// <remarks>
    /// 🔴 A REAL SAFE HANDLE RATHER THAN A CLASS HOLDING A POINTER, and on this path the
    /// difference is not academic. These handles are opened on the USER'S PHYSICAL DISKS,
    /// sixty four of them per scan, and the scan runs every half second for up to thirty
    /// while a device is waited for. The wrapper this replaces had no critical finaliser,
    /// no protection against the handle being recycled underneath it, and it threw the
    /// result of closing away.
    ///
    /// A safe handle is closed by the runtime even when nothing disposes it, and it is
    /// kept alive across the call by the marshaller - so a handle cannot be collected
    /// while the operating system is still using it, which is a window a plain pointer
    /// leaves open.
    /// </remarks>
    private static SafeFileHandle Open(string path, uint access) =>
        Open(path, access, flags: 0);

    private static SafeFileHandle Open(string path, uint access, uint flags) =>
        CreateFileW(
            path, access, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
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
        SafeFileHandle device,
        uint controlCode,
        byte[] inBuffer,
        int inBufferSize,
        byte[] outBuffer,
        int outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFilePointerEx(
        SafeFileHandle file,
        long distanceToMove,
        IntPtr newFilePointer,
        uint moveMethod);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(
        SafeFileHandle file,
        IntPtr buffer,
        uint bytesToRead,
        out uint bytesRead,
        IntPtr overlapped);

    private const uint FileBegin = 0;
}
