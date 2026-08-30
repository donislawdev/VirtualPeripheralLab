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
    private const string TimelineField = "timeline";
    private const string TriggerField = "on";
    private const string ApplyField = "apply";
    private const string ClearField = "clear";
    private const string ParametersField = "with";
    private const string ModifiersField = "modifiers";

    /// <summary>The only trigger this version understands.</summary>
    private const string StartTrigger = "start";

    /// <summary>Reads every step of the timeline, in document order.</summary>
    /// <remarks>
    /// A document with no timeline reads as no steps rather than as an error. Asking
    /// for a device without faults is a legitimate scenario, and the walking skeleton
    /// already relies on it.
    /// </remarks>
    public static IReadOnlyList<TimelineStep> Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap map)
        {
            return [];
        }

        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, TimelineField, StringComparison.Ordinal)
                && field.Value is DocumentSequence steps)
            {
                var read = new List<TimelineStep>(steps.Items.Count);
                foreach (DocumentNode item in steps.Items)
                {
                    read.Add(ReadStep(item));
                }

                return read;
            }
        }

        return [];
    }

    private static TimelineStep ReadStep(DocumentNode node)
    {
        if (node is not DocumentMap step)
        {
            return TimelineStep.Refused(null, [TimelineRefusalKeys.StepIsNotAMapping]);
        }

        string? faultName = null;
        bool clears = false;
        bool hasParameters = false;
        bool hasModifiers = false;
        DocumentNode? trigger = null;

        foreach (DocumentField field in step.Fields)
        {
            switch (field.Name)
            {
                case ApplyField:
                    faultName ??= (field.Value as DocumentScalar)?.Value;
                    break;
                case ClearField:
                    clears = true;
                    break;
                case TriggerField:
                    trigger ??= field.Value;
                    break;
                case ParametersField:
                    hasParameters = true;
                    break;
                case ModifiersField:
                    hasModifiers = true;
                    break;
            }
        }

        // 🔴 EVERY REASON AT ONCE, never the first one found. The project already
        // settled this shape for missing device properties: naming one blocker per run
        // makes a person fix, rerun, and be told about the next one - and the signature
        // scenario carries a step that trips THREE of these together. One reason at a
        // time would hide two thirds of the answer behind two more runs.
        var refusals = new List<string>();

        if (clears)
        {
            refusals.Add(TimelineRefusalKeys.ClearNotSupported);
        }

        if (faultName is null)
        {
            refusals.Add(TimelineRefusalKeys.StepAppliesNothing);
        }
        else if (!FaultNames.TryResolve(faultName, out _))
        {
            refusals.Add(TimelineRefusalKeys.FaultNotSupported);
        }

        if (hasModifiers)
        {
            // frequency, progression and scope all change WHICH operations the fault
            // touches. Ignoring them would turn "one write in five" into "every write",
            // which is a different fault with the same name.
            refusals.Add(TimelineRefusalKeys.ModifiersNotSupported);
        }

        if (hasParameters)
        {
            refusals.Add(TimelineRefusalKeys.ParametersNotSupported);
        }

        if (!IsStartTrigger(trigger))
        {
            // Every other trigger needs something watching the device - bytes written,
            // a file closed, a process exiting. None of that exists, so a step carrying
            // one would fire at the wrong moment rather than at no moment.
            refusals.Add(TimelineRefusalKeys.TriggerNotSupported);
        }

        if (refusals.Count > 0)
        {
            return TimelineStep.Refused(faultName, refusals);
        }

        FaultNames.TryResolve(faultName, out FaultKind kind);
        return TimelineStep.Carriable(faultName!, kind);
    }

    /// <summary>Whether the trigger is exactly <c>start: true</c>.</summary>
    private static bool IsStartTrigger(DocumentNode? trigger)
    {
        if (trigger is not DocumentMap map || map.Fields.Count != 1)
        {
            return false;
        }

        DocumentField only = map.Fields[0];
        return string.Equals(only.Name, StartTrigger, StringComparison.Ordinal)
               && only.Value is DocumentScalar { Value: "true" };
    }
}

/// <summary>One step of a scenario timeline, with a verdict on whether it can run.</summary>
/// <remarks>
/// Carries the name the SCENARIO used even when the fault was refused, because the
/// person reading the report is looking for the line they wrote, not for a value from
/// an enum they have never seen.
/// </remarks>
public sealed record TimelineStep
{
    private TimelineStep(string? faultName, FaultKind kind, IReadOnlyList<string> refusalKeys)
    {
        FaultName = faultName;
        Kind = kind;
        RefusalKeys = refusalKeys;
    }

    /// <summary>The fault name as the scenario spelled it, or null when it named none.</summary>
    public string? FaultName { get; }

    /// <summary>What the executor would be asked to inject. None when refused.</summary>
    public FaultKind Kind { get; }

    /// <summary>Every reason this step cannot run. Empty when it can.</summary>
    public IReadOnlyList<string> RefusalKeys { get; }

    /// <summary>Whether this version can carry the step out as written.</summary>
    public bool IsCarriable => RefusalKeys.Count == 0;

    public static TimelineStep Carriable(string faultName, FaultKind kind) =>
        new(faultName, kind, []);

    public static TimelineStep Refused(string? faultName, IReadOnlyList<string> refusalKeys) =>
        new(faultName, FaultKind.None, refusalKeys);
}

/// <summary>Why a timeline step cannot be carried out by this version.</summary>
/// <remarks>
/// Separate keys rather than one "unsupported", because they send the reader to
/// different places: a wrong fault name is a typo, a modifier is a feature that has
/// not arrived, and a trigger is a whole subsystem. One message for all three would
/// be true and useless.
/// </remarks>
public static class TimelineRefusalKeys
{
    public const string StepIsNotAMapping = "error.timeline.stepIsNotAMapping";
    public const string StepAppliesNothing = "error.timeline.stepAppliesNothing";
    public const string FaultNotSupported = "error.timeline.faultNotSupported";
    public const string TriggerNotSupported = "error.timeline.triggerNotSupported";
    public const string ModifiersNotSupported = "error.timeline.modifiersNotSupported";
    public const string ParametersNotSupported = "error.timeline.parametersNotSupported";
    public const string ClearNotSupported = "error.timeline.clearNotSupported";
}
