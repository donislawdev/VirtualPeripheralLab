using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Iscsi;

/// <summary>Opens a disk or a volume as a device, and asks it who it is.</summary>
[SupportedOSPlatform("windows")]
internal static class DeviceHandle
{
    /// <summary>GENERIC_READ.</summary>
    public const uint Read = 0x80000000;

    /// <summary>GENERIC_WRITE.</summary>
    public const uint Write = 0x40000000;

    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;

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
    public static SafeFileHandle Open(string path, uint access) =>
        Open(path, access, flags: 0);

    public static SafeFileHandle Open(string path, uint access, uint flags) =>
        CreateFileW(
            path, access, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);

    /// <summary>The unit serial number reported through an open handle, or null.</summary>
    /// <remarks>
    /// Asked of a HANDLE rather than of a number, so that an operation can ask the very handle
    /// it is about to act through - W16. A volume handle answers for the disk beneath it:
    /// measured 2026-10-28 on the test machine and on the owner's, every volume reported its
    /// disk's serial, opened with no access rights and opened for reading and writing alike.
    /// </remarks>
    public static string? SerialOf(SafeFileHandle handle)
    {
        // STORAGE_PROPERTY_QUERY: property id 0 is the device property, query type 0
        // is the standard query. Twelve bytes covers both plus the one byte of
        // additional parameters the structure declares.
        var query = new byte[12];
        var descriptor = new byte[1024];

        return Control(handle, IoctlStorageQueryProperty, query, descriptor, out int written)
            ? DriveIdentity.SerialFrom(descriptor, written)
            : null;
    }

    /// <summary>Sends one control code to whatever is behind a handle, and waits for the answer.</summary>
    /// <param name="input">What the code takes, or null when it takes nothing.</param>
    /// <param name="output">Where the answer goes, or null when there is none.</param>
    /// <param name="written">How many bytes of the answer were written.</param>
    public static bool Control(SafeFileHandle handle, uint code, byte[]? input, byte[]? output, out int written) =>
        DeviceIoControl(handle, code, input, input?.Length ?? 0, output, output?.Length ?? 0, out written, IntPtr.Zero);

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
        byte[]? inBuffer,
        int inBufferSize,
        byte[]? outBuffer,
        int outBufferSize,
        out int bytesReturned,
        IntPtr overlapped);
}
