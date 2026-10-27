namespace Vpl.Core.Devices;

/// <summary>One entry of a fault schedule: when to switch, and to what.</summary>
/// <remarks>
/// Carries no name and no trigger shape. By the time a step reaches here it has been
/// reduced to numbers the executor can act on without knowing what a scenario is - which
/// is the whole point of the schedule existing as a separate thing from the timeline.
///
/// 🔴 A DRAW KEY RATHER THAN A SEED, AND THAT IS WHY THE SEED STOPS HERE. The core mixes
/// the scenario's seed with the step's number into one value; the executor mixes that
/// with an operation index and compares. So the executor gets a number it can use and
/// cannot interpret - it never learns that a seed exists, which is the same boundary
/// ADR-48 draws for the thresholds beside it.
/// </remarks>
public readonly record struct FaultScheduleEntry(
    long ThresholdBytes,
    FaultKind Kind,
    FaultParameters Parameters,
    FaultFrequency Frequency,
    ulong DrawKey)
{
    /// <summary>An entry whose fault strikes every operation it can.</summary>
    /// <remarks>
    /// ⚠️ NOT A CONVENIENCE THAT HIDES A DECISION, and it is worth saying which of those
    /// two this is. Striking every operation is what a step without the modifier MEANS,
    /// so the value left out here is the true default rather than an unset field. And the
    /// draw key it leaves at zero is unreachable: the draw returns before touching it
    /// whenever the frequency is Always, so there is no state in which a forgotten key
    /// could quietly decide anything.
    /// </remarks>
    public FaultScheduleEntry(long thresholdBytes, FaultKind kind, FaultParameters parameters)
        : this(thresholdBytes, kind, parameters, FaultFrequency.Always, 0UL)
    {
    }
}

/// <summary>
/// The immutable list of fault switches a device is to perform, by byte count.
/// </summary>
/// <remarks>
/// 🔴 THE CORE DECIDES, THE EXECUTOR COMPARES - ADR-48. Architecture 2c says the executor
/// carries out and never decides, and evaluating a trigger looks like deciding. It is not,
/// once the decision has been made in advance and frozen into data: the executor holds a
/// list of "at this many bytes, become this", compares a counter against the next
/// threshold, and switches. It chooses nothing, reads no file and knows no fault names.
///
/// The precedent is in this codebase already. DeviceLayout computes the corruption range
/// in the core and the hot path only applies it; the comment there says the executor "does
/// not get a vote". This is the same shape with a list instead of one pair of numbers.
///
/// 🔴 WHY NOT A CALLBACK, WHICH WOULD BE THE OBVIOUS ALTERNATIVE. A callback would put
/// somebody else's code on a path that runs tens of thousands of times per copied file and
/// may not allocate or block (architecture 15b). Worse, it would move the moment of
/// decision to whenever that code happened to run. Data cannot be late.
///
/// 🔴 WHY NOT A POLLING PUMP, WHICH WAS MEASURED RATHER THAN ARGUED ABOUT. A separate
/// thread reading the counter every 100 ms overshot the threshold by 157 KB at the paced
/// rate of the probe, and the arithmetic "interval times rate" predicts that within about
/// twenty percent. At the unpaced rates measured on the same machine - 28.8 and 53.6 KB per
/// millisecond - a 100 ms pump overshoots by 2.9 to 5.4 MB, while the signature scenario
/// spaces its thresholds 3 and 4 MB apart. The pump would skip a step of the preset
/// entirely and report success. Catalogue section 3h.4.
///
/// ⚠️ THE FLOOR IS NOT ZERO AND CANNOT BE. A command is known to have crossed the
/// threshold only once it has been served, so the smallest possible overshoot is the
/// payload of that one command plus whatever is already in flight - measured at 11 to 18
/// KB. That is a property of counting accepted bytes, not a defect, and the report says
/// the count at which each switch actually happened rather than the one that was asked for.
/// </remarks>
public sealed class FaultSchedule
{
    private FaultSchedule(IReadOnlyList<FaultScheduleEntry> entries) => Entries = entries;

    /// <summary>A device that is to behave normally for its whole life.</summary>
    public static FaultSchedule Empty { get; } = new([]);

    /// <summary>The switches to perform, in the order they happen.</summary>
    /// <remarks>
    /// Thresholds strictly increase. That is guaranteed by the reader, which refuses a
    /// timeline whose steps do not advance, and asserted here so that a second caller
    /// cannot quietly build a schedule the executor's single forward index cannot run.
    /// </remarks>
    public IReadOnlyList<FaultScheduleEntry> Entries { get; }

    /// <summary>Whether this schedule asks the device to do anything at all.</summary>
    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Whether the first switch happens before the application writes anything.</summary>
    /// <remarks>
    /// Asked by the run rather than computed there, because "armed at start" is the case
    /// the three earlier faults were proved with and the reports still describe it.
    /// </remarks>
    public bool StartsArmed => Entries.Count > 0 && Entries[0].ThresholdBytes == 0;

    /// <summary>Builds a schedule from switches already known to be in order.</summary>
    /// <exception cref="ArgumentException">
    /// The thresholds do not strictly increase, or an entry follows one that ends the schedule.
    /// </exception>
    public static FaultSchedule Of(IReadOnlyList<FaultScheduleEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].ThresholdBytes < 0)
            {
                throw new ArgumentException(
                    "A fault schedule threshold may not be negative.", nameof(entries));
            }

            if (i > 0 && entries[i].ThresholdBytes <= entries[i - 1].ThresholdBytes)
            {
                // 🔴 A THROW RATHER THAN A REFUSAL, BECAUSE THIS IS NOT A PERSON'S MISTAKE.
                // The scenario reader already answers a badly ordered timeline with a
                // message naming the step. Reaching here means a caller inside the product
                // built a schedule by hand, and an executor running it would apply the
                // later entry and never the earlier one - silently, because a forward
                // index cannot go back. Failing loudly is the only honest option left.
                //
                // ⚠️ UNTIL 2026-10-26 THE FIRST SENTENCE ABOVE WAS FALSE FOR ONE SHAPE: the
                // reader let 100, 50, 75 through and this line was reached from a file (W10).
                // TimelineTests.EveryTimelineTheReaderAcceptsBuildsASchedule now asks the
                // reader for exactly this guarantee instead of trusting the sentence.
                throw new ArgumentException(
                    "Fault schedule thresholds must strictly increase.", nameof(entries));
            }

            if (i > 0 && FaultBehaviour.EndsTheSchedule(entries[i - 1].Kind))
            {
                // 🔴 THROWN FOR THE SAME REASON AS THE LINE ABOVE - ADR-58. The reader refuses
                // a step after write-protect with a sentence naming it, so reaching here means
                // a schedule built by hand inside the product. An executor running it would
                // either never reach the later entry or reach it inside the system call that
                // protects the medium, and then report it active on a disk still read only.
                throw new ArgumentException(
                    "Nothing may follow a fault that ends the schedule.", nameof(entries));
            }
        }

        return entries.Count == 0 ? Empty : new FaultSchedule([.. entries]);
    }
}
