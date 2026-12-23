using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Core.Runs;

/// <summary>What one timeline step did while it was in force, and why it did or did not take effect.</summary>
/// <remarks>
/// 🔴 A STEP IS INJECTED WHEN IT SWITCHED AND ITS OWN COUNTERS SHOW AN EFFECT - ADR-59. Until W14
/// a run counted one fault at most, judged on the counters of the whole run, so every scenario
/// with more than one step ended with code 12 even when every step worked (R08, OBS-79), and a
/// step of the same kind as an earlier one inherited its refusals.
///
/// A step's period runs from its own switch to the next step's switch, or to the moment the
/// evidence closed. Its counters are the difference of the two snapshots, so a step switched at
/// the same byte as the next one - two thresholds crossed by one command, or crossed by the
/// system's own writes before the schedule was even loaded (OBS-73) - shows no operation at all
/// and is named for what happened to it instead of borrowing its neighbour's effect.
///
/// ⚠️ ON THE DEVICE, FROM EVERY PROGRAM. The counters are the target's, so formatting and the
/// system's writes count beside the application's until the input-output monitor can tell them
/// apart (P7-0, B03).
/// </remarks>
/// <param name="Step">The step's number in the timeline, counted over every step as a person reads it.</param>
/// <param name="FaultName">The fault as the scenario spelled it, or null when it named none.</param>
/// <param name="Kind">What the step would arm. None for a step the reader refused.</param>
/// <param name="ThresholdBytes">The byte count the step waited for, or null when its trigger could not be read.</param>
/// <param name="FiredAtBytes">The byte count at which it switched, or null when it never did.</param>
/// <param name="Counters">What the device did while the step was in force. Zero when it never switched.</param>
/// <param name="Finding">Whether it took effect, and if not, why not.</param>
public sealed record FaultStepEvidence(
    int Step,
    string? FaultName,
    FaultKind Kind,
    long? ThresholdBytes,
    long? FiredAtBytes,
    FaultCounters Counters,
    FaultStepFinding Finding)
{
    /// <summary>The run instant at which it switched, or null when it never did or nobody recorded when.</summary>
    public RunInstant? FiredAt { get; init; }

    /// <summary>Whether this step counts as injected.</summary>
    public bool TookEffect => Finding == FaultStepFinding.TookEffect;

    /// <summary>Judges every step of a timeline against what the device recorded.</summary>
    /// <remarks>
    /// 🔴 ONE ENTRY PER TIMELINE STEP, REFUSED ONES INCLUDED, so the list is as long as what the
    /// scenario asked for and its count is the honest denominator. The executor's lists hold
    /// one entry per schedule entry, and the schedule carries the carriable steps in document
    /// order - Timeline.ScheduleFor guarantees that order and drops nothing else - so the n-th
    /// carriable step is the n-th entry.
    ///
    /// A pure function over recorded numbers, so every finding below is tested without a
    /// device (architecture 5).
    /// </remarks>
    /// <param name="timeline">Every step the timeline carried, in document order.</param>
    /// <param name="evidence">What the device recorded, or null when no device was created.</param>
    public static IReadOnlyList<FaultStepEvidence> Judge(
        IReadOnlyList<TimelineStep> timeline, ClosedEvidence? evidence)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        var steps = new List<FaultStepEvidence>(timeline.Count);
        int entry = 0;

        foreach (TimelineStep step in timeline)
        {
            int number = steps.Count + 1;

            if (!step.IsCarriable)
            {
                steps.Add(NeverSwitched(number, step, FaultStepFinding.RefusedByReader));
                continue;
            }

            steps.Add(evidence is null
                ? NeverSwitched(number, step, FaultStepFinding.NoDevice)
                : OfEntry(number, step, entry, evidence));
            entry++;
        }

        return steps;
    }

    /// <summary>A step that never switched, so it has no counters of its own.</summary>
    private static FaultStepEvidence NeverSwitched(int number, TimelineStep step, FaultStepFinding reason) =>
        new(number, step.FaultName, step.Kind, step.Trigger?.ThresholdBytes, null, default, reason);

    /// <summary>One step judged by the entry of the schedule it became.</summary>
    private static FaultStepEvidence OfEntry(int number, TimelineStep step, int own, ClosedEvidence evidence)
    {
        // A device existed and holds no record for this entry: the schedule was refused, or
        // never handed over because laying the device out failed first. The run printed why.
        if (own >= evidence.FiredAtBytes.Count || own >= evidence.CountersAtSwitch.Count)
        {
            return NeverSwitched(number, step, FaultStepFinding.NotArmed);
        }

        long? threshold = step.Trigger?.ThresholdBytes;
        long firedAt = evidence.FiredAtBytes[own];

        if (firedAt < 0)
        {
            // 🔴 TWO REASONS A STEP NEVER SWITCHED, AND THEY SEND THE READER TO DIFFERENT
            // PLACES. Below its threshold the application simply wrote less than the file
            // expected. At or past it the switch was due and did not complete - a system call
            // that failed, or one still in flight when the evidence closed.
            return NeverSwitched(number, step, threshold is { } due && evidence.MediumBytesWritten >= due
                ? FaultStepFinding.SwitchNotCompleted
                : FaultStepFinding.ThresholdNotReached);
        }

        // Entries switch in order, so the step after this one either switched and ended this
        // one's period, or never switched and this one lasted until the evidence closed.
        bool replaced = own + 1 < evidence.FiredAtBytes.Count && evidence.FiredAtBytes[own + 1] >= 0;
        FaultCounters end = replaced ? evidence.CountersAtSwitch[own + 1] : evidence.Counters;
        FaultCounters period = end.Since(evidence.CountersAtSwitch[own]);

        return new(
            number, step.FaultName, step.Kind, threshold, firedAt, period, FindingOf(step.Kind, period, replaced, evidence))
        {
            FiredAt = own < evidence.FiredAt.Count ? evidence.FiredAt[own] : null,
        };
    }

    /// <summary>What a step that switched did in its own period.</summary>
    private static FaultStepFinding FindingOf(FaultKind fault, FaultCounters period, bool replaced, ClosedEvidence evidence)
    {
        if (FaultBehaviour.TookEffect(fault, period, evidence.MediumReportedProtected, evidence.FaultFreeBytes))
        {
            return FaultStepFinding.TookEffect;
        }

        return replaced && !period.AnyOperation
            ? FaultStepFinding.ReplacedBeforeAnyOperation
            : FaultStepFinding.NoEffect;
    }
}

