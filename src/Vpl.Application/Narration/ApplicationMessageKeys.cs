namespace Vpl.Application.Narration;

/// <summary>Translation keys the use cases speak in.</summary>
/// <remarks>
/// Declared beside the use cases that say them since A4a, where they came from the command
/// line's catalogue with the same values - so no sentence moved. The use case owns the KEY and
/// each surface owns the sentence: the command line in Messages, a screen in its own catalogue.
///
/// 🔴 THE REASON KEYS OF THE VERDICT CATALOGUE ARE NOT HERE. They are declared in the core
/// beside the rules that produce them, so the interface and the command line render the same
/// finding in their own words without either owning the vocabulary. The same holds for the
/// six sentences a proof can earn (ProofNarrationKeys) and for the timeline's refusals: the
/// CHOICE between them is a decision, and a decision belongs where a test can reach it
/// without a device.
/// </remarks>
public static class ApplicationMessageKeys
{
    // ----- a scenario run -------------------------------------------------

    public const string ScenarioAccepted = "run.scenarioAccepted";

    public const string ScenarioProvedNothing = "run.provedNothing";

    /// <summary>The scenario asks for no fault, so none was injected and no rule had anything to judge.</summary>
    /// <remarks>
    /// 🔴 NOT "THIS RUN PROVED NOTHING". A scenario with an empty timeline is a healthy device on
    /// purpose, for someone who needs a device and no damage, and there nothing was meant to be
    /// proved - the other sentence would read as a failure of what the scenario asked for.
    /// </remarks>
    public const string ScenarioAsksForNoFault = "run.asksForNoFault";

    /// <summary>At least one requested fault took effect on the operations the device served.</summary>
    /// <remarks>
    /// 🔴 ABOUT THE DEVICE, NOT THE APPLICATION - B03, W14. Until then this key was
    /// faultReachedTheApplication and its sentence credited the application with every
    /// operation the device served, formatting and the system's own writes included.
    /// </remarks>
    public const string FaultTookEffectOnTheDevice = "run.faultTookEffectOnTheDevice";

    /// <summary>Header printed before the per-step refusals.</summary>
    public const string TimelineStepsRefused = "run.timelineStepsRefused";

    // ----- verdicts -------------------------------------------------------

    public const string SoftRuleRaisedToAssertion = "verdict.softRuleRaised";

    public const string UnknownRule = "verdict.unknownRule";

    public const string UnknownRuleWithSuggestion = "verdict.unknownRuleWithSuggestion";

    /// <summary>An entry under assertions that is no rule name at all. Takes its position. ADR-60.</summary>
    public const string AssertionEntryIsNotARuleName = "verdict.entryIsNotARuleName";

    public const string RuleCouldNotBeJudged = "verdict.ruleCouldNotBeJudged";

    /// <summary>A rule the application broke. Takes the rule and the reason.</summary>
    public const string RuleBroken = "verdict.ruleBroken";

    /// <summary>A rule the application kept. Takes the rule and the reason.</summary>
    public const string RuleKept = "verdict.ruleKept";

    /// <summary>A rule whose fault was injected and that still had nothing to judge. Takes the rule and the reason.</summary>
    public const string RuleHadNothingToJudge = "verdict.ruleHadNothingToJudge";

    // ----- the scenario's own values --------------------------------------

    public const string DeviceSectionMissing = "error.device.sectionMissing";

    public const string DeviceFieldNotUnderstood = "error.device.fieldNotUnderstood";

    /// <summary>A refused scenario value carries characters that can rewrite the line.</summary>
    /// <remarks>
    /// Its own key rather than the launch one, because the two send the reader to
    /// different places: that one is about a command that is about to run, this one is
    /// about a file that has already been refused.
    /// </remarks>
    public const string ScenarioValueLooksHostile = "scenario.valueLooksHostile";

    // ----- launching the application --------------------------------------

    /// <summary>The file named as a launch profile could not be read.</summary>
    public const string LaunchProfileNotUsable = "error.launch.profileNotUsable";

    /// <summary>A profile field written as a node kind this version does not read. Takes the path and the field. ADR-60.</summary>
    public const string LaunchProfileFieldOfTheWrongNodeKind = "error.launch.profileFieldOfTheWrongNodeKind";

    /// <summary>The profile was read and carries too little to start anything.</summary>
    public const string LaunchProfileIncomplete = "error.launch.profileIncomplete";

    /// <summary>The program is not a full path to a .exe file. Takes the path and the value. ADR-61.</summary>
    public const string LaunchProfileProgramNotInFull = "error.launch.profileProgramNotInFull";

    /// <summary>The working directory is not a full path. Takes the path and the value. ADR-61.</summary>
    public const string LaunchProfileWorkingDirectoryNotInFull = "error.launch.profileWorkingDirectoryNotInFull";

    /// <summary>The mount folder is not a full path to a folder on a lettered drive. Takes the path and the value. ADR-64.</summary>
    public const string LaunchProfileMountPathNotAFolder = "error.launch.profileMountPathNotAFolder";

