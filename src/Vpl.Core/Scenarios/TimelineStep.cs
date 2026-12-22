using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>One step of a scenario timeline, with a verdict on whether it can run.</summary>
/// <remarks>
/// Carries the name the SCENARIO used even when the fault was refused, because the
/// person reading the report is looking for the line they wrote, not for a value from
/// an enum they have never seen.
/// </remarks>
public sealed record TimelineStep
{
    private TimelineStep(
        string? faultName,
        FaultKind kind,
        FaultParameters parameters,
        FaultFrequency frequency,
        FaultTrigger? trigger,
        IReadOnlyList<string> refusalKeys)
    {
        FaultName = faultName;
        Kind = kind;
        Parameters = parameters;
        Frequency = frequency;
        Trigger = trigger;
        RefusalKeys = refusalKeys;
    }

    /// <summary>How often the step asked the fault to strike.</summary>
    /// <remarks>
    /// Beside Parameters rather than inside it, because the format keeps them in
    /// separate keys and for the reason the glossary gives: a parameter belongs to one
    /// fault and that fault is meaningless without it, while a frequency applies to many
    /// and none of them require it. Folding the two together in code would invite the
    /// next reader to fold them together in the file.
    ///
    /// Always on a step that asked for nothing, and Always on a refused one for the same
    /// reason Parameters is None there.
    /// </remarks>
    public FaultFrequency Frequency { get; }

    /// <summary>The fault name as the scenario spelled it, or null when it named none.</summary>
    public string? FaultName { get; }

    /// <summary>What the executor would be asked to inject. None when refused.</summary>
    public FaultKind Kind { get; }

    /// <summary>What the scenario asked the fault to be, beyond naming it.</summary>
    /// <remarks>
    /// Carried on a REFUSED step as None rather than as whatever was read, because a
    /// step that cannot run has no parameters worth reporting - and a half read block
    /// travelling beside a refusal is the shape of value nobody remembers to distrust.
    /// </remarks>
    public FaultParameters Parameters { get; }

    /// <summary>When the step fires, or null when the trigger could not be read at all.</summary>
    /// <remarks>
    /// 🔴 CARRIED ON A REFUSED STEP, unlike Parameters next door, and the asymmetry is
    /// deliberate. Parameters describe what a step WOULD DO and are worthless on a step
    /// that will not run - a half read block travelling beside a refusal is the shape of
    /// value nobody remembers to distrust. A trigger describes WHEN THE AUTHOR MEANT IT,
    /// and the next step is judged against exactly that. Dropping it here would make a
    /// step refused for its fault name silently move the following step's baseline, and
    /// the person would be told about a second problem that is not in their file.
    /// </remarks>
    public FaultTrigger? Trigger { get; }

    /// <summary>Every reason this step cannot run. Empty when it can.</summary>
    public IReadOnlyList<string> RefusalKeys { get; }

    /// <summary>Whether this version can carry the step out as written.</summary>
    public bool IsCarriable => RefusalKeys.Count == 0;

    public static TimelineStep Carriable(
        string faultName,
        FaultKind kind,
        FaultParameters parameters,
        FaultFrequency frequency,
        FaultTrigger trigger) =>
        new(faultName, kind, parameters, frequency, trigger, []);

    public static TimelineStep Refused(
        string? faultName, FaultTrigger? trigger, IReadOnlyList<string> refusalKeys) =>
        new(faultName, FaultKind.None, FaultParameters.None, FaultFrequency.Always, trigger, refusalKeys);
}
