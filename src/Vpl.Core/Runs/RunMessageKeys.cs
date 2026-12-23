namespace Vpl.Core.Runs;

/// <summary>Translation keys for what happens to a run as a whole.</summary>
/// <remarks>
/// Declared in the core beside the decisions that produce them, the same way the timeline
/// and the proof narration keep theirs, so a surface renders a finding in its own words
/// without owning the vocabulary.
/// </remarks>
public static class RunMessageKeys
{
    /// <summary>The release itself threw, so what it managed to undo is unknown.</summary>
    public const string ReleaseThrew = "run.releaseThrew";

    /// <summary>
    /// Windows kept refusing the removal, so the device was pulled out - surpriseRemoval, ADR-68.
    /// Argument: the file name of the program that held it.
    /// </summary>
    public const string SurpriseRemoval = "run.surpriseRemoval";

    /// <summary>The same, when Windows did not say which program held it.</summary>
    public const string SurpriseRemovalHolderUnknown = "run.surpriseRemovalHolderUnknown";

    /// <summary>The connection between Windows and the device was closed on the way and made again.</summary>
    public const string ConnectionRebuilt = "run.connectionRebuilt";

    /// <summary>Interrupted before any device existed. Nothing to release, no report.</summary>
    public const string InterruptedBeforeDevice = "run.interrupted.beforeDevice";

    /// <summary>Interrupted while a device was being created. It is finished, then released.</summary>
    public const string InterruptedWhileCreating = "run.interrupted.whileCreating";

    /// <summary>Interrupted while a device was held. The application ends, the device is released.</summary>
    public const string InterruptedWhileHolding = "run.interrupted.whileHolding";

    /// <summary>Interrupted while the device was being released. The release goes on.</summary>
    public const string InterruptedWhileReleasing = "run.interrupted.whileReleasing";

    /// <summary>A second request in a phase that already answered the first.</summary>
    public const string InterruptedAgain = "run.interrupted.again";

    /// <summary>The application was ended because the run was interrupted. Takes the code it left.</summary>
    public const string ApplicationEndedByInterruption = "run.applicationEndedByInterruption";

    /// <summary>The run was interrupted just before the application would have started.</summary>
    public const string ApplicationNotStartedByInterruption = "run.applicationNotStartedByInterruption";

    /// <summary>
    /// The stop may have left part of the application's tree running. Takes what Windows said - OBS-113.
    /// </summary>
    public const string ApplicationTreeNotEnded = "run.applicationTreeNotEnded";

    /// <summary>
    /// The application ended by itself and left programs running. Takes the programs - ADR-72.
    /// </summary>
    public const string ProgramsLeftRunning = "run.programsLeftRunning";

    /// <summary>The same when something still holds the application's output and nothing says what.</summary>
    public const string OutputStillHeld = "run.outputStillHeld";

    /// <summary>
    /// The application ended on its own while a request to stop was arriving, so its code may be the request's.
    /// </summary>
    public const string ApplicationEndedAroundInterruption = "run.applicationEndedAroundInterruption";

    /// <summary>Something failed that nothing was written to expect. Ends the run with 1.</summary>
    public const string UnexpectedFailure = "run.unexpectedFailure";

    /// <summary>The file asks for faults with "apply" outside the timeline. Takes how many.</summary>
    public const string ApplyOutsideTimeline = "run.applyOutsideTimeline";

    /// <summary>How many requested faults took effect. Takes that count and the requested one.</summary>
    public const string StepsTookEffect = "run.steps.tookEffect";

    /// <summary>A step never switched: the medium accepted fewer bytes than it waited for.</summary>
    public const string StepThresholdNotReached = "run.step.thresholdNotReached";

    /// <summary>A step's threshold was reached and its switch did not complete before the evidence closed.</summary>
    public const string StepSwitchNotCompleted = "run.step.switchNotCompleted";

    /// <summary>A step switched and the next one replaced it before any operation reached the device.</summary>
    public const string StepReplacedBeforeAnyOperation = "run.step.replacedBeforeAnyOperation";

    /// <summary>A step switched and nothing it could do showed on the device while it held.</summary>
    public const string StepNoEffect = "run.step.noEffect";

    /// <summary>A device existed and the schedule never reached it.</summary>
    public const string StepNotArmed = "run.step.notArmed";

    /// <summary>A step took effect. Takes its number, its fault and what it did (one of the StepEffect lines).</summary>
    public const string StepTookEffect = "run.step.tookEffect";

    /// <summary>What a step refusing operations did over its own period. Takes the count.</summary>
    public const string StepEffectRefused = "run.step.effect.refused";

    /// <summary>What write-protect did: the system holds the medium read only. Takes nothing.</summary>
    public const string StepEffectReadOnly = "run.step.effect.readOnly";

    /// <summary>What a step altering data did over its own period. Takes the byte count.</summary>
    public const string StepEffectAltered = "run.step.effect.altered";

    /// <summary>What a step delaying operations did over its own period. Takes the count.</summary>
    public const string StepEffectDelayed = "run.step.effect.delayed";

    /// <summary>What a step withholding writes did. Takes the bytes not kept, the bytes flushed and the flush requests.</summary>
    public const string StepEffectWithheld = "run.step.effect.withheld";

    /// <summary>What no-space did: the free space left once it was armed. Takes the byte count.</summary>
    public const string StepEffectFreeSpace = "run.step.effect.freeSpace";

    /// <summary>What abrupt-disconnect did: the system stopped showing the disk. Takes nothing.</summary>
    public const string StepEffectGone = "run.step.effect.gone";

    /// <summary>A step took effect and no instrument names what it did. Takes nothing.</summary>
    public const string StepEffectUnnamed = "run.step.effect.unnamed";

    /// <summary>A step's effect with its frequency modifier. Takes the effect, the strikes and the candidates.</summary>
    public const string StepEffectWithStrikes = "run.step.effect.withStrikes";

    /// <summary>no-space found the volume fuller than asked and was armed without a ballast - ADR-65 point 5.</summary>
    /// <remarks>Takes the free space read back and the free space the scenario asked for.</remarks>
    public const string VolumeWasAlreadyFuller = "run.volumeWasAlreadyFuller";

    /// <summary>Arming refused the schedule, so the application was not started. B04.</summary>
    public const string ApplicationNotStartedArmingFailed = "run.applicationNotStartedArmingFailed";

    /// <summary>Some of the application's output could not be relayed. Takes the reason.</summary>
    /// <remarks>
    /// Here since A4a, from the launch adapter, with the same value. It describes a field of
    /// LaunchOutcome, which is the core's, and the use case that says it cannot reach the
    /// adapter. The value keeps its "error.launch" prefix so no sentence moves.
    /// </remarks>
    public const string OutputNotRelayed = "error.launch.outputNotRelayed";
}