    /// <summary>Nobody could be asked and no flag agreed in advance, so nothing ran.</summary>
    public const string LaunchRefusedNobodyToAsk = "error.launch.refusedNobodyToAsk";

    /// <summary>Somebody was asked and did not say yes.</summary>
    public const string LaunchDeclined = "launch.declined";

    /// <summary>Said before the application's own output starts arriving.</summary>
    public const string LaunchStarting = "launch.starting";

    /// <summary>The application finished, and this is ITS exit code rather than ours.</summary>
    public const string LaunchApplicationEnded = "launch.applicationEnded";

    // ----- the device -----------------------------------------------------

    /// <summary>Another run on this machine holds the run lock, so this one created nothing - ADR-67 point 4.</summary>
    public const string RunLockHeldByAnotherRun = "device.runLockHeldByAnotherRun";

    /// <summary>The run lock could not be asked for at all, so this run created nothing. The system's words follow.</summary>
    public const string RunLockUnavailable = "device.runLockUnavailable";

    /// <summary>The device exists and will stay for as long as the application does.</summary>
    public const string DeviceHeldForApplication = "device.heldForApplication";

    /// <summary>The device exists, and the scenario takes it away while the application runs - ADR-76.</summary>
    public const string DeviceHeldUntilPulledOut = "device.heldUntilPulledOut";

    /// <summary>The scenario took the device away at the start, so the application starts without it - ADR-76.</summary>
    public const string DeviceGoneBeforeApplication = "device.goneBeforeApplication";

    /// <summary>
    /// Said before creation: the device will have no file system, so no program saving files
    /// can find it - VolumeReach.NoVolume.
    /// </summary>
    public const string DeviceWithoutVolume = "device.withoutVolume";

    /// <summary>Said before creation: the volume will have neither a drive letter nor a folder - VolumeReach.NoPath.</summary>
    public const string DeviceWithoutPath = "device.withoutPath";

    /// <summary>Where the held device stands, read from its partition: a drive letter.</summary>
    public const string DeviceFoundAtLetter = "device.foundAtLetter";

    /// <summary>Where the held device stands, read from its partition: a folder.</summary>
    public const string DeviceFoundInFolder = "device.foundInFolder";

    /// <summary>Where the held device stands, read from its partition: a drive letter and a folder.</summary>
    public const string DeviceFoundAtLetterAndInFolder = "device.foundAtLetterAndInFolder";

    /// <summary>A letter or a folder was asked for, and the partition carries neither.</summary>
    public const string DeviceFoundNowhere = "device.foundNowhere";

    /// <summary>`vpl device create` released the device it created and proved a fault on.</summary>
    /// <remarks>
    /// Said by DeviceProofRun only. Its sentence says the command does not keep a device
    /// attached, which is true of that command and false of a scenario run - a run says
    /// DeviceReleasedAfterApplication instead (OBS-82).
    /// </remarks>
    public const string DeviceCreatedAndReleased = "device.createdAndReleased";

    /// <summary>A scenario run released the device it held for as long as the application ran.</summary>
    public const string DeviceReleasedAfterApplication = "device.releasedAfterApplication";

    /// <summary>A scenario run released its device, and the application under test never ran on it.</summary>
    /// <remarks>
    /// 🔴 ITS OWN SENTENCE, NOT DeviceReleasedAfterApplication WITH A DIFFERENT ENDING (OBS-124). A
    /// run stopped while the device was created, one whose layout or arming failed and one whose
    /// application could not start all release the device the ordinary way, and that sentence told
    /// each of them their application had run and ended.
    /// </remarks>
    public const string DeviceReleasedWithoutApplication = "device.releasedWithoutApplication";

    /// <summary>Nothing reached the device while the application ran, not one read or write - ADR-66.</summary>
    /// <remarks>
    /// 🔴 ITS OWN SENTENCE BECAUSE IT IS ITS OWN FINDING. Without it, an application
    /// pointed at the wrong drive produces the same report as a fault that failed to
    /// bite, and the person goes looking for a bug in this tool.
    /// </remarks>
    public const string DeviceNeverUsedByApplication = "device.neverUsedByApplication";

    /// <summary>What the device served, refused and accepted while the application ran - ADR-66.</summary>
    /// <remarks>
    /// 🔴 THE SENTENCE CARRIES ITS OWN LIMIT. The counters are the device's, and Windows uses the
    /// device by itself (OBS-117), so the numbers are said together with the fact that they do
    /// not show the application used it.
    /// </remarks>
    public const string DeviceUsedWhileApplicationRan = "device.usedWhileApplicationRan";

    /// <summary>What the application's own processes did on the device, as the input-output monitor saw it - ADR-62.</summary>
    /// <remarks>Arguments: bytes written, files written to, bytes read, operations that failed.</remarks>
    public const string MonitorApplicationOnDevice = "monitor.applicationOnDevice";

