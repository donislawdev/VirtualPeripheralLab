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

    /// <summary>
    /// The ranges to clear on a device that is given a partition table instead.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FRONT IS NOT CLEARED HERE, AND THAT IS THE POINT. Clearing existed to
    /// remove a layout Windows REMEMBERED for a device that carried none - the
    /// phantom partition that made creating one impossible. A device written with a
    /// real master boot record has no phantom to remove: sector zero says what the
    /// layout is, and zeroing it afterwards would erase the very thing the slice
    /// created.
    ///
    /// The tail is still cleared, for two reasons that are not the same. It is where
    /// a backup partition table would sit if the remembered layout was a GPT one. And
    /// it is the only remaining WRITE THAT REACHES THE FAR END of the device, which is
    /// what proves the write landed rather than that the call returned - the distinction
    /// this project paid a whole probe run to learn.
    ///
    /// ⚠️ Whether the front needed clearing at all once a real record is present is a
    /// claim to be earned on the measurement machine. Until a run confirms it, this
    /// comment is the honest state of it, exactly like the note on the constant above.
    /// </remarks>
    public static IReadOnlyList<(long Offset, long Length)> RangesToClearAfterPartitioning(
        long sizeBytes, bool willCarryAFileSystem)
    {
        // 🔴 NOTHING IS CLEARED ON A DEVICE THAT IS ABOUT TO BE FORMATTED, and this is
        // measured rather than tidy. Once a file system exists the volume is mounted,
        // and Windows refuses a raw write into the space it covers - the first live run
        // through this path reported "writing to the device failed" for exactly that.
        //
        // Nothing is lost by skipping it. Clearing exists to prove the write LANDED,
        // and creating a file system writes far more, far further in, than zeroing a
        // megabyte at the end ever did.
        if (willCarryAFileSystem)
        {
            return [];
        }

        if (sizeBytes <= 0)
        {
            return [];
        }

        // Too small to have two distinct ends means the partition table occupies the
        // only end there is. Clearing anything would erase it.
        if (sizeBytes <= ClearedBytesAtEachEnd * 2)
        {
            return [];
        }

        return [(sizeBytes - ClearedBytesAtEachEnd, ClearedBytesAtEachEnd)];
    }

    /// <summary>
    /// Which bytes silent-corruption alters on a device whose scenario named no range.
    /// </summary>
    /// <remarks>
    /// 🔴 A STAND IN, NOT A GUESS AT WHERE THE DATA IS, and the report has to say so.
    /// The catalogue gives silent-corruption a sectorRange and a pattern; the scenario
    /// format has neither yet. ADR-29 chose a named default over refusing the fault,
    /// because D11 forbids moving this one out of v1 - it is one of the two faults that
    /// the decision calls the reason the tool exists.
    ///
    /// 🔴 KEYED BY DEVICE ADDRESS, never by request boundary. The measured probe
    /// inverted the first eight bytes of each RETURNED BUFFER, which means the same
    /// sector reads differently depending on how Windows chopped the request. No report
    /// can state that as an offset, and the unverified-read rule is required to carry
    /// "offset and length of the corruption". The probe proved the mechanism - that
    /// altered bytes come back with no error - and proved nothing about its shape.
    ///
    /// THE LAST WHOLE SECTOR, for three separate reasons rather than one:
    ///   it is never the partition table, which lives at sector zero;
    ///   it sits inside the tail range a fresh device already has written over, so the
    ///     proving write reaches it without a new path;
    ///   it is counted from the REAL capacity and not the reported one, so a device
    ///     that lies about its size corrupts bytes that exist rather than bytes past
    ///     the end that are silently dropped.
    /// </remarks>
    /// <returns>The range, or <c>null</c> when the device holds no whole sector.</returns>
    public static (long Offset, long Length)? SilentCorruptionRange(long sizeBytes, int sectorBytes)
    {
        if (sizeBytes <= 0 || sectorBytes <= 0 || sizeBytes < sectorBytes)
        {
            return null;
        }

        long wholeSectors = sizeBytes / sectorBytes;
        return ((wholeSectors - 1) * sectorBytes, sectorBytes);
    }
}
