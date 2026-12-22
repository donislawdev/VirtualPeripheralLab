namespace Vpl.Core.Scenarios;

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
