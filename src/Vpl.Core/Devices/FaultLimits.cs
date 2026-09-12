namespace Vpl.Core.Devices;

/// <summary>What a scenario may ask a fault to be, and what it may not.</summary>
/// <remarks>
/// 🔴 A DIFFERENT KIND OF NUMBER FROM DeviceLimits, AND READING THEM AS THE SAME KIND
/// WOULD BE A MISTAKE IN BOTH DIRECTIONS. That one is DERIVED: the largest array the
/// runtime can allocate is the largest device this implementation can ever back, so a
/// value above it can never work anywhere, and refusing it while reading a file is
/// sound. This one is MEASURED: it is the largest delay somebody has actually watched
/// the mechanism survive. A value above it is not known to fail - it is unknown.
///
/// The project's own rule decides which way to lean. A contract may be widened safely
/// and narrowed only before release (15 section 1), and the format is not released
/// (D16). So the bound is set at the evidence and the warrant to raise it is one more
/// measurement, not an argument.
///
/// WHY THERE IS A CEILING AT ALL, rather than passing whatever a scenario asks. A delay
/// large enough that the initiator gives up stops being this fault: the session drops,
/// the disk goes away, and the run reports latency while having delivered an
/// abrupt-disconnect. That is the exact failure FaultBehaviour was written to prevent -
/// a fault behaving as a different one under the right name - and here it would be
/// invisible, because both faults look like an application that stopped making
/// progress.
/// </remarks>
public static class FaultLimits
{
    /// <summary>The smallest delay a scenario may ask latency for.</summary>
    /// <remarks>
    /// One millisecond, so that ZERO IS REFUSED rather than accepted as a no-op. A step
    /// saying "apply: latency, delayMs: 0" is asking for a fault that does nothing, and
    /// a run carrying it would arm something, report the fault as requested and prove
    /// nothing while looking complete. Inviolable rule 1 puts that on the refusal side.
    ///
    /// The variant rejected: accepting zero and letting the proof come back false. It
    /// reads as a fault that failed to take effect, which is a different finding and
    /// sends the reader to look for a broken mechanism instead of at their own file.
    /// </remarks>
    public const int SmallestLatencyDelayMs = 1;

    /// <summary>The largest delay this project has MEASURED the mechanism to survive.</summary>
    /// <remarks>
    /// 🔴 TWENTY SECONDS, AND THE NUMBER IS EVIDENCE RATHER THAN DESIGN. Measured on the
    /// test machine 2026-09-07, twice: with twenty seconds injected per device operation
    /// a small write through the file system completed after 220 seconds across eleven
    /// delayed operations, the disk stayed present and online, and the initiator never
    /// re-issued INQUIRY - so it never gave up on the session and re-established it. The
    /// negative control on the way out returned to 16 ms against a 30 ms baseline, which
    /// is what makes the whole ladder attributable to the delay rather than to a device
    /// that had degraded.
    ///
    /// ⚠️ WHAT IS NOT MEASURED, SAID PLAINLY BECAUSE THE NUMBER INVITES THE WRONG
    /// READING: where the mechanism actually breaks. Windows documents a sixty second
    /// default timeout for a disk command, so the true ceiling is probably higher than
    /// this - but "probably" is not a measurement, and the entry that would raise this
    /// constant is one more probe arm, not this sentence.
    /// </remarks>
    public const int LargestMeasuredLatencyDelayMs = 20_000;

    /// <summary>Whether a scenario may ask latency for this delay.</summary>
    /// <remarks>
    /// Takes a WIDER type than the delay is stored in, on purpose. A scenario is a file
    /// somebody typed, so a number too large for the field is a value a reader has to be
    /// able to judge - and judging it here lets the refusal complain about its SIZE
    /// rather than about its being a number at all.
    /// </remarks>
    public static bool IsLatencyDelayAllowed(long delayMs) =>
        delayMs >= SmallestLatencyDelayMs && delayMs <= LargestMeasuredLatencyDelayMs;

    /// <summary>The smallest N a scenario may write as `frequency: { oneIn: N }`.</summary>
    /// <remarks>
    /// 🔴 TWO, BECAUSE ONE ALREADY HAS A SPELLING. A fault striking every operation is
    /// what a step without the modifier means, so `oneIn: 1` would be a second way of
    /// writing something the format can already say - the same objection FaultTrigger
    /// raises against `start: true` beside `bytesWritten: 0`, and the reason the glossary
    /// entry for this modifier names it.
    ///
    /// Zero and negatives are refused by the same comparison, and there the objection is
    /// arithmetic rather than editorial: a remainder needs a positive divisor, and "one
    /// operation in zero" describes nothing.
    /// </remarks>
    public const int SmallestFrequencyOneIn = 2;

    /// <summary>The largest N a scenario may write as `frequency: { oneIn: N }`.</summary>
    /// <remarks>
    /// ⚠️ DERIVED, NOT MEASURED, AND THE DIFFERENCE MATTERS THE WAY THIS TYPE'S HEADER
    /// SAYS. It is the width of the field the value lands in, so a number above it cannot
    /// be carried by any version of this code rather than being merely untried. Refusing
    /// it while reading is therefore sound, exactly as it is for a device larger than the
    /// runtime can allocate.
    ///
    /// 🔴 NO SMALLER CEILING IS INVENTED, and the temptation is worth answering. A very
    /// large N asks for a fault that will probably never fire, which sounds like
    /// something to refuse - but how many operations a run performs depends on the
    /// application under test, so no number here could tell a pointless scenario from a
    /// deliberately rare one. The run says how many candidate operations there were and
    /// how many were struck, and a reader can see "nothing fired" for themselves. Refusing
    /// on a guess would turn a legitimate experiment away.
    /// </remarks>
    public const int LargestFrequencyOneIn = int.MaxValue;

    /// <summary>Whether a scenario may ask a fault to strike one operation in this many.</summary>
    /// <remarks>
    /// Takes a wider type than the value is stored in, for the reason its neighbour above
    /// gives: a number too large for the field is one a reader has to be able to judge,
    /// and judging it here lets the refusal complain about its size.
    /// </remarks>
    public static bool IsFrequencyOneInAllowed(long oneIn) =>
        oneIn >= SmallestFrequencyOneIn && oneIn <= LargestFrequencyOneIn;
}