/// <summary>Why a timeline step did or did not take effect.</summary>
/// <remarks>
/// 🔴 A CLOSED VOCABULARY, AND ITS NAMES ARE PUBLIC - they appear in the machine report as the
/// reason of each step (ADR-59), so a new member is a contract change, not a refactoring.
/// </remarks>
public enum FaultStepFinding
{
    /// <summary>It switched and its own counters show the fault acting on the device.</summary>
    TookEffect = 0,

    /// <summary>The scenario reader refused it, so it was never handed to the device.</summary>
    RefusedByReader = 1,

    /// <summary>The run created no device, so nothing could carry it.</summary>
    NoDevice = 2,

    /// <summary>The medium never accepted as many bytes as the step waited for.</summary>
    ThresholdNotReached = 3,

    /// <summary>Its threshold was reached and the switch did not complete before the evidence closed.</summary>
    SwitchNotCompleted = 4,

    /// <summary>It switched, and the next step switched before the device served a single operation.</summary>
    ReplacedBeforeAnyOperation = 5,

    /// <summary>It switched, and nothing it could refuse, delay, alter or withhold showed while it held.</summary>
    NoEffect = 6,

    /// <summary>A device existed and the schedule never reached it - refused, or never handed over.</summary>
    NotArmed = 7,
}
