namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Alters the bytes of an armed range inside a buffer a device is about to return.
/// </summary>
/// <remarks>
/// 🔴 SEPARATE FROM THE DISK BECAUSE IT IS PURE, and this is the same line the
/// compiler drew through this adapter once already: ScsiAnswers is byte arithmetic
/// with no operating system in it, and the analyser refused to let the whole assembly
/// be called Windows only because of it. This is the same kind of code - it can be
/// decided at the owner's desk instead of on the measurement machine, so it is.
///
/// 🔴 THE RANGE IS AN ADDRESS ON THE DEVICE, and the arithmetic here is the whole
/// reason that distinction is real rather than a comment. The probe that measured the
/// mechanism inverted the first eight bytes of whatever buffer it was handing back, so
/// the same sector came out differently depending on how Windows had chopped the
/// request - a corruption no report could state as an offset, and one that would move
/// with the machine rather than with the scenario. Where the range comes from is
/// ADR-29.
///
/// THIS RUNS ON THE HOT PATH, once per operation the application performs. No
/// allocation, no logging, no locks.
/// </remarks>
public static class SectorCorruption
{
    /// <summary>
    /// Inverts every byte of the armed range that this particular request covers.
    /// </summary>
    /// <remarks>
    /// Inversion rather than a fixed fill, because it is total: every byte changes
    /// whatever it held, so a corrupted range can never happen to equal what was
    /// written. A fill would leave a device that already held the fill value looking
    /// intact, and that run would report a working injection as dead.
    ///
    /// A request that misses the range entirely leaves the buffer untouched. That is
    /// the ordinary case on a device where the application is working elsewhere, and it
    /// is what makes this fault SILENT rather than a device that returns rubbish.
    /// </remarks>
    /// <param name="buffer">The bytes about to be returned, altered in place.</param>
    /// <param name="requestOffset">Where on the device this buffer begins.</param>
    /// <param name="corruptionOffset">Where on the device the armed range begins.</param>
    /// <param name="corruptionLength">How long the armed range is.</param>
    /// <returns>
    /// How many bytes this call actually changed, which is zero for every request that
    /// misses the range.
    /// </returns>
    /// <remarks>
    /// 🔴 THE COUNT IS RETURNED RATHER THAN DERIVED, and it became necessary the moment
    /// the application under test started driving the device instead of our own probe.
    /// The armed range says what WOULD be corrupted, and a range nobody reads corrupts
    /// nothing - so a run inferring the count from the range would report a fault as
    /// proven on a device the application never opened.
    /// </remarks>
    public static long Apply(
        byte[] buffer, long requestOffset, long corruptionOffset, long corruptionLength)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        long from = Math.Max(requestOffset, corruptionOffset);
        long to = Math.Min(requestOffset + buffer.Length, corruptionOffset + corruptionLength);

        for (long at = from; at < to; at++)
        {
            buffer[at - requestOffset] ^= 0xFF;
        }

        // Never negative. A request entirely below or above the range gives to < from,
        // and a subtraction returned raw would report a miss as a negative alteration.
        return to > from ? to - from : 0;
    }
}
