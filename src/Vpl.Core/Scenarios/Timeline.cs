using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>
/// Reads a scenario's timeline and says, step by step, what this version can carry
/// out and what it cannot.
/// </summary>
/// <remarks>
/// 🔴 THE REFUSALS ARE THE POINT, not the reading. A version that took the fault it
/// recognised and ignored the rest of the step would do something OTHER than the
/// scenario asks and say nothing: the signature scenario requests write-error
/// "after 4 MB, one operation in five", and a device refusing every write from the
/// start is a different experiment wearing the same name. That is inviolable rule 1
/// broken where it hurts most, because the result still looks right.
///
/// This is not a runPlan. A plan expands a scenario onto THIS machine and this run -
/// which device appears, with what identity, in what order. This only reads what the
/// scenario asked for and checks it against what the executor can deliver, which is
/// the smaller question that has to be answered first.
///
/// WHAT IT DOES NOT DO: it does not fire anything. There is no clock, no counter of
/// bytes written, and no ordering - a step marked carriable here still needs somebody
/// to decide when it happens, and today that somebody does not exist.
/// </remarks>
public static class Timeline
{
    internal const string TimelineField = "timeline";

    /// <summary>The field a step names its fault in. Public so a surface can quote it.</summary>
    public const string ApplyField = "apply";

