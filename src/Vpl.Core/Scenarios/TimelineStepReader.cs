using System.Globalization;
using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>Reads one step of the timeline, and collects every reason it cannot run.</summary>
/// <remarks>
/// What a fault may be told is read by <see cref="FaultParametersReader"/> and
/// <see cref="FaultFrequencyReader"/>. This decides which of them is asked, and when the step fires.
/// </remarks>
internal static class TimelineStepReader
{
    private const string TriggerField = "on";
    private const string ClearField = "clear";
    private const string ParametersField = "with";
    private const string ModifiersField = "modifiers";

    /// <summary>The trigger that fires before the application writes anything.</summary>
    private const string StartTrigger = "start";

    /// <summary>The trigger that fires once the medium has accepted enough bytes.</summary>
    private const string BytesWrittenTrigger = "bytesWritten";

    /// <summary>Reads one step.</summary>
    /// <param name="node">The step as the document carries it.</param>
    /// <param name="previousThreshold">The furthest moment any earlier step named, in bytes written.</param>
    /// <param name="afterScheduleEnd">Whether an earlier step names a fault nothing can follow.</param>
    /// <param name="device">What the device block says that a step can depend on.</param>
    public static TimelineStep Read(
        DocumentNode node, long previousThreshold, bool afterScheduleEnd, DeviceFactsForTimeline device)
    {
        if (node is not DocumentMap step)
        {
            return TimelineStep.Refused(null, null, [TimelineRefusalKeys.StepIsNotAMapping]);
        }

        // 🔴 EVERY REASON AT ONCE, never the first one found. The project already
        // settled this shape for missing device properties: naming one blocker per run
        // makes a person fix, rerun, and be told about the next one - and the signature
        // scenario carries a step that trips THREE of these together. One reason at a
        // time would hide two thirds of the answer behind two more runs.
        var refusals = new List<string>();

        if (step.Find(ClearField) is not null)
        {
            refusals.Add(TimelineRefusalKeys.ClearNotSupported);
        }

        // Nothing written after a fault that ends the schedule can be the device's state in this
        // version, and the reason in full is where the steps are read one after another
        // (Timeline.Read). Judged before the step's own contents, because it holds whatever the
        // step says - a perfect step here is refused just the same.
        if (afterScheduleEnd)
        {
            refusals.Add(TimelineRefusalKeys.StepAfterScheduleEnd);
        }

        string? faultName = step.Scalar(Timeline.ApplyField);
        FaultFrequency frequency = FaultFrequency.Always;
        FaultParameters parameters = FaultParameters.None;

        if (RefusalOfTheName(step.Find(Timeline.ApplyField), out FaultKind kind) is { } nameRefusal)
        {
            refusals.Add(nameRefusal);
            RefuseTheBlocksUnjudged(step, refusals);
        }
        else
        {
            (frequency, parameters) = JudgeTheBlocks(step, kind, device, refusals);
        }

        FaultTrigger? firedAt = JudgeTheTrigger(step.Find(TriggerField), previousThreshold, refusals);

        return refusals.Count > 0
            ? TimelineStep.Refused(faultName, firedAt, refusals)
            : TimelineStep.Carriable(faultName!, kind, parameters, frequency, firedAt!.Value);
    }

    /// <summary>Why this step names no fault this version knows, or null and the fault it names.</summary>
    /// <remarks>
    /// ⚠️ A REFUSAL OF THE STEP, NOT OF THE FILE - ADR-60 point 3. Every other thing wrong inside a
    /// step refuses that step and the run ends 12 (ADR-59), so a name written as a list goes the same
    /// way rather than being the one step problem that ends with 3.
    /// </remarks>
    private static string? RefusalOfTheName(DocumentNode? apply, out FaultKind named)
    {
        named = default;

        // 🔴 ADR-60. `apply: [write-error]` used to read as no apply at all, and the step was
        // refused for naming no fault - true of the text, false of the file. Kept apart so the
        // refusal says what the author can see: the name is written as a list.
        if (apply is not null and not DocumentScalar)
        {
            return TimelineRefusalKeys.ApplyIsNotASingleValue;
        }

        if (apply is not DocumentScalar { Value: { } faultName })
        {
            return TimelineRefusalKeys.StepAppliesNothing;
        }

        return FaultNames.TryResolve(faultName, out named) ? null : TimelineRefusalKeys.FaultNotSupported;
    }

