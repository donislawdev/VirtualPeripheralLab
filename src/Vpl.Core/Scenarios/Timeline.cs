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

    /// <summary>The only fault parameter this version reads.</summary>
    private const string DelayMsParameter = "delayMs";

    /// <summary>The trigger that fires before the application writes anything.</summary>
    private const string StartTrigger = "start";

    /// <summary>The trigger that fires once the medium has accepted enough bytes.</summary>
    private const string BytesWrittenTrigger = "bytesWritten";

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

                // 🔴 CARRIED ACROSS STEPS, WHICH IS THE ONE THING A PER STEP READER CANNOT
                // DO ON ITS OWN. bytesWritten counts from the start of the run, so a step
                // whose threshold is not past the previous one is asking for something the
                // written order cannot deliver: by the time the earlier step fires, the
                // later one is already satisfied and replaces it without ever having been
                // the device's state. Sorting the steps instead would run a file in an
                // order its author did not write, which is the failure this project keeps
                // refusing - so the step is refused and the person is told which one.
                long previousThreshold = -1;

                foreach (DocumentNode item in steps.Items)
                {
                    TimelineStep step = ReadStep(item, previousThreshold);
                    read.Add(step);

                    // Advanced on every step whose trigger PARSED, carriable or not, because
                    // the author's intent is the order they wrote. A step refused for its
                    // fault name still says when it meant to happen, and comparing the next
                    // one against a step further back would report a second, invented fault.
                    if (step.Trigger is { } fired)
                    {
                        previousThreshold = fired.ThresholdBytes;
                    }
                }

                return read;
            }
        }

        return [];
    }

    private static TimelineStep ReadStep(DocumentNode node, long previousThreshold)
    {
        if (node is not DocumentMap step)
        {
            return TimelineStep.Refused(null, null, [TimelineRefusalKeys.StepIsNotAMapping]);
        }

        string? faultName = null;
        bool clears = false;
        bool hasModifiers = false;
        DocumentNode? parameters = null;
        DocumentNode? trigger = null;

        // Null until the trigger parses. A refused step still carries it when it parsed,
        // because the NEXT step is compared against what this one said it meant - and a
        // step refused for its fault name still stated when it wanted to happen.
        FaultTrigger? firedAt = null;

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
                    // The NODE now, not a flag. Until latency arrived every parameter
                    // block was refused wholesale, so knowing one was present was the
                    // whole answer.
                    parameters ??= field.Value;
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

        bool nameResolved = false;
        if (faultName is null)
        {
            refusals.Add(TimelineRefusalKeys.StepAppliesNothing);
        }
        else if (!FaultNames.TryResolve(faultName, out _))
        {
            refusals.Add(TimelineRefusalKeys.FaultNotSupported);
        }
        else
        {
            nameResolved = true;
        }

        if (hasModifiers)
        {
            // frequency, progression and scope all change WHICH operations the fault
            // touches. Ignoring them would turn "one write in five" into "every write",
            // which is a different fault with the same name.
            refusals.Add(TimelineRefusalKeys.ModifiersNotSupported);
        }

        // 🔴 ONLY WHEN THE NAME RESOLVED, WHICH BREAKS THIS METHOD'S OWN "EVERY REASON AT
        // ONCE" RULE ON PURPOSE. Parameters belong to a fault: whether a block is right
        // cannot be answered without knowing which fault it describes. Judging the
        // parameters of a name we do not recognise would put a sentence in the report
        // that nothing supports - and the two failure directions are not equal, because
        // "this fault takes no parameters" about an unknown fault is a claim, while one
        // more run after fixing a typo is an inconvenience.
        FaultParameters faultParameters = FaultParameters.None;
        if (nameResolved)
        {
            FaultNames.TryResolve(faultName, out FaultKind named);
            if (!TryReadParameters(named, parameters, out faultParameters, out string? parameterRefusal))
            {
                refusals.Add(parameterRefusal!);
            }
        }
        else if (parameters is not null)
        {
            // The block is still refused, just not judged. Saying nothing about it here
            // would let a step be refused for its name alone and then, once the name is
            // fixed, be refused again for something visible in the same file.
            refusals.Add(TimelineRefusalKeys.ParametersNotSupported);
        }

        if (!TryReadTrigger(trigger, out FaultTrigger read, out string? triggerRefusal))
        {
            refusals.Add(triggerRefusal!);
        }
        else
        {
            firedAt = read;

            if (read.ThresholdBytes <= previousThreshold)
            {
                // Reason above, at the call site: a threshold that does not advance
                // describes a step which can never be the device's state.
                refusals.Add(TimelineRefusalKeys.TriggerDoesNotAdvance);
            }

            // 🔴 REFUSED ON PURPOSE AND TEMPORARILY - ADR-49. write-protect is the only
            // fault here made of TWO halves: a bit in the MODE SENSE answer, which the
            // target sets, and the disk's read only attribute, which is a Windows system
            // call. The trigger is evaluated on the hot path (ADR-48) and a system call
            // may not run there - freezing that path makes the system treat the device as
            // broken, which is a fault nobody put in the scenario.
            //
            // ⚠️ ARMING ONLY THE HALF THAT FITS WOULD BE WORSE THAN REFUSING. It was
            // measured to bite: on 2026-09-07 the target half alone refused ten writes
            // mid-stream. But ADR-42 defines this fault as both halves and InjectFault
            // already reports it UNARMED when the second one fails, so half of it under
            // the full name is a different experiment wearing that name - and the result
            // would look correct.
            if (!read.IsAtStart && nameResolved
                && FaultNames.TryResolve(faultName, out FaultKind triggered)
                && triggered == FaultKind.WriteProtect)
            {
                refusals.Add(TimelineRefusalKeys.WriteProtectNeedsStartTrigger);
            }
        }

        if (refusals.Count > 0)
        {
            return TimelineStep.Refused(faultName, firedAt, refusals);
        }

        FaultNames.TryResolve(faultName, out FaultKind kind);
        return TimelineStep.Carriable(faultName!, kind, faultParameters, firedAt!.Value);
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
    public static FaultSchedule ScheduleFor(IReadOnlyList<TimelineStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var entries = new List<FaultScheduleEntry>(steps.Count);

        foreach (TimelineStep step in steps)
        {
            if (step.IsCarriable && step.Trigger is { } fires)
            {
                entries.Add(new FaultScheduleEntry(fires.ThresholdBytes, step.Kind, step.Parameters));
            }
        }

        return FaultSchedule.Of(entries);
    }

    /// <summary>Reads the `on` block into the moment the step fires.</summary>
    /// <remarks>
    /// Exactly one key, because a trigger is one condition. Two keys would have to mean
    /// either "and" or "or" and the format says which nowhere, so a file carrying both is
    /// refused rather than interpreted - the same reasoning that keeps the `with` block a
    /// closed set per fault (ADR-45).
    ///
    /// 🔴 THE SIZE IS PARSED WIDER THAN THE FIELD IT LANDS IN, so that a number too large
    /// is complained about as a SIZE and not as a non number. The same trap was measured
    /// while reading delayMs: parsing straight into the narrow type made a perfectly good
    /// integer come back as "not a whole number", which is a sentence somebody reads twice
    /// while looking at a valid value.
    /// </remarks>
    private static bool TryReadTrigger(DocumentNode? trigger, out FaultTrigger read, out string? refusalKey)
    {
        read = FaultTrigger.AtStart;
        refusalKey = null;

        if (trigger is not DocumentMap map || map.Fields.Count != 1)
        {
            refusalKey = TimelineRefusalKeys.TriggerNotSupported;
            return false;
        }

        DocumentField only = map.Fields[0];

        if (string.Equals(only.Name, StartTrigger, StringComparison.Ordinal))
        {
            if (only.Value is not DocumentScalar { Value: "true" })
            {
                refusalKey = TimelineRefusalKeys.TriggerNotSupported;
                return false;
            }

            read = FaultTrigger.AtStart;
            return true;
        }

        if (!string.Equals(only.Name, BytesWrittenTrigger, StringComparison.Ordinal))
        {
            // Every other trigger in section 7a of the format - a file created, a handle
            // opened, a process exiting, a wall clock delay - asks about something the
            // device executor cannot see. Refused by name so the reader is sent to the
            // right half of the format rather than to their own spelling.
            refusalKey = TimelineRefusalKeys.TriggerNotSupported;
            return false;
        }

        string? text = (only.Value as DocumentScalar)?.Value;

        if (text is null || !long.TryParse(text, out long thresholdBytes))
        {
            refusalKey = TimelineRefusalKeys.ThresholdIsNotAWholeNumber;
            return false;
        }

        // 🔴 ZERO IS REFUSED SO THAT IT KEEPS ONE SPELLING. A zero threshold is already
        // reached before the first write, so it means exactly what `start: true` means -
        // and two spellings of one thing force the report to pick which of them to say
        // back. Negative is refused for the ordinary reason.
        if (thresholdBytes <= 0)
        {
            refusalKey = TimelineRefusalKeys.ThresholdOutOfRange;
            return false;
        }

        read = FaultTrigger.AfterBytesWritten(thresholdBytes);
        return true;
    }

    /// <summary>Reads the `with` block against the fault it is supposed to describe.</summary>
    /// <remarks>
    /// 🔴 A CLOSED VOCABULARY PER FAULT, WHICH NARROWS SECTION 3b OF THE FORMAT, and the
    /// tension is named here rather than left for somebody to discover. That section
    /// promises unknown FIELDS are ignored, so that a file written for a later version
    /// still runs. Its own exception already says an unknown fault or rule NAME is not
    /// ignored, because those are closed value vocabularies. A fault's parameters are
    /// the same kind of thing one level down: every key inside `with` is part of what
    /// the fault does, so ignoring one does not degrade the experiment, it replaces it.
    ///
    /// The concrete case is in the catalogue today. latency takes delayMs AND
    /// operations; this version reads the first. A file saying both, honoured halfway,
    /// would delay every operation instead of the ten it asked for, report success, and
    /// carry the name of the experiment it did not run. That is the same argument the
    /// modifiers branch above makes, and inviolable rule 1 decides it the same way.
    ///
    /// ⚠️ SAFE TO DO NOW AND NOT LATER. Narrowing a contract is only free before it
    /// ships, and D16 keeps this format changeable until the first scenario arrives from
    /// outside. Widening later - accepting a key this version ignores - stays available.
    /// </remarks>
    private static bool TryReadParameters(
        FaultKind kind,
        DocumentNode? parameters,
        out FaultParameters read,
        out string? refusalKey)
    {
        read = FaultParameters.None;
        refusalKey = null;

        if (kind != FaultKind.Latency)
        {
            // Every other fault this version injects is described completely by its
            // name: write-error has had no parameters since ADR-12, and
            // silent-corruption's range is chosen by ADR-29 rather than by the file.
            if (parameters is not null)
            {
                refusalKey = TimelineRefusalKeys.ParametersNotSupported;
                return false;
            }

            return true;
        }

        if (parameters is null)
        {
            refusalKey = TimelineRefusalKeys.LatencyNeedsDelay;
            return false;
        }

        if (parameters is not DocumentMap map)
        {
            refusalKey = TimelineRefusalKeys.ParametersAreNotAMapping;
            return false;
        }

        bool sawDelay = false;
        string? delayText = null;

        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, DelayMsParameter, StringComparison.Ordinal))
            {
                sawDelay = true;
                delayText = (field.Value as DocumentScalar)?.Value;
                continue;
            }

            refusalKey = TimelineRefusalKeys.ParameterNotSupported;
            return false;
        }

        if (!sawDelay)
        {
            refusalKey = TimelineRefusalKeys.LatencyNeedsDelay;
            return false;
        }

        // A block rather than a scalar lands here too, and the message is right for it:
        // whatever it is, it is not a whole number of milliseconds.
        //
        // 🔴 PARSED WIDER THAN THE FIELD IT ENDS UP IN, so that a number too large to fit
        // is complained about as a SIZE rather than as a non number. Parsing straight
        // into the narrower width made "delayMs: 99999999999" come back as "not a whole
        // number of milliseconds", which is a sentence somebody would read twice while
        // looking at a perfectly good integer. Both values are refused either way - this
        // only decides which sentence a person is sent away with.
        if (delayText is null || !long.TryParse(delayText, out long delayMs))
        {
            refusalKey = TimelineRefusalKeys.DelayIsNotAWholeNumber;
            return false;
        }

        if (!FaultLimits.IsLatencyDelayAllowed(delayMs))
        {
            refusalKey = TimelineRefusalKeys.DelayOutOfRange;
            return false;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = new FaultParameters((int)delayMs);
        return true;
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
    private TimelineStep(
        string? faultName,
        FaultKind kind,
        FaultParameters parameters,
        FaultTrigger? trigger,
        IReadOnlyList<string> refusalKeys)
    {
        FaultName = faultName;
        Kind = kind;
        Parameters = parameters;
        Trigger = trigger;
        RefusalKeys = refusalKeys;
    }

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
        string faultName, FaultKind kind, FaultParameters parameters, FaultTrigger trigger) =>
        new(faultName, kind, parameters, trigger, []);

    public static TimelineStep Refused(
        string? faultName, FaultTrigger? trigger, IReadOnlyList<string> refusalKeys) =>
        new(faultName, FaultKind.None, FaultParameters.None, trigger, refusalKeys);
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

    /// <summary>The `with` block is present but is not a mapping of names to values.</summary>
    public const string ParametersAreNotAMapping = "error.timeline.parametersAreNotAMapping";

    /// <summary>The `with` block carries a key this fault does not take.</summary>
    /// <remarks>
    /// 🔴 A DIFFERENT KEY FROM ParametersNotSupported, and the pair is the point. That
    /// one means "this fault takes no parameters at all"; this one means "it takes
    /// parameters and that is not one of them". They send a reader to different halves
    /// of the catalogue, and one message covering both would be true and useless.
    /// </remarks>
    public const string ParameterNotSupported = "error.timeline.parameterNotSupported";

    /// <summary>latency was applied without saying how slow.</summary>
    /// <remarks>
    /// ⚠️ DELIBERATELY NOT A DEFAULT, and the neighbouring decision went the other way
    /// on purpose. ADR-29 gave silent-corruption a named stand in range because its
    /// missing parameter is WHERE, and a stand in can be reported as one - the run says
    /// which sectors it chose and nobody mistakes that for the scenario's choice. Here
    /// the missing parameter is HOW MUCH, and every candidate value is an arbitrary
    /// magnitude that silently decides the size of the experiment.
    /// </remarks>
    public const string LatencyNeedsDelay = "error.timeline.latencyNeedsDelay";

    /// <summary>The delay is present but is not a whole number of milliseconds.</summary>
    public const string DelayIsNotAWholeNumber = "error.timeline.delayIsNotAWholeNumber";

    /// <summary>The delay is a number, and outside the range that has been measured.</summary>
    public const string DelayOutOfRange = "error.timeline.delayOutOfRange";

    /// <summary>`bytesWritten` is present but is not a whole number of bytes.</summary>
    public const string ThresholdIsNotAWholeNumber = "error.timeline.thresholdIsNotAWholeNumber";

    /// <summary>`bytesWritten` is a number, and not a positive one.</summary>
    /// <remarks>
    /// Zero belongs here rather than being accepted, because it already means `start:
    /// true` and a second spelling of one thing forces the report to choose which of them
    /// to quote back.
    /// </remarks>
    public const string ThresholdOutOfRange = "error.timeline.thresholdOutOfRange";

    /// <summary>This step fires no later than the one before it.</summary>
    /// <remarks>
    /// 🔴 THE ONLY REFUSAL HERE THAT IS NOT ABOUT THE STEP ITSELF. Every other one can be
    /// decided by looking at a single step; this one needs its predecessor, because
    /// `bytesWritten` counts from the start of the run and not from the previous step. A
    /// timeline whose thresholds do not advance is asking for a state that can never be
    /// the device's: the later step is already satisfied when the earlier one fires, so it
    /// replaces it immediately.
    ///
    /// ⚠️ SORTING THE STEPS INSTEAD WAS REJECTED. It would run the file in an order its
    /// author did not write and report success, which is the failure mode this project
    /// names most often.
    /// </remarks>
    public const string TriggerDoesNotAdvance = "error.timeline.triggerDoesNotAdvance";

    /// <summary>write-protect was asked for with a trigger other than `start`.</summary>
    /// <remarks>
    /// 🔴 TEMPORARY AND NAMED AS SUCH - ADR-49. This fault has two halves and one of them
    /// is a Windows system call, which may not run on the hot path where triggers are
    /// evaluated (ADR-48). The mechanism that defers it exists on paper and is a slice of
    /// its own; until then the step is refused rather than half armed, because ADR-42
    /// defines this fault as both halves and InjectFault already reports it unarmed when
    /// the second one fails.
    /// </remarks>
    public const string WriteProtectNeedsStartTrigger = "error.timeline.writeProtectNeedsStartTrigger";
}