    /// <summary>The application's processes did not write, read or fail a single operation on the device - ADR-62.</summary>
    /// <remarks>
    /// 🔴 THE FINDING OBS-117 COULD NOT MAKE. The device was busy with Windows, so its counters could
    /// not say the application stayed away, and the monitor can.
    /// </remarks>
    public const string MonitorApplicationNothingOnDevice = "monitor.applicationNothingOnDevice";

    /// <summary>The monitor saw less than everything. Argument: the reasons as the report spells them.</summary>
    public const string MonitorIncomplete = "monitor.incomplete";

    /// <summary>The monitor did not start. Argument: the reasons as the report spells them.</summary>
    public const string MonitorNotStarted = "monitor.notStarted";

    /// <summary>The device was read again after a dismount, and files are not as they were - ADR-75. Argument: how many.</summary>
    public const string MediumFilesChanged = "medium.filesChanged";

    /// <summary>One of those files. Argument: the sentence about it.</summary>
    public const string MediumFileLine = "medium.fileLine";

    /// <summary>A file that is gone. Argument: its path on the device.</summary>
    public const string MediumFileMissing = "medium.file.missing";

    /// <summary>A file that is there in another version. Argument: its path on the device.</summary>
    public const string MediumFileOtherVersion = "medium.file.otherVersion";

    /// <summary>A file the device does not hold whole. Arguments: its path on the device, the first lost byte.</summary>
    public const string MediumFileDamaged = "medium.file.damaged";

    /// <summary>A file that was removed and is there again. Argument: its path on the device.</summary>
    public const string MediumFileCameBack = "medium.file.cameBack";

    /// <summary>The device was read again after a dismount, and every file is as it was.</summary>
    public const string MediumWhole = "medium.whole";

    /// <summary>Some files could not be compared. Argument: the reasons as the report spells them.</summary>
    public const string MediumPartlyChecked = "medium.partlyChecked";

    /// <summary>The scenario pulled the device out, and none of the application's files is missing from it.</summary>
    public const string MediumNoneMissing = "medium.noneMissing";

    /// <summary>What the files hold was not compared, because the scenario pulled the device out.</summary>
    public const string MediumContentNotCompared = "medium.contentNotCompared";

    /// <summary>The device was not read again, so nobody can say whether a file is lost. Argument: the reasons as the report spells them.</summary>
    public const string MediumNotChecked = "medium.notChecked";

    /// <summary>A release made on the way out of a failure, rather than at the end of a run.</summary>
    public const string DeviceReleasedAfterFailure = "device.releasedAfterFailure";

    /// <summary>The raw status the storage provider gave for a drive letter.</summary>
    public const string DriveLetterStatusWas = "device.driveLetterStatusWas";

    /// <summary>The raw status the storage provider gave for taking a drive letter away - W18.</summary>
    public const string DriveLetterRemovalStatusWas = "device.driveLetterRemovalStatusWas";

    /// <summary>The layout could not be cleared, with the code the system delivered.</summary>
    public const string LayoutClearFailed = "device.layoutClearFailed";

    // ----- proving a fault with the create command's own writes -----------

    /// <summary>The step waits for a byte count this command's own writes never reach.</summary>
    public const string FaultWaitsForAThresholdThisCommandCannotReach =
        "device.faultWaitsForAThresholdThisCommandCannotReach";

    /// <summary>The step asks the fault to spare most operations, and this command has few.</summary>
    public const string FaultStrikesTooRarelyForThisCommand =
        "device.faultStrikesTooRarelyForThisCommand";

    /// <summary>The write the proof rests on did not succeed, so no address is known good.</summary>
    public const string FaultNeedsAProvenWritableRange = "device.faultNeedsAProvenWritableRange";

    /// <summary>This device has no writable range to demonstrate the fault in.</summary>
    /// <remarks>
    /// 🔴 ONE CAUSE ONLY, SINCE 2026-09-06. This key used to be printed on three
    /// different arms and described the third, so two of them handed the reader a true
    /// sentence about a cause that was not theirs. OBS-49 measured what that costs: the
    /// scenario that proves faults carries no file system, and this sentence sent the
    /// diagnosis at one. Its two siblings are the other two arms.
    /// </remarks>
    public const string FaultCannotBeProvenHere = "device.faultCannotBeProvenHere";

    /// <summary>The device is too small to hold one whole sector to corrupt.</summary>
    public const string FaultHasNoWholeSectorToAlter = "device.faultHasNoWholeSectorToAlter";

    /// <summary>The verifying read disagreed with the write BEFORE anything was injected.</summary>
    /// <remarks>
    /// 🔴 ITS OWN MESSAGE, AND ITS OWN EXIT CODE, because this is the one case where
    /// the instrument failed rather than the device. Reporting it as "the fault did not
    /// bite" would blame the device for a reading we already know we cannot trust.
    /// </remarks>
    public const string FaultControlReadDisagrees = "device.faultControlReadDisagrees";
}