    /// <summary>Reads what the step tells a fault this version knows, and whether the device can carry it.</summary>
    private static (FaultFrequency Frequency, FaultParameters Parameters) JudgeTheBlocks(
        DocumentMap step, FaultKind kind, DeviceFactsForTimeline device, List<string> refusals)
    {
        if (FaultFrequencyReader.RefusalOf(kind, step.Find(ModifiersField), out FaultFrequency frequency) is { } modifierRefusal)
        {
            refusals.Add(modifierRefusal);
        }

        if (FaultParametersReader.RefusalOf(kind, step.Find(ParametersField), device.SizeBytes, out FaultParameters parameters) is { } parameterRefusal)
        {
            refusals.Add(parameterRefusal);
        }

        // 🔴 A STEP REFUSED FOR THE DEVICE IT WOULD RUN ON, NOT FOR ITSELF - ADR-65 point 6.
        // no-space puts a ballast file on the volume, and a RAW device has none: armed
        // anyway, the run would either fail at the threshold with the application already
        // writing, or claim a full medium nobody could ever have been told about.
        if (FaultBehaviour.NeedsAFileSystem(kind) && !device.CarriesAFileSystem)
        {
            refusals.Add(TimelineRefusalKeys.FaultNeedsAFileSystem);
        }

        return (frequency, parameters);
    }

    /// <summary>Refuses the blocks of a step whose fault nobody recognised, without judging what they say.</summary>
    /// <remarks>
    /// 🔴 THIS BREAKS THE "EVERY REASON AT ONCE" RULE ON PURPOSE. A frequency applies to some faults and
    /// not to others, and parameters belong to one fault, so whether a block is right cannot be answered
    /// without knowing which fault it describes. The two failure directions are not equal: "this fault
    /// takes no parameters" about an unknown fault is a claim that nothing supports, while one more run
    /// after fixing a typo is an inconvenience.
    ///
    /// The blocks are still refused. Saying nothing about them would let a step be refused for its name
    /// alone and then, once the name is fixed, be refused again for something visible in the same file.
    /// </remarks>
    private static void RefuseTheBlocksUnjudged(DocumentMap step, List<string> refusals)
    {
        if (step.Find(ModifiersField) is not null)
        {
            refusals.Add(TimelineRefusalKeys.ModifierNotSupported);
        }

        if (step.Find(ParametersField) is not null)
        {
            refusals.Add(TimelineRefusalKeys.ParametersNotSupported);
        }
    }

    /// <summary>Reads when the step fires, and refuses a moment that does not come after the earlier steps.</summary>
    /// <returns>
    /// The moment, also when it was refused for not advancing, or null when it could not be read. The NEXT
    /// step is compared against what this one said it meant.
    /// </returns>
    private static FaultTrigger? JudgeTheTrigger(DocumentNode? trigger, long previousThreshold, List<string> refusals)
    {
        if (!TryReadTrigger(trigger, out FaultTrigger read, out string? triggerRefusal))
        {
            refusals.Add(triggerRefusal!);
            return null;
        }

        if (read.ThresholdBytes <= previousThreshold)
        {
            // A threshold that does not advance describes a step which can never be the device's
            // state. The reason in full is where the steps are read one after another (Timeline.Read).
            refusals.Add(TimelineRefusalKeys.TriggerDoesNotAdvance);
        }

        // 🔴 NO FAULT IS REFUSED HERE FOR ITS TRIGGER ANY MORE, and the absence is
        // deliberate enough to be worth a sentence. Until P6c-2 write-protect was
        // refused with anything but `start`, because its second half is a Windows
        // system call and ADR-48 evaluates triggers on the hot path. That refusal
        // named itself temporary and named the slice that would end it. The slice
        // exists, so the refusal is gone rather than left standing as a promise the
        // product no longer needs to make. The mechanism is ADR-49 and the executor
        // carries it - the reader's job was only ever to refuse what nothing could
        // deliver.
        return read;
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

        if (text is null || !long.TryParse(text, CultureInfo.InvariantCulture, out long thresholdBytes))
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
}
