namespace Vpl.Core.Observation;

/// <summary>Which answers of the kernel are errors of a device, and what Windows calls each of them.</summary>
/// <remarks>
/// 🔴 A LIST OF WHAT IS A DEVICE'S, NOT OF WHAT IS NOT. A program meets dozens of refusals that say nothing about
/// the device: no rights, a file another program holds, a name already taken. A list of those would never be
/// finished, and every one it lacked would be shown to a person as a fault of the device.
///
/// The numbers on the right are the ones RtlNtStatusToDosError gives, which every program sees. Every fault was
/// measured under robocopy, copy, PowerShell and plain writes, on exFAT, FAT32 and NTFS (2026-12-24,
/// tools/sondy/r2-sesja/stany): a healthy device gave none of these, and nothing else came from a faulty one.
/// </remarks>
public static class DeviceErrors
{
    /// <summary>ERROR_IO_DEVICE: the device refused, for a reason of its own.</summary>
    public const int Refused = 1117;

    /// <summary>ERROR_DISK_FULL.</summary>
    public const int Full = 112;

    /// <summary>ERROR_WRITE_PROTECT.</summary>
    public const int WriteProtected = 19;

    /// <summary>ERROR_NO_SUCH_DEVICE: it was pulled out.</summary>
    public const int Gone = 433;

    /// <summary>ERROR_DEV_NOT_EXIST: the same, a moment later.</summary>
    public const int NoLongerThere = 55;

    /// <summary>ERROR_DEVICE_NOT_CONNECTED.</summary>
    public const int NotConnected = 1167;

    /// <summary>ERROR_FILE_INVALID: the volume went away under an open file.</summary>
    public const int FileNoLongerValid = 1006;

    /// <summary>ERROR_MEDIA_CHANGED.</summary>
    public const int Changed = 1110;

    /// <summary>ERROR_NOT_READY.</summary>
    public const int NotReady = 21;

    /// <summary>Every number <see cref="CodeOf"/> can give, for whoever puts them into words.</summary>
    public static IReadOnlyList<int> All { get; } =
        [Refused, Full, WriteProtected, Gone, NoLongerThere, NotConnected, FileNoLongerValid, Changed, NotReady];

    private static readonly Dictionary<uint, int> Statuses = new()
    {
        [0xC0000185] = Refused,           // STATUS_IO_DEVICE_ERROR
        [0xC000007F] = Full,              // STATUS_DISK_FULL
        [0xC00000A2] = WriteProtected,    // STATUS_MEDIA_WRITE_PROTECTED
        [0xC000000E] = Gone,              // STATUS_NO_SUCH_DEVICE
        [0xC00002B6] = Gone,              // STATUS_DEVICE_REMOVED
        [0xC00000C0] = NoLongerThere,     // STATUS_DEVICE_DOES_NOT_EXIST
        [0xC000009D] = NotConnected,      // STATUS_DEVICE_NOT_CONNECTED
        [0xC0000098] = FileNoLongerValid, // STATUS_FILE_INVALID
        [0x80000016] = Changed,           // STATUS_VERIFY_REQUIRED
        [0x8000001C] = Changed,           // STATUS_MEDIA_CHANGED
        [0xC0000013] = NotReady,          // STATUS_NO_MEDIA_IN_DEVICE
        [0xC000026E] = NotReady,          // STATUS_VOLUME_DISMOUNTED
        [0x8000000F] = NotReady,          // STATUS_DEVICE_POWERED_OFF
        [0x80000010] = NotReady,          // STATUS_DEVICE_OFF_LINE
    };

    /// <summary>The number of this error in Windows, or null when it is no error of a device.</summary>
    /// <param name="status">What the operation ended with.</param>
    public static int? CodeOf(uint status) => Statuses.TryGetValue(status, out int code) ? code : null;
}
