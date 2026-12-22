using System.Globalization;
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
    private const string TriggerField = "on";
    /// <summary>The field a step names its fault in. Public so a surface can quote it.</summary>
    public const string ApplyField = "apply";
    private const string ClearField = "clear";
    private const string ParametersField = "with";
    private const string ModifiersField = "modifiers";

    /// <summary>The parameter latency takes: how long each data operation waits.</summary>
    private const string DelayMsParameter = "delayMs";

    /// <summary>The parameter no-space takes: how much of the volume stays free.</summary>
    private const string FreeBytesParameter = "freeBytes";

    /// <summary>The only modifier this version applies.</summary>
    private const string FrequencyModifier = "frequency";

    /// <summary>The only shape of frequency this version reads.</summary>
    private const string OneInModifierValue = "oneIn";

    /// <summary>The trigger that fires before the application writes anything.</summary>
    private const string StartTrigger = "start";

    /// <summary>The trigger that fires once the medium has accepted enough bytes.</summary>
    private const string BytesWrittenTrigger = "bytesWritten";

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
                    TimelineStep step = ReadStep(item, previousThreshold, afterScheduleEnd, device);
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
        }

        return [];
    }

    /// <summary>Why this step names no fault this version knows, or null and the fault it names.</summary>
    /// <remarks>
    /// ⚠️ A REFUSAL OF THE STEP, NOT OF THE FILE - ADR-60 point 3. Every other thing wrong inside a
    /// step refuses that step and the run ends 12 (ADR-59), so a name written as a list goes the same
    /// way rather than being the one step problem that ends with 3.
    /// </remarks>
    private static string? RefusalOfTheName(bool applyIsNotASingleValue, string? faultName, out FaultKind named)
    {
        named = default;
        if (applyIsNotASingleValue)
        {
            return TimelineRefusalKeys.ApplyIsNotASingleValue;
        }

        if (faultName is null)
        {
            return TimelineRefusalKeys.StepAppliesNothing;
        }

        return FaultNames.TryResolve(faultName, out named) ? null : TimelineRefusalKeys.FaultNotSupported;
    }

    private static TimelineStep ReadStep(
        DocumentNode node, long previousThreshold, bool afterScheduleEnd, DeviceFactsForTimeline device)
    {
        if (node is not DocumentMap step)
        {
            return TimelineStep.Refused(null, null, [TimelineRefusalKeys.StepIsNotAMapping]);
        }

        string? faultName = null;

        // 🔴 ADR-60. `apply: [write-error]` used to read as no apply at all, and the step was
        // refused for naming no fault - true of the text, false of the file. Kept apart so the
        // refusal says what the author can see: the name is written as a list.
        bool applyIsNotASingleValue = false;
        bool clears = false;
        DocumentNode? modifiers = null;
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
                    applyIsNotASingleValue = field.Value is not DocumentScalar;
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
                    // The NODE now, not a flag, for the same reason `with` stopped being
                    // one when latency arrived: until this slice every modifier block was
                    // refused wholesale, so knowing one was present was the whole answer.
                    modifiers ??= field.Value;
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

        // Reason at the call site: nothing written after write-protect can be the device's
        // state in this version. Judged before the step's own contents, because it holds
        // whatever the step says - a perfect step here is refused just the same.
        if (afterScheduleEnd)
        {
            refusals.Add(TimelineRefusalKeys.StepAfterScheduleEnd);
        }

        string? nameRefusal = RefusalOfTheName(applyIsNotASingleValue, faultName, out FaultKind named);
        bool nameResolved = nameRefusal is null;
        if (nameRefusal is not null)
        {
            refusals.Add(nameRefusal);
        }

        // 🔴 JUDGED ONLY ONCE THE NAME RESOLVED, for the same reason the parameters below
        // are: frequency applies to some faults and not to others, so "may this step
        // thin its fault out" cannot be answered without knowing which fault. Saying
        // anything about the modifiers of a name we do not recognise would put a claim in
        // the report that nothing supports.
        FaultFrequency frequency = FaultFrequency.Always;
        if (nameResolved)
        {
            if (!TryReadModifiers(named, modifiers, out frequency, out string? modifierRefusal))
            {
                refusals.Add(modifierRefusal!);
            }
        }
        else if (modifiers is not null)
        {
            // Refused but not judged, same as the parameter block next door - otherwise a
            // step refused for its name alone gets fixed and refused again for something
            // that was visible in the same file the first time.
            refusals.Add(TimelineRefusalKeys.ModifierNotSupported);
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
            if (!TryReadParameters(named, parameters, device.SizeBytes, out faultParameters, out string? parameterRefusal))
            {
                refusals.Add(parameterRefusal!);
            }

            // 🔴 A STEP REFUSED FOR THE DEVICE IT WOULD RUN ON, NOT FOR ITSELF - ADR-65 point 6.
            // no-space puts a ballast file on the volume, and a RAW device has none: armed
            // anyway, the run would either fail at the threshold with the application already
            // writing, or claim a full medium nobody could ever have been told about.
            if (FaultBehaviour.NeedsAFileSystem(named) && !device.CarriesAFileSystem)
            {
                refusals.Add(TimelineRefusalKeys.FaultNeedsAFileSystem);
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

            // 🔴 NO FAULT IS REFUSED HERE FOR ITS TRIGGER ANY MORE, and the absence is
            // deliberate enough to be worth a sentence. Until P6c-2 write-protect was
            // refused with anything but `start`, because its second half is a Windows
            // system call and ADR-48 evaluates triggers on the hot path. That refusal
            // named itself temporary and named the slice that would end it. The slice
            // exists, so the refusal is gone rather than left standing as a promise the
            // product no longer needs to make. The mechanism is ADR-49 and the executor
            // carries it - the reader's job was only ever to refuse what nothing could
            // deliver.
        }

        if (refusals.Count > 0)
        {
            return TimelineStep.Refused(faultName, firedAt, refusals);
        }

        FaultNames.TryResolve(faultName, out FaultKind kind);
        return TimelineStep.Carriable(faultName!, kind, faultParameters, frequency, firedAt!.Value);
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
    /// operations. This version reads the first. A file saying both, honoured halfway,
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
        long? deviceSizeBytes,
        out FaultParameters read,
        out string? refusalKey)
    {
        read = FaultParameters.None;
        refusalKey = null;

        if (kind == FaultKind.NoSpace)
        {
            return TryReadFreeBytes(parameters, deviceSizeBytes, out read, out refusalKey);
        }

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
        if (delayText is null || !long.TryParse(delayText, CultureInfo.InvariantCulture, out long delayMs))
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
        read = FaultParameters.ForLatency((int)delayMs);
        return true;
    }

    /// <summary>Reads the `with` block of a no-space step.</summary>
    /// <remarks>
    /// 🔴 THE ONE PARAMETER WITH A DEFAULT, AND THE DEFAULT IS THE FAULT'S OWN NAME - ADR-65
    /// point 6. latency refuses a missing delay because every value the tool could pick would
    /// decide the size of somebody else's experiment. "No space" with nothing left free is not
    /// a magnitude the tool picked - it is what the scenario already said by naming the fault.
    ///
    /// The block is otherwise as closed as latency's: a key other than freeBytes refuses the
    /// step rather than being skipped (format 3b, second exception).
    ///
    /// ⚠️ THE UPPER BOUND IS THE DEVICE'S REAL SIZE, NOT ITS DECLARED ONE. A volume cannot have
    /// more free space than the medium behind it, so a larger number would arm a fault that
    /// can only ever find the volume already "full enough" - a step that asks for nothing.
    /// When the size is unknown the device cannot be created anyway, and that is refused on
    /// its own, and only the sign is judged here then.
    /// </remarks>
    private static bool TryReadFreeBytes(
        DocumentNode? parameters,
        long? deviceSizeBytes,
        out FaultParameters read,
        out string? refusalKey)
    {
        read = FaultParameters.ForNoSpace(0);
        refusalKey = null;

        if (parameters is null)
        {
            return true;
        }

        if (parameters is not DocumentMap map)
        {
            refusalKey = TimelineRefusalKeys.ParametersAreNotAMapping;
            return false;
        }

        string? freeText = null;
        bool sawFree = false;

        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, FreeBytesParameter, StringComparison.Ordinal))
            {
                sawFree = true;
                freeText = (field.Value as DocumentScalar)?.Value;
                continue;
            }

            refusalKey = TimelineRefusalKeys.ParameterNotSupported;
            return false;
        }

        // `with: {}` says no more than leaving the block out, and the default answers both.
        if (!sawFree)
        {
            return true;
        }

        // 🔴 PARSED WIDER THAN THE FIELD IT LANDS IN, for the reason delayMs gives above: a
        // number too large to fit is complained about as a SIZE rather than as a non number.
        if (freeText is null
            || !Int128.TryParse(freeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out Int128 freeBytes))
        {
            refusalKey = TimelineRefusalKeys.FreeBytesIsNotAWholeNumber;
            return false;
        }

        if (freeBytes < 0 || freeBytes > (deviceSizeBytes ?? long.MaxValue))
        {
            refusalKey = TimelineRefusalKeys.FreeBytesOutOfRange;
            return false;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = FaultParameters.ForNoSpace((long)freeBytes);
        return true;
    }

    /// <summary>Reads the `modifiers` block into how often the fault is to strike.</summary>
    /// <remarks>
    /// 🔴 A CLOSED SET, THE SAME WAY `with` IS ONE - ADR-45, and for the same measured
    /// reason. The catalogue gives this block three modifiers. This version applies ONE.
    /// Reading `frequency` and passing over `progression` beside it would run a scenario
    /// asking for errors that GROW as if it had asked for errors that do not, under the
    /// name its author wrote. That is a different experiment, and the report would look
    /// perfectly healthy.
    ///
    /// ⚠️ SO AN UNKNOWN MODIFIER REFUSES THE STEP RATHER THAN BEING IGNORED, which is the
    /// second recorded exception to the format's "unknown fields are tolerated" rule.
    /// Section 3b tolerates unknown fields so a newer file can be read by an older tool.
    /// It cannot tolerate them where ignoring one changes what the run DID.
    ///
    /// A step with no modifiers block is not an absence to complain about: it asks for
    /// the fault on every operation, which is what Always means.
    /// </remarks>
    private static bool TryReadModifiers(
        FaultKind fault, DocumentNode? modifiers, out FaultFrequency read, out string? refusalKey)
    {
        read = FaultFrequency.Always;
        refusalKey = null;

        if (modifiers is null)
        {
            return true;
        }

        if (modifiers is not DocumentMap map)
        {
            refusalKey = TimelineRefusalKeys.ModifiersAreNotAMapping;
            return false;
        }

        DocumentNode? frequency = null;

        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, FrequencyModifier, StringComparison.Ordinal))
            {
                frequency ??= field.Value;
                continue;
            }

            // progression and scope land here, and so does a typo. One key for all of
            // them, because the message is the same sentence: this version does not apply
            // it, so it will not pretend to.
            refusalKey = TimelineRefusalKeys.ModifierNotSupported;
            return false;
        }

        if (frequency is null)
        {
            // An empty `modifiers:` block. Refused rather than read as "no modifiers",
            // because somebody wrote the key meaning to put something under it, and a run
            // that silently treats it as absent answers a question they did not ask.
            refusalKey = TimelineRefusalKeys.ModifierNotSupported;
            return false;
        }

        // 🔴 ASKED BEFORE THE VALUE IS EVEN LOOKED AT, because the objection is to the
        // pairing rather than to the number. write-protect is a STATE the medium is in,
        // not something done per operation, so there is nothing for one-in-five to count
        // - and a well formed value would make the refusal look like a complaint about
        // the number.
        if (!FaultBehaviour.AcceptsFrequency(fault))
        {
            refusalKey = TimelineRefusalKeys.FrequencyNotApplicable;
            return false;
        }

        if (frequency is not DocumentMap frequencyMap)
        {
            refusalKey = TimelineRefusalKeys.FrequencyIsNotAMapping;
            return false;
        }

        string? oneInText = null;
        bool sawOneIn = false;

        foreach (DocumentField field in frequencyMap.Fields)
        {
            if (string.Equals(field.Name, OneInModifierValue, StringComparison.Ordinal))
            {
                sawOneIn = true;
                oneInText = (field.Value as DocumentScalar)?.Value;
                continue;
            }

            // always and a bare probability are the other two shapes the catalogue names.
            // Neither is read here, and neither is quietly skipped.
            refusalKey = TimelineRefusalKeys.FrequencyNotSupported;
            return false;
        }

        if (!sawOneIn)
        {
            refusalKey = TimelineRefusalKeys.FrequencyNotSupported;
            return false;
        }

        // Parsed wider than the field it lands in, the same way the delay and the
        // threshold are, so that a number too large is complained about as a SIZE rather
        // than as a non number.
        if (oneInText is null || !long.TryParse(oneInText, CultureInfo.InvariantCulture, out long oneIn))
        {
            refusalKey = TimelineRefusalKeys.OneInIsNotAWholeNumber;
            return false;
        }

        if (!FaultLimits.IsFrequencyOneInAllowed(oneIn))
        {
            refusalKey = TimelineRefusalKeys.OneInOutOfRange;
            return false;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = new FaultFrequency((int)oneIn);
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

    /// <summary>`apply` is there, written as a list or a block rather than one name. ADR-60.</summary>
    public const string ApplyIsNotASingleValue = "error.timeline.applyIsNotASingleValue";
    public const string FaultNotSupported = "error.timeline.faultNotSupported";
    public const string TriggerNotSupported = "error.timeline.triggerNotSupported";
    /// <summary>The step names a modifier this version does not apply.</summary>
    /// <remarks>
    /// ⚠️ THE KEY IT REPLACED WAS error.timeline.modifiersNotSupported AND IT IS GONE
    /// RATHER THAN KEPT. That one meant "this version applies no modifiers at all", which
    /// stopped being true the moment one of them arrived. Leaving it standing would have
    /// left a message in the catalogue that nothing could ever produce - the exact shape
    /// of the dead exit code ADR-52 had to clear out of the help table.
    /// </remarks>
    public const string ModifierNotSupported = "error.timeline.modifierNotSupported";

    /// <summary>The `modifiers` block is present but is not a mapping of names to values.</summary>
    public const string ModifiersAreNotAMapping = "error.timeline.modifiersAreNotAMapping";

    /// <summary>The fault named does not do its work operation by operation.</summary>
    /// <remarks>
    /// 🔴 A DIFFERENT KEY FROM ModifierNotSupported, and the pair is the point. That one
    /// means "the tool will apply this later". This one means "this pairing has no
    /// meaning and no later version will give it one". A person told the first sentence
    /// waits for a release. A person told the second one edits their file.
    /// </remarks>
    public const string FrequencyNotApplicable = "error.timeline.frequencyNotApplicable";

    /// <summary>The `frequency` value is present but is not a mapping.</summary>
    public const string FrequencyIsNotAMapping = "error.timeline.frequencyIsNotAMapping";

    /// <summary>The `frequency` block carries a shape this version does not read.</summary>
    public const string FrequencyNotSupported = "error.timeline.frequencyNotSupported";

    /// <summary>`oneIn` was given something that is not a whole number.</summary>
    public const string OneInIsNotAWholeNumber = "error.timeline.oneInIsNotAWholeNumber";

    /// <summary>`oneIn` was given a number outside what a frequency may be.</summary>
    public const string OneInOutOfRange = "error.timeline.oneInOutOfRange";
    public const string ParametersNotSupported = "error.timeline.parametersNotSupported";
    public const string ClearNotSupported = "error.timeline.clearNotSupported";

    /// <summary>The `with` block is present but is not a mapping of names to values.</summary>
    public const string ParametersAreNotAMapping = "error.timeline.parametersAreNotAMapping";

    /// <summary>The `with` block carries a key this fault does not take.</summary>
    /// <remarks>
    /// 🔴 A DIFFERENT KEY FROM ParametersNotSupported, and the pair is the point. That
    /// one means "this fault takes no parameters at all". This one means "it takes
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
    /// decided by looking at a single step. This one needs its predecessor, because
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

    /// <summary>This step comes after a fault that ends the schedule.</summary>
    /// <remarks>
    /// 🔴 THE SECOND REFUSAL THAT NEEDS AN EARLIER STEP, and the same argument as the one
    /// above, one level down - ADR-58. Under write-protect the medium accepts no bytes, so
    /// the counter a bytesWritten threshold is measured against stops. The step could fire
    /// only inside the system call that protects the medium, which made it depend on the
    /// speed of the machine, and the read only attribute stayed on while the report named
    /// this step as the device's state.
    ///
    /// ⚠️ TEMPORARY, WITH ITS CONDITION NAMED. A trigger that moves while nothing is being
    /// accepted - lifting a fault, time, the application exiting - would give such a step a
    /// moment of its own, and this refusal goes when one arrives.
    ///
    /// no-space ends the schedule too since ADR-65, so the sentence names both faults rather
    /// than the one the step came after - the step's own fault name is what it quotes.
    /// </remarks>
    public const string StepAfterScheduleEnd = "error.timeline.stepAfterScheduleEnd";

    /// <summary>The fault needs a volume and the device block names no file system.</summary>
    /// <remarks>
    /// About the DEVICE the step would run on, which makes it the first refusal here that a
    /// change outside the timeline can lift. The sentence says which line to change.
    /// </remarks>
    public const string FaultNeedsAFileSystem = "error.timeline.faultNeedsAFileSystem";

    /// <summary>`freeBytes` is present but is not a whole number of bytes.</summary>
    public const string FreeBytesIsNotAWholeNumber = "error.timeline.freeBytesIsNotAWholeNumber";

    /// <summary>`freeBytes` is a number, and negative or larger than the device.</summary>
    public const string FreeBytesOutOfRange = "error.timeline.freeBytesOutOfRange";
}
