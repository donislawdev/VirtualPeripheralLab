namespace Vpl.Core.Devices;

/// <summary>
/// Which parts of a fresh device have to be cleared before it is usable.
/// </summary>
/// <remarks>
/// 🔴 THIS EXISTS BECAUSE OF A MEASUREMENT, and the measurement is counter intuitive
/// enough that the next reader will assume it is unnecessary work.
///
/// A device that has never been written to does NOT appear to Windows as blank. It
/// appears as an MBR disk carrying a partition, with a drive letter, and creating a
/// partition on it is refused. Neither refreshing the host storage cache nor a
/// diskpart rescan clears that - only a WRITE does. The remembered layout is not
/// keyed by device identity either: a different serial number, a different target
/// name, even a different unique id leave it exactly where it was.
///
/// So creating a device necessarily writes to it, and a slice described as "creates
/// an empty device and writes nothing" would be untrue. The device ends up empty of
/// STRUCTURE - no partition table, no file system - and that is a different claim.
///
/// Zeroes are also the reason this does not light the constraint about generated
/// content: masking and redaction come before any generator of data that LOOKS real,
/// and zeroes are the opposite of that.
/// </remarks>
public static class DeviceLayout
{
    /// <summary>
    /// How much is cleared at each end of the device.
    /// </summary>
    /// <remarks>
    /// One mebibyte, which covers the master boot record, the primary partition table
    /// and the alignment gap in front of the first partition at the start, and the
    /// backup partition table at the end. Chosen to match what the measured fix -
    /// a diskpart clean - is understood to touch.
    ///
    /// ⚠️ UNDERSTOOD, not measured. The measurement showed that a diskpart clean works
    /// and that nothing short of a write does. It did NOT show that zeroing these two
    /// ranges is equivalent to what that command does. Equivalence is a claim this
    /// project has to earn on the measurement machine, and until it does, this comment
    /// is the honest state of it.
    /// </remarks>
    public const long ClearedBytesAtEachEnd = 1024 * 1024;

    /// <summary>
    /// Byte ranges a freshly created device must have written over, in order.
    /// </summary>
    /// <remarks>
    /// Returns ONE range covering everything when the device is too small to have two
    /// distinct ends. Two overlapping ranges would write the middle twice, and on a
    /// device with an injected write fault that is two chances to fail where the
    /// scenario asked for one.
    /// </remarks>
    public static IReadOnlyList<(long Offset, long Length)> RangesToClear(long sizeBytes)
    {
        if (sizeBytes <= 0)
        {
            return [];
        }

        if (sizeBytes <= ClearedBytesAtEachEnd * 2)
        {
            return [(0, sizeBytes)];
        }

        return
        [
            (0, ClearedBytesAtEachEnd),
            (sizeBytes - ClearedBytesAtEachEnd, ClearedBytesAtEachEnd),
        ];
    }
}