    /// <summary>Reads every step of the timeline, in document order.</summary>
    /// <remarks>
    /// A document with no timeline reads as no steps rather than as an error. Asking
    /// for a device without faults is a legitimate scenario, and the walking skeleton
    /// already relies on it.
    ///
    /// A timeline that is there and is not a list reads as no steps too, and never reaches
    /// here from a file: the loader refuses it first, by name (ScenarioSections, ADR-60).
    /// Until 2026-11-02 `timeline: {}` ran with no fault and said nothing.
    /// </remarks>
    public static IReadOnlyList<TimelineStep> Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap map || map.Find(TimelineField) is not DocumentSequence steps)
        {
            return [];
        }

        var read = new List<TimelineStep>(steps.Items.Count);

        // 🔴 CARRIED ACROSS STEPS, WHICH IS THE ONE THING A PER STEP READER CANNOT
        // DO ON ITS OWN. bytesWritten counts from the start of the run, so a step
        // whose threshold is not past the previous one is asking for something the
        // written order cannot deliver: by the time the earlier step fires, the
        // later one is already satisfied and replaces it without ever having been
        // the device's state. Sorting the steps instead would run a file in an
        // order its author did not write, which is the failure this project keeps
        // refusing - so the step is refused and the person is told which one.
        long previousThreshold = -1;

        // 🔴 CARRIED ACROSS STEPS FOR THE SAME REASON AS THE THRESHOLD - ADR-58. Under
        // write-protect the medium accepts no bytes, so a later bytesWritten threshold
        // cannot arrive, and the only way such a step ever fired was inside the system
        // call that protects the medium: a race with the machine's speed, after which
        // the report called it active on a disk still read only.
        //
        // ⚠️ SET BY A STEP THAT NAMES THE FAULT, CARRIABLE OR NOT. A write-protect step
        // refused for something else would stop the counter the moment it is fixed, and
        // telling the person about the step after it only then is the one more run the
        // "every reason at once" rule exists to save.
        bool afterScheduleEnd = false;

        // 🔴 THE ONLY TWO FACTS FROM OUTSIDE THE TIMELINE A STEP MAY DEPEND ON - ADR-65.
        // no-space fills a volume, so it needs one, and asks for a free space no larger
        // than the device. Read once, without judging the device block, which refuses
        // its own values in its own words.
        DeviceFactsForTimeline device = DeviceSection.FactsForTimeline(document);

        foreach (DocumentNode item in steps.Items)
        {
            TimelineStep step = TimelineStepReader.Read(item, previousThreshold, afterScheduleEnd, device);
            read.Add(step);

            if (step.FaultName is { } named
                && FaultNames.TryResolve(named, out FaultKind namedKind)
                && FaultBehaviour.EndsTheSchedule(namedKind))
            {
                afterScheduleEnd = true;
            }

            // Advanced on every step whose trigger PARSED, carriable or not, because
            // the author's intent is the order they wrote. A step refused for its
            // fault name still says when it meant to happen, and comparing the next
            // one against a step further back would report a second, invented fault.
            //
            // 🔴 ADVANCED, NEVER MOVED BACK - W10. Until 2026-10-26 this followed every
            // parsed trigger, including one refused for NOT advancing, so 100, 50, 75
            // refused the 50 and then accepted the 75 against it. The schedule became
            // 100, 75, FaultSchedule.Of threw, and `run` built it with a device
            // already attached. The 75 is behind the 100, which is the comparison
            // that decides whether a step can ever be the device's state.
            if (step.Trigger is { } fired)
            {
                previousThreshold = Math.Max(previousThreshold, fired.ThresholdBytes);
            }
        }

        return read;
    }

    /// <summary>Reduces the steps this version can carry out to a schedule of switches.</summary>
    /// <remarks>
    /// 🔴 THE POINT WHERE A SCENARIO STOPS BEING A DOCUMENT. Everything the executor is
    /// ever told about the timeline passes through here and comes out as numbers - a
    /// threshold, a fault kind, its parameters. No names, no triggers it cannot evaluate,
    /// no steps it cannot run. That is what makes ADR-48's claim true rather than merely
    /// stated: the executor cannot decide anything, because by this line there is nothing
    /// left to decide.
    ///
    /// Steps that cannot run are DROPPED here and reported elsewhere, one reason each.
    /// Carrying them further would hand the executor a list it must filter, which is a
    /// decision - and the run has already told the person about every one of them.
    ///
    /// ⚠️ THE ORDER SURVIVES BECAUSE THE READER GUARANTEED IT. Thresholds strictly
    /// increase across carriable steps, so no sorting happens here and none may be added:
    /// a sort would silently accept a file the reader refuses.
    /// </remarks>
    /// <param name="steps">Every step the timeline carried, in document order.</param>
    /// <param name="seed">
    /// The scenario's seed. 🔴 IT STOPS HERE AND GOES NO FURTHER. What travels on is one
    /// mixed number per step, which the executor can use and cannot interpret - so the
    /// component carrying out the run never learns that a scenario, a seed or a step
    /// number exist. Format section 9b is what makes the mixing a contract rather than a
    /// detail, and CoordinateDraw carries the reasoning.
    /// </param>
    public static FaultSchedule ScheduleFor(IReadOnlyList<TimelineStep> steps, long seed)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var entries = new List<FaultScheduleEntry>(steps.Count);

        for (int index = 0; index < steps.Count; index++)
        {
            TimelineStep step = steps[index];

            if (step.IsCarriable && step.Trigger is { } fires)
            {
                // 🔴 THE NUMBER A PERSON READS, counted over EVERY step rather than over
                // the ones that survived. A refusal message says "step 2" about the
                // document, so a draw keyed on anything else would mean two different
                // things called the step number. It also keeps a typo local: fixing a
                // step that was refused must not move the results of the steps after it.
                int stepNumber = index + 1;

                entries.Add(new FaultScheduleEntry(
                    fires.ThresholdBytes,
                    step.Kind,
                    step.Parameters,
                    step.Frequency,
                    CoordinateDraw.KeyFor(seed, stepNumber)));
            }
        }

        return FaultSchedule.Of(entries);
    }

    /// <summary>
    /// Whether any step that can run asks the device to keep writes in a volatile cache.
    /// </summary>
    /// <remarks>
    /// 🔴 A QUESTION THE DEVICE BLOCK CANNOT ANSWER, ASKED OF THE TIMELINE ON ITS BEHALF.
    /// The fault that withholds durability is only reachable on a device that told the
    /// system it has a write cache, and the system reads that answer at login - before
    /// any schedule exists. So the plan has to carry the bit, and the plan is built from
    /// the document, of which the timeline is a part. DeviceProperties.AdvertisesWriteCache
    /// is where the answer lands. This is the one place it is computed.
    ///
    /// Carriable steps only. A step refused for a bad modifier or a parameter this
    /// version does not read will never be armed, and a device advertising a cache for a
    /// fault it will not carry would change the traffic of a run for nothing.
    /// </remarks>
    public static bool AsksForAWriteBackCache(IReadOnlyList<TimelineStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        foreach (TimelineStep step in steps)
        {
            if (step.IsCarriable && FaultBehaviour.WithholdsDurability(step.Kind))
            {
                return true;
            }
        }

        return false;
    }
}
