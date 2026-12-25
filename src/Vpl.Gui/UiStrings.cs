using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Gui;

/// <summary>
/// The single place where a translation key becomes text a person reads on screen.
/// </summary>
/// <remarks>
/// The same shape as the command line catalogue and for the same reason: user facing
/// text is never a literal anywhere else, so there is exactly one place to look when
/// the wording is wrong and exactly one place to translate.
///
/// This is the half the command line does not have. The command line is English only
/// by rule, so its catalogue is the whole thing rather than one language of several.
/// The interface IS translated, which is why the lookup below takes a culture and why
/// a second language is a new table rather than a change to any view.
///
/// Fault names and scenario field names stay English in every language. They are
/// identifiers that travel inside scenario files and other people's repositories, not
/// prose, and translating them would break the files rather than help the reader.
/// </remarks>
public static class UiStrings
{
    /// <summary>The product's own name, which every title ends with.</summary>
    public const string WindowTitle = "gui.window.title";

    /// <summary>
    /// How a screen name and the product name make a title bar.
    /// </summary>
    /// <remarks>
    /// A key rather than punctuation in the code, because the order of the two halves is
    /// a translation decision. It is also the first sentence in this catalogue to take an
    /// argument at all, which is what made the missing formatting in Render reachable.
    /// </remarks>
    public const string WindowTitleFormat = "gui.window.titleFormat";
    public const string GalleryHeading = "gui.gallery.heading";
    public const string GalleryExplanation = "gui.gallery.explanation";
    public const string ActionPreview = "gui.action.preview";
    public const string ActionClose = "gui.action.close";
    public const string ActionOverlong = "gui.action.overlong";
    public const string CaptionButtons = "gui.caption.buttons";
    public const string CaptionType = "gui.caption.type";
    public const string CaptionVerdicts = "gui.caption.verdicts";
    public const string CaptionLongest = "gui.caption.longest";
    public const string CaptionInputs = "gui.caption.inputs";
    public const string CaptionStates = "gui.caption.states";
    public const string CaptionResidue = "gui.caption.residue";
    public const string CaptionPathRow = "gui.caption.pathRow";
    public const string SampleScenarioPath = "gui.sample.scenarioPath";
    public const string SampleOverlongPath = "gui.sample.overlongPath";
    public const string SampleDisplay = "gui.sample.display";
    public const string SampleTitle = "gui.sample.title";
    public const string SampleBody = "gui.sample.body";
    public const string SampleCaption = "gui.sample.caption";
    public const string SampleDisabled = "gui.sample.disabled";
    public const string SampleLongest = "gui.sample.longest";

    // ----- the two device screens ------------------------------------------
    //
    // WHAT IS DELIBERATELY NOT HERE: the names of the plan fields. sizeBytes,
    // sectorSize, removable and the rest are scenario field names - identifiers
    // that travel inside other people's files - so they stay English in every
    // language, exactly as fault names and verdict statuses do. Translating them
    // would teach a Polish reader a vocabulary their scenario file cannot use.
    public const string ScenarioFileLabel = "gui.device.scenarioFile";
    public const string PlanHeading = "gui.device.planHeading";
    public const string Unspecified = "gui.device.unspecified";
    public const string MissingForCreation = "gui.device.missingForCreation";
    public const string NothingLoadedYet = "gui.device.nothingLoadedYet";

    /// <summary>W18, R11: the file is being read off the interface thread.</summary>
    public const string ReadingScenario = "gui.device.readingScenario";

    public const string PreviewHeading = "gui.preview.heading";
    public const string PreviewExplanation = "gui.preview.explanation";

    public const string CreateHeading = "gui.create.heading";
    public const string CreateExplanation = "gui.create.explanation";
    public const string ActionCreate = "gui.action.create";
    public const string VirtualDeviceBadge = "gui.create.virtualBadge";
    public const string CreateReady = "gui.create.ready";
    public const string CreateBlocked = "gui.create.blocked";
    public const string CreateSucceeded = "gui.create.succeeded";
    public const string CreateFailed = "gui.create.failed";
    public const string FileSystemNotCreated = "gui.create.fileSystemNotCreated";
    public const string FileSystemDiffers = "gui.create.fileSystemDiffers";

    /// <summary>
    /// The states creating and releasing pass through, which used to be invisible.
    /// </summary>
    /// <remarks>
    /// Creating a device reaches the storage layer and the waits on that path add up to
    /// tens of seconds. The window used to spend them frozen, with nothing on screen
    /// saying why, because the call was made on the interface thread. These are the
    /// sentences that say what is happening while it happens.
    /// </remarks>
    public const string CreateWorking = "gui.create.working";
    public const string CreateThrew = "gui.create.threw";
    public const string ReleaseWorking = "gui.create.releaseWorking";
    public const string ReleaseSucceeded = "gui.create.releaseSucceeded";
    public const string ReleaseFailed = "gui.create.releaseFailed";
    public const string ReleaseHasSomethingToRead = "gui.create.releaseHasSomethingToRead";

    /// <summary>The status line while the window holds its device, and after it let go.</summary>
    /// <remarks>
    /// Until W12 the status line kept whatever the last wait had put there, so a device
    /// already made sat under "Creating the device... can take up to a minute" (OBS-83).
    /// Every phase of the window's custody now names its own sentence.
    /// </remarks>
    public const string CreateHolding = "gui.create.holding";
    public const string CreateSpent = "gui.create.spent";
    public const string UnhandledFailureTitle = "gui.app.unhandledFailureTitle";
    public const string UnhandledFailure = "gui.app.unhandledFailure";

    // Why loading stopped. One key per case rather than one general apology,
    // because inviolable rule 1 is about saying what actually happened.
    public const string ScenarioNotFound = "gui.scenario.notFound";
    public const string ScenarioUnreadable = "gui.scenario.unreadable";
    public const string ScenarioTooLarge = "gui.scenario.tooLarge";
    public const string ScenarioTooDeep = "gui.scenario.tooDeep";
    public const string ScenarioUsesAnchor = "gui.scenario.usesAnchor";
    public const string ScenarioUsesAlias = "gui.scenario.usesAlias";
    public const string ScenarioUsesTypeTag = "gui.scenario.usesTypeTag";
    public const string ScenarioNotParseable = "gui.scenario.notParseable";
    public const string ScenarioForbiddenField = "gui.scenario.forbiddenField";
    public const string ScenarioSectionWrongNodeKind = "gui.scenario.sectionWrongNodeKind";
    public const string DeviceSectionMissing = "gui.scenario.deviceSectionMissing";
    public const string DeviceFieldNotUnderstood = "gui.scenario.deviceFieldNotUnderstood";

    // ----- picking a file ----------------------------------------------------
    //
    // The file type lists are text a person reads in the picker, so they are translated
    // like every other sentence. The patterns after each bar are syntax the picker parses,
    // which is why the semicolons between them are not prose.
    public const string ActionBrowse = "gui.action.browse";
    public const string ScenarioFileFilter = "gui.file.scenarioFilter";
    public const string ApplicationFileFilter = "gui.file.applicationFilter";

    // ----- the run screen ------------------------------------------------------
    public const string RunHeading = "gui.run.heading";
    public const string RunExplanation = "gui.run.explanation";
    public const string RunScenarioSection = "gui.run.scenarioSection";
    public const string RunApplicationSection = "gui.run.applicationSection";
    public const string ApplicationFileLabel = "gui.run.applicationFile";
    public const string ApplicationHint = "gui.run.applicationHint";
    public const string MountFolderLabel = "gui.run.mountFolder";
    public const string MountFolderHint = "gui.run.mountFolderHint";
    public const string FactMountFolder = "gui.run.fact.mountFolder";
    public const string ActionRun = "gui.action.run";
    public const string ActionStop = "gui.action.stop";
    public const string RunIdle = "gui.run.idle";
    public const string RunResultSection = "gui.run.resultSection";
    public const string RunLogSection = "gui.run.logSection";
    public const string ApplicationOutputSection = "gui.run.outputSection";
    public const string RunLogEmpty = "gui.run.logEmpty";
    public const string ApplicationOutputEmpty = "gui.run.outputEmpty";
    public const string RunLogLinesDropped = "gui.run.logLinesDropped";
    public const string ActionCopyLog = "gui.action.copyLog";
    public const string ActionCopied = "gui.action.copied";
    public const string ActionNotCopied = "gui.action.notCopied";
    public const string ActivityStarting = "gui.run.activityStarting";
    public const string ActivityWorking = "gui.run.activityWorking";
    public const string ActivityStopping = "gui.run.activityStopping";
    public const string ActivityFinishing = "gui.run.activityFinishing";
    public const string ActionSaveReport = "gui.action.saveReport";
    public const string RunVerdictsCaption = "gui.run.verdictsCaption";

    // The facts under a run's headline. The labels are prose. The values carry numbers,
    // names and drive letters, which are data and are never translated.
    public const string FactExitCode = "gui.run.fact.exitCode";
    public const string FactFaults = "gui.run.fact.faults";
    public const string FactFaultsValue = "gui.run.fact.faultsValue";
    public const string FactApplication = "gui.run.fact.application";
    public const string FactApplicationExited = "gui.run.fact.applicationExited";
    public const string FactApplicationNotStarted = "gui.run.fact.applicationNotStarted";
    public const string FactApplicationNotRequested = "gui.run.fact.applicationNotRequested";
    public const string FactDevice = "gui.run.fact.device";
    public const string FactDeviceValue = "gui.run.fact.deviceValue";
    public const string FactDeviceNone = "gui.run.fact.deviceNone";

    // What each timeline step did, one line per step - the line itself is the run's own
    // (FaultStepEffect), so the card and the command line say it the same way.
    public const string FactFaultEffects = "gui.run.fact.faultEffects";
    public const string FactFaultEffectLine = "gui.run.fact.faultEffectLine";
    public const string FactFaultEffectNone = "gui.run.fact.faultEffectNone";

    // What the device did while the application ran - ADR-66.
    public const string FactApplicationPeriod = "gui.run.fact.applicationPeriod";
    public const string FactApplicationPeriodNothing = "gui.run.fact.applicationPeriodNothing";
    public const string FactApplicationPeriodValue = "gui.run.fact.applicationPeriodValue";

    // What the application's own processes did on the device, as the input-output monitor saw it - ADR-62.
    public const string FactApplicationFiles = "gui.run.fact.applicationFiles";
    public const string FactApplicationFilesValue = "gui.run.fact.applicationFilesValue";
    public const string FactApplicationFilesNothing = "gui.run.fact.applicationFilesNothing";
    public const string FactApplicationFilesIncomplete = "gui.run.fact.applicationFilesIncomplete";
    public const string FactApplicationFilesUnknown = "gui.run.fact.applicationFilesUnknown";
    public const string FactMedium = "gui.run.fact.medium";
    public const string FactMediumWhole = "gui.run.fact.mediumWhole";
    public const string FactMediumChanged = "gui.run.fact.mediumChanged";
    public const string FactMediumPartly = "gui.run.fact.mediumPartly";
    public const string FactMediumNoneMissing = "gui.run.fact.mediumNoneMissing";
    public const string FactMediumContentNotCompared = "gui.run.fact.mediumContentNotCompared";
    public const string FactMediumNotChecked = "gui.run.fact.mediumNotChecked";

    /// <summary>The headline of a finished run and the sentence under it, one pair per way it can end.</summary>
    /// <remarks>
    /// Which pair a run gets is RunScreenModel.HeadlineKeysOf. Each headline says first
    /// whether the run is a finding about the application at all, because the commonest
    /// misreading of a test tool is taking its own failure for the application's.
    /// </remarks>
    public const string RunReadOnlyHeadline = "gui.run.readOnly.headline";
    public const string RunReadOnlyExplanation = "gui.run.readOnly.explanation";
    public const string RunOkHeadline = "gui.run.ok.headline";
    public const string RunOkExplanation = "gui.run.ok.explanation";
    public const string RunAssertionFailedHeadline = "gui.run.assertionFailed.headline";
    public const string RunAssertionFailedExplanation = "gui.run.assertionFailed.explanation";
    public const string RunNotEvaluableHeadline = "gui.run.notEvaluable.headline";
    public const string RunNotEvaluableExplanation = "gui.run.notEvaluable.explanation";
    public const string RunRuleBrokenHeadline = "gui.run.ruleBroken.headline";
    public const string RunRuleBrokenExplanation = "gui.run.ruleBroken.explanation";
    public const string RunFaultNotInjectedHeadline = "gui.run.faultNotInjected.headline";
    public const string RunFaultNotInjectedExplanation = "gui.run.faultNotInjected.explanation";
    public const string RunInterruptedHeadline = "gui.run.interrupted.headline";
    public const string RunInterruptedExplanation = "gui.run.interrupted.explanation";
    public const string RunTerminatedHeadline = "gui.run.terminated.headline";
    public const string RunTerminatedExplanation = "gui.run.terminated.explanation";
    public const string RunRefusedHeadline = "gui.run.refused.headline";
    public const string RunRefusedExplanation = "gui.run.refused.explanation";
    public const string RunDeclinedHeadline = "gui.run.declined.headline";
    public const string RunDeclinedExplanation = "gui.run.declined.explanation";
    public const string RunScenarioWrongHeadline = "gui.run.scenarioWrong.headline";
    public const string RunScenarioWrongExplanation = "gui.run.scenarioWrong.explanation";
    public const string RunNotPossibleHeadline = "gui.run.notPossible.headline";
    public const string RunNotPossibleExplanation = "gui.run.notPossible.explanation";
    public const string RunToolFailedHeadline = "gui.run.toolFailed.headline";
    public const string RunToolFailedExplanation = "gui.run.toolFailed.explanation";

    // ----- gallery samples for the run screen's parts --------------------------
    public const string CaptionSection = "gui.caption.section";
    public const string CaptionBadge = "gui.caption.badge";
    public const string CaptionResult = "gui.caption.result";
    public const string CaptionLog = "gui.caption.log";
    public const string CaptionCopyButton = "gui.caption.copyButton";
    public const string CaptionElevationOffer = "gui.caption.elevationOffer";
    public const string CaptionActivityBadge = "gui.caption.activityBadge";
    public const string CaptionScenarioSummary = "gui.caption.scenarioSummary";
    public const string SampleScenarioDescription = "gui.sample.scenarioDescription";
    public const string SampleSectionHeading = "gui.sample.sectionHeading";
    public const string SampleApplicationPath = "gui.sample.applicationPath";
    public const string SampleMountFolderPath = "gui.sample.mountFolderPath";
    public const string SampleVerdictReason = "gui.sample.verdictReason";
    public const string SampleReportPath = "gui.sample.reportPath";

    // ----- reading a scenario: refusals every screen words the same ------------
    public const string ScenarioSchemaRefused = "gui.scenario.schemaRefused";
    public const string ScenarioSchemaTooNew = "gui.scenario.schemaTooNew";
    public const string ScenarioMetaRefused = "gui.scenario.metaRefused";

    // ----- what a scenario says about itself, under its row ---------------------
    public const string ScenarioNameField = "gui.scenario.nameField";
    public const string ScenarioDescriptionField = "gui.scenario.descriptionField";
    public const string ScenarioDescriptionShortened = "gui.scenario.descriptionShortened";

    // ----- the run screen while it works ---------------------------------------
    public const string RunScenarioReady = "gui.run.scenarioReady";
    public const string RunScenarioPathChanged = "gui.run.scenarioPathChanged";
    public const string RunWorkingReadOnly = "gui.run.workingReadOnly";
    public const string RunPhaseBeforeDevice = "gui.run.phase.beforeDevice";
    public const string RunPhaseCreatingDevice = "gui.run.phase.creatingDevice";
    public const string RunPhaseHoldingDevice = "gui.run.phase.holdingDevice";
    public const string RunPhaseReleasingDevice = "gui.run.phase.releasingDevice";
    public const string RunStopping = "gui.run.stopping";
    public const string RunWillClose = "gui.run.willClose";
    public const string RunFinished = "gui.run.finished";
    public const string RunStayedOpen = "gui.run.stayedOpen";
    public const string RunThrew = "gui.run.threw";
    public const string StopQuestion = "gui.run.stopQuestion";
    public const string StopQuestionClosing = "gui.run.stopQuestionClosing";
    public const string ActionConfirmStop = "gui.action.confirmStop";
    public const string ActionKeepRunning = "gui.action.keepRunning";
    public const string ElevationOffer = "gui.run.elevationOffer";
    public const string ActionRestartAsAdministrator = "gui.action.restartAsAdministrator";
    public const string ElevationDeclined = "gui.run.elevationDeclined";
    public const string ElevationNotStarted = "gui.run.elevationNotStarted";
    public const string HandoverRefused = "gui.run.handoverRefused";
    public const string HandoverLeftBehind = "gui.run.handoverLeftBehind";
    public const string FactApplicationStopped = "gui.run.fact.applicationStopped";
    public const string FactDeviceNotReleased = "gui.run.fact.deviceNotReleased";
    public const string FactDeviceNoLetter = "gui.run.fact.deviceNoLetter";

    // ----- saving the report ----------------------------------------------------
    //
    // The file name is offered in the screen's language because a person reads it in the
    // dialog and can change it. It is a file name, so it keeps to letters a file system takes
    // anywhere.
    public const string ReportFileFilter = "gui.report.filter";
    public const string ReportFileName = "gui.report.fileName";
    public const string ReportSaved = "gui.report.saved";
    public const string ReportNotSaved = "gui.report.notSaved";

    // ----- the consent window ---------------------------------------------------
    public const string ConsentHeading = "gui.consent.heading";
    public const string ConsentExplanation = "gui.consent.explanation";
    public const string ConsentLooksHostile = "gui.consent.looksHostile";
    public const string ConsentProgram = "gui.consent.program";
    public const string ConsentArgument = "gui.consent.argument";
    public const string ConsentArgumentEmpty = "gui.consent.argumentEmpty";
    public const string ConsentWorkingDirectory = "gui.consent.workingDirectory";
    public const string ConsentMountPath = "gui.consent.mountPath";
    public const string ConsentNoArguments = "gui.consent.noArguments";
    public const string ConsentNoWorkingDirectory = "gui.consent.noWorkingDirectory";
    public const string ConsentFormAsWritten = "gui.consent.form.asWritten";
    public const string ConsentFormRevealed = "gui.consent.form.revealed";
    public const string ConsentFormBytes = "gui.consent.form.bytes";
    public const string ActionStartProgram = "gui.action.startProgram";
    public const string ActionDoNotStart = "gui.action.doNotStart";

    private static readonly Dictionary<string, string> English = SessionStrings.InEnglish(ManualStrings.InEnglish(new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
        [WindowTitleFormat] = "{0} - {1}",
        [GalleryHeading] = "Control gallery",
        [GalleryExplanation] =
            "Every control in every state, on one screen. Drift becomes visible here "
            + "instead of being discovered after five screens.",
        [ActionPreview] = "Preview device",
        [ActionClose] = "Close",
        [ActionOverlong] = "A caption far longer than any button should ever be given",
        [CaptionButtons] = "Buttons: normal, disabled, empty, overlong, then primary and danger, each also disabled",
        [CaptionType] = "Typography: every step of the closed scale",
        [CaptionVerdicts] = "Verdicts: shape and label, never colour alone",
        [CaptionLongest] = "The longest translation this project allows",
        [CaptionInputs] = "Inputs: normal, disabled",
        [CaptionStates] = "In progress, then the two endings a run can have",
        [CaptionResidue] = "What a run could not tidy up",
        [CaptionPathRow] = "File path row: normal, disabled, empty, overlong path, then the application row and the folder row",
        [SampleScenarioPath] = "scenarios/dying-pendrive.yaml",
        [SampleOverlongPath] =
            "scenarios/library/removable/a-scenario-name-far-longer-than-any-field-"
            + "can-show-at-once-so-the-row-has-to-give-way-without-pushing-the-button.yaml",
        [SampleDisplay] = "Display",
        [SampleTitle] = "Title",
        [SampleBody] = "Body text, the step everything else is measured against.",
        [SampleCaption] = "Caption, the floor below which no text size exists.",
        [SampleDisabled] = "Disabled text, dimmed but still legible.",
        [SampleLongest] =
            "A device reported a capacity different from the one it has, so writes past "
            + "the real end were accepted and lost, and the run could not judge the rule "
            + "that depends on them.",

        [ScenarioFileLabel] = "Scenario file",
        [PlanHeading] = "Device plan",
        [Unspecified] = "The scenario does not say:",
        [MissingForCreation] = "Creating a device needs these stated:",
        [NothingLoadedYet] = "No scenario yet. Choose a file with Browse, or type or paste its path.",
        [ReadingScenario] =
            "Reading the scenario. A file on a slow or remote drive can take a while, and "
            + "this window stays usable while it happens.",

        [PreviewHeading] = "Device preview",
        [PreviewExplanation] =
            "Reads a scenario and shows the device it describes. Nothing is created and "
            + "nothing is written.",

        [CreateHeading] = "Create device",
        [CreateExplanation] =
            "Reads a scenario and builds the device it describes. This one does create a "
            + "device, and it is released when the window closes.",
        [ActionCreate] = "Create device",
        [VirtualDeviceBadge] = "VIRTUAL DEVICE",
        [CreateReady] = "Ready to create. Nothing has been created yet.",
        [CreateBlocked] = "Cannot create until the scenario states every property below.",
        [CreateSucceeded] = "Device created.",
        [CreateFailed] = "The device was not created.",
        [FileSystemNotCreated] =
            "The device was created and the file system was not, so it is not the device the "
            + "scenario describes.",
        [FileSystemDiffers] =
            "The file system created is not the one the scenario named. FAT12 and FAT16 share "
            + "one name in the formatting API, so asking for one can produce the other.",
        [CreateWorking] =
            "Creating the device. This reaches the storage layer and can take up to a "
            + "minute. This window stays usable while it happens.",
        [CreateThrew] =
            "The storage layer ended with an error rather than an answer, so this window "
            + "cannot say whether a device exists. What it does know is below.",
        [ReleaseWorking] = "Releasing the device before this window closes.",
        [ReleaseSucceeded] = "Device released.",
        [ReleaseFailed] =
            "The device was not fully released. It may still be attached to this machine.",
        [ReleaseHasSomethingToRead] =
            "This window stayed open because there is something above to read. Close it "
            + "again to leave.",
        [CreateHolding] =
            "The device is attached and stays attached while this window is open. Closing "
            + "the window releases it.",
        [CreateSpent] = "This window has released its device and does not create a second one.",
        [RunMessageKeys.ReleaseThrew] =
            "The release stopped with an error partway through, so the device may still be "
            + "attached. The error follows.",
        [RunMessageKeys.ConnectionRebuilt] =
            "While the device existed, a message arrived that this tool could not read. It closed the "
            + "connection between Windows and the device, and Windows had to connect again. The "
            + "application may have waited a few seconds for the device at that moment. That wait came "
            + "from this tool, not from the scenario.",
        [RunMessageKeys.SurpriseRemoval] =
            "Windows would not remove the device while {0} still had it open, so it was pulled out "
            + "the way a cable is pulled. The device is gone. Windows may log the disk as removed by "
            + "surprise, and that came from this release, not from the application you tested.",
        [RunMessageKeys.SurpriseRemovalHolderUnknown] =
            "Windows would not remove the device because some program still had it open, so it was "
            + "pulled out the way a cable is pulled. The device is gone. Windows may log the disk as "
            + "removed by surprise, and that came from this release, not from the application you "
            + "tested.",
        [UnhandledFailureTitle] = "Virtual Peripheral Lab stopped unexpectedly",
        [UnhandledFailure] =
            "The interface stopped with a failure it could not handle. Because a device "
            + "may have been attached, releasing it was attempted before this message. "
            + "What that attempt found is listed below.",

        [ScenarioNotFound] = "There is no file at that path.",
        [ScenarioUnreadable] = "The file is there and could not be read.",
        [ScenarioTooLarge] = "Larger than this tool will read at all.",
        [ScenarioTooDeep] = "Nested deeper than this tool will walk.",
        [ScenarioUsesAnchor] = "The file carries an anchor, which a scenario may not.",
        [ScenarioUsesAlias] = "The file carries an alias, which a scenario may not.",
        [ScenarioUsesTypeTag] = "The file carries an explicit type tag, which a scenario may not.",
        [ScenarioNotParseable] = "The file could not be turned into a document.",
        [ScenarioForbiddenField] = "The scenario carries a field it may not have.",
        [ScenarioSectionWrongNodeKind] =
            "A section of the scenario is written in a form this version does not read: "
            + "meta and device are blocks of fields, timeline and assertions are lists.",
        [DeviceSectionMissing] = "The scenario has no device section.",
        [DeviceFieldNotUnderstood] = "A device field carries a value outside its vocabulary.",

        // The executor's own keys. It emits keys and never sentences, so every surface
        // renders them in its own words - the command line in English by rule, this one
        // in whichever language is on.
        [AdapterMessageKeys.AdministratorRequired] =
            "Creating a device needs administrator rights. Without them Windows reports that "
            + "the iSCSI service does not exist, which is not true.",
        [Vpl.Core.Scenarios.DeviceRefusalKeys.PropertiesMissingForCreation] =
            "The scenario leaves properties unsaid that a device cannot be built without.",
        [AdapterMessageKeys.InitiatorServiceUnavailable] =
            "The iSCSI initiator service could not be started, so nothing could be attached.",
        [AdapterMessageKeys.PortUnavailable] =
            "Port 3260 on 127.0.0.1 is already in use. An interrupted run may still hold it.",
        [ApplicationMessageKeys.RunLockHeldByAnotherRun] =
            "Another run of this tool is holding a device on this machine, so nothing was created. "
            + "Wait until it has finished and released its device, then try again.",
        [ApplicationMessageKeys.RunLockUnavailable] =
            "The tool could not check whether another run is holding a device on this machine, "
            + "so nothing was created. What the system said is below.",
        [AdapterMessageKeys.DeviceNeverAppeared] =
            "No disk carrying this run's serial number appeared, so the device cannot be "
            + "identified and nothing was written to it.",
        [AdapterMessageKeys.CreationThrew] =
            "Creating the device ended with an error rather than an answer, so what it had "
            + "built was taken down again. Anything still on this machine is named separately.",
        [AdapterMessageKeys.CreationCleanupIncomplete] =
            "Taking the device down after that error did not finish, so it may still be "
            + "attached to this machine.",
        [AdapterMessageKeys.DeviceNotHeld] = "That device is not held by this run.",
        // The repair is the measured one (OBS-107): a restart of the iSCSI service leaves the session.
        [AdapterMessageKeys.DeviceStillAttached] =
            "The device was asked to go away and is still attached: Windows most likely refused to "
            + "remove it because something still had its volume open. Its iSCSI session stays on this "
            + "machine until it is logged out - restarting the iSCSI service does not remove it. The "
            + "next run logs it out before it creates a device. To do it now, run "
            + "\"iscsicli SessionList\" as administrator, find the session whose target name starts "
            + "with iqn.2026-08.dev.vpl, and run \"iscsicli LogoutTarget\" with that session's id.",
        [AdapterMessageKeys.ReleaseNotConfirmed] =
            "The disk is gone, but Windows did not answer whether its iSCSI session ended too, so it "
            + "is not certain that the device was released. If a session was left behind, the next run "
            + "ends it before it creates a device.",
        [AdapterMessageKeys.WriteFailed] = "Writing to the device failed.",
        [AdapterMessageKeys.FileSystemNotCreated] =
            "The file system could not be created on the new device.",
        [AdapterMessageKeys.FileSystemDiffers] =
            "The file system created is not the one the scenario named.",
        [AdapterMessageKeys.LayoutNotAdopted] =
            "The system did not adopt the partition layout written to this device.",
        [AdapterMessageKeys.DeviceTooLargeForThisMachine] =
            "This machine could not spare the memory for a device that size.",
        [AdapterMessageKeys.EarlierDeviceRemoved] =
            "An earlier run was interrupted and left its device on this machine. It was removed "
            + "before this device was created.",
        [AdapterMessageKeys.LeftoverDeviceFound] =
            "An earlier run was interrupted and left its device on this machine, and it could not be "
            + "confirmed that it is gone. That device is not used, a new one was created.",
        [AdapterMessageKeys.InitiatorServiceLeftRunning] =
            "The iSCSI initiator service was started for this run and is left running. "
            + "Stopping it would disconnect other storage attached through it.",
        [AdapterMessageKeys.MediumLeftProtected] =
            "The read only attribute could not be taken back off this run's disk. Windows "
            + "remembers it, so every device created afterwards will come up read only "
            + "until it is cleared.",
        [AdapterMessageKeys.TargetEntryRemains] =
            "The target entry stays in the initiator's list until the iSCSI service restarts. "
            + "This tool will not restart a service other people share.",
        [AdapterMessageKeys.ExecutorAlreadyHolds] =
            "This run already holds a device. Release it before asking for another.",
        [AdapterMessageKeys.ReadFailed] = "Reading back from the device failed.",

        // The drive letter family. Five keys rather than one, because the repair differs
        // every time: a letter in use is the scenario's problem, an invalid one is a typing
        // mistake, and access denied is the machine's.
        [AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive] =
            "The folder for the device is not on a local fixed NTFS drive, and Windows mounts a "
            + "volume only in a folder on one. Nothing was created. Choose a folder on a drive like C:.",
        [AdapterMessageKeys.MountFolderNotEmpty] =
            "The folder for the device holds files, and mounting the device there would hide them. "
            + "Nothing was created and nothing in the folder was touched. Choose an empty folder, or a "
            + "name that does not exist yet.",
        [AdapterMessageKeys.MountFolderInUse] =
            "Another volume is mounted in the folder for the device right now, and it is not this "
            + "tool's to take away. Nothing was created. Choose another folder.",
        [AdapterMessageKeys.MountFolderParentMissing] =
            "Neither the folder for the device nor the folder above it exists. Only the last folder "
            + "is created, so a mistyped path cannot grow a tree of folders. Nothing was created.",
        [AdapterMessageKeys.MountFolderNotAPlainFolder] =
            "The folder for the device is a link, a junction or a file rather than a plain folder, "
            + "and this tool mounts nothing behind a link. Nothing was created. Choose a plain folder.",
        [AdapterMessageKeys.MountFolderNotCreated] =
            "The folder for the device did not exist and could not be created. Nothing else was "
            + "created. Check that you may create folders there.",
        [AdapterMessageKeys.MountFolderLeftoverNotCleared] =
            "The folder for the device holds a mount point whose volume is gone, left by an earlier "
            + "run, and it could not be cleared. Nothing was created. Run mountvol with the folder and "
            + "/D, then try again.",
        [AdapterMessageKeys.MountFolderLeftoverCleared] =
            "The folder for the device held a mount point whose volume is gone, left by an earlier "
            + "run that did not release its device. It was cleared before this run mounted its own "
            + "device there - Windows would otherwise have mounted the old device there again.",
        [AdapterMessageKeys.MountPathNotAdded] =
            "The device was created and Windows would not mount it in the folder. An application "
            + "pointed at the folder would have written into the folder itself, on your own disk, so "
            + "the run stopped here and the device was released.",
        [AdapterMessageKeys.MountPointLeftInFolder] =
            "After the release a mount point is still in the folder for the device. Run mountvol with "
            + "the folder and /D to clear it - otherwise Windows may mount a later device there by "
            + "itself.",
        [AdapterMessageKeys.MountFolderNotRemoved] =
            "This run created the folder for the device and did not remove it, because something is "
            + "in it now or it would not go. Nothing in it was deleted.",
        [AdapterMessageKeys.DriveLetterAlreadyInUse] =
            "The drive letter the scenario named is already taken. Nothing was created.",
        [AdapterMessageKeys.DriveLetterNotValid] =
            "Windows does not accept that as a drive letter.",
        [AdapterMessageKeys.DriveLetterAccessDenied] =
            "This run may not assign drive letters. That needs administrator rights.",
        [AdapterMessageKeys.DriveLetterPartitionMissing] =
            "There is no partition to attach a drive letter to.",
        [AdapterMessageKeys.DriveLetterNotAssigned] =
            "The drive letter could not be assigned and the storage layer did not say why.",
        [AdapterMessageKeys.DriveLetterNotRemoved] =
            "Windows gave the device a drive letter of its own and it could not be taken away.",

        // The fault family. All three say the run proved nothing, and they say it
        // differently on purpose - rule 1 forbids a run that did less than it promised
        // from being quiet about which of these happened.
        [AdapterMessageKeys.FaultNotSupported] =
            "This version cannot inject the fault the scenario asked for. Nothing was injected.",
        [AdapterMessageKeys.NoDeviceToFault] =
            "A fault was asked for before any device existed, so there was nothing to act on.",
        [AdapterMessageKeys.FaultHasNowhereToBite] =
            "This device is too small to hold the range the fault would touch.",
        [AdapterMessageKeys.MediumCouldNotBeProtected] =
            "Windows would not hold this device as read only, so write-protect is not armed.",
        [AdapterMessageKeys.VolumeToFillNotFound] =
            "The volume on this run's device could not be found, so no-space is not armed.",
        [AdapterMessageKeys.VolumeCouldNotBeFilled] =
            "The volume on this run's device could not be filled, so no-space is not armed. Its free "
            + "space could not be read, a file named vpl-no-space.ballast was already in its root, or "
            + "another program kept changing the free space while this tool was taking it.",
        [AdapterMessageKeys.DiskStayedAfterTheDeviceWent] =
            "The device was pulled out, but Windows went on showing its disk. That is not what happens to "
            + "a real device, so abrupt-disconnect was not complete and this run proves nothing about the "
            + "application, which may still have met read and write errors. Run the scenario again.",
        [AdapterMessageKeys.WriteBackCacheNotAllocatable] =
            "This machine could not give unflushed-write-cache a write cache the size of the device. Nothing was injected.",
        [AdapterMessageKeys.FlushFailed] =
            "The flush request sent to the device failed, so the second half of the proof was not taken.",

        [ActionBrowse] = "Browse...",
        [ScenarioFileFilter] = "Scenarios (*.yaml, *.yml)|*.yaml;*.yml|All files (*.*)|*.*",
        [ApplicationFileFilter] =
            "Programs and launch profiles (*.exe, *.yaml, *.yml)|*.exe;*.yaml;*.yml|All files (*.*)|*.*",

        [RunHeading] = "Run a scenario",
        [RunExplanation] =
            "Choose a scenario, point at the application you want to test, and run. You see what "
            + "the faults did, what the application did on the device, and a verdict where this "
            + "version can give one. Nothing on your own disks is touched: the faults go to a "
            + "virtual device this tool creates.",
        [RunScenarioSection] = "Scenario",
        [RunApplicationSection] = "Application to test",
        [ApplicationFileLabel] = "Program (.exe) or launch profile (.yaml)",
        [MountFolderLabel] = "Folder for the device (optional)",
        [MountFolderHint] =
            "Most programs save into their own folders, not onto a new drive. Choose an empty folder the "
            + "program writes to - where it saves, imports to or keeps its data - and the device appears "
            + "there too. A missing folder is created and removed afterwards. With a launch profile, the "
            + "profile names this folder itself (mountPath).",
        [FactMountFolder] = "Folder",
        [ApplicationHint] =
            "With an application, the run creates a virtual device, asks you before it starts "
            + "the program, injects the faults while the program works, and shows how it "
            + "coped. Leave this empty to only read the scenario: nothing is created then.",
        [ActionRun] = "Run",
        [ActionStop] = "Stop",
        [RunIdle] = "Nothing has run yet.",
        [RunResultSection] = "Result",
        [RunLogSection] = "Run log",
        [ApplicationOutputSection] = "Application output",
        [RunLogEmpty] = "What the run says appears here, line by line, as it happens.",
        [ApplicationOutputEmpty] = "What the application prints appears here.",
        [RunLogLinesDropped] = "Older lines not shown: {0}. The log keeps only the newest.",
        [ActionCopyLog] = "Copy",
        [ActionCopied] = "Copied",
        [ActionNotCopied] = "Not copied",
        [ActivityStarting] = "Starting",
        [ActivityWorking] = "Running",
        [ActivityStopping] = "Stopping",
        [ActivityFinishing] = "Finishing",
        [ActionSaveReport] = "Save report...",
        [RunVerdictsCaption] = "Verdict for each rule",

        [FactExitCode] = "Exit code",
        [FactFaults] = "Faults",
        [FactFaultsValue] = "{0} requested, {1} injected",
        [FactApplication] = "Application",
        [FactApplicationExited] = "ended with code {0}",
        [FactApplicationNotStarted] = "did not start",
        [FactApplicationNotRequested] = "none, the run only read the scenario",
        [FactDevice] = "Device",
        [FactDeviceValue] = "{0}, drive {1}",
        [FactDeviceNone] = "none was created",
        [FactFaultEffects] = "What each fault did",
        [FactFaultEffectLine] = "{0}. {1} - {2}",
        [FactFaultEffectNone] = "did not take effect, the log says why",
        [FactApplicationPeriod] = "While the application ran",
        [FactApplicationPeriodNothing] =
            "nothing reached the device - the application most likely saved somewhere else",
        [FactApplicationPeriodValue] =
            "operations served: {0}, refused: {1}, bytes accepted: {2} - Windows uses the device too, "
            + "so some of them may not be the application's",
        [FactMedium] = "After plugging in again",
        [FactMediumWhole] = "Every file is as the application left it",
        [FactMediumChanged] = "Files that are not as the application left them: {0}",
        [FactMediumPartly] = "Not every file could be checked ({0})",
        [FactMediumNoneMissing] = "None of the application's files is missing",
        [FactMediumContentNotCompared] = "What the files hold was not compared ({0})",
        [FactMediumNotChecked] = "The files were not checked ({0}), so some of them may be lost",
        [FactApplicationFiles] = "The application's own files",
        [FactApplicationFilesValue] =
            "bytes written: {0} (files: {1}), bytes read: {2}, failed operations: {3} - the application's "
            + "own processes only, without Windows",
        [FactApplicationFilesNothing] =
            "the application's own processes did not read or write anything on this device",
        [FactApplicationFilesIncomplete] = "{0} - at least this much, the monitor did not see everything ({1})",
        [FactApplicationFilesUnknown] =
            "unknown - the monitor did not see enough to say ({0}), the log says why",

        [RunReadOnlyHeadline] = "Read only - no application was run",
        [RunReadOnlyExplanation] =
            "The run read the scenario and judged what it could without a device. Point at an "
            + "application to create the device, inject the faults and get a verdict on it.",
        [RunOkHeadline] = "Passed - no assertion was broken",
        [RunOkExplanation] =
            "The run found nothing wrong: every fault the scenario asks for took effect, and no rule "
            + "it raised to an assertion was broken. The answer of every rule is on the list below.",
        [RunAssertionFailedHeadline] = "Failed - the application broke an assertion",
        [RunAssertionFailedExplanation] =
            "A rule the scenario raised to an assertion was broken while the faults were active. "
            + "The list below says which one and why. This is a finding about your application.",
        [RunNotEvaluableHeadline] = "Not judged - a rule had nothing to judge with",
        [RunNotEvaluableExplanation] =
            "The run finished, but at least one rule could not be judged. The list below names "
            + "what was missing. This says nothing about your application yet.",
        [RunRuleBrokenHeadline] = "Warning - the application broke a rule",
        [RunRuleBrokenExplanation] =
            "The rule at the top of the list below was broken while the faults were active. This "
            + "is a finding about your application. Other rules could not be judged, so the run "
            + "still ends with code 11. To have a broken rule fail the run, add it to "
            + "'assertions' in the scenario.",
        [RunFaultNotInjectedHeadline] = "Nothing proven - a fault did not take effect",
        [RunFaultNotInjectedExplanation] =
            "At least one step of the scenario did not reach the device when it was meant to, so "
            + "the run cannot say how the application handles it. The log says which step and why.",
        [RunInterruptedHeadline] = "Stopped by you",
        [RunInterruptedExplanation] =
            "The run did not finish, so it proves nothing about the application. The log says "
            + "where it stopped.",
        [RunTerminatedHeadline] = "Stopped by the system",
        [RunTerminatedExplanation] =
            "Windows ended the run before it finished, so it proves nothing about the application.",
        [RunRefusedHeadline] = "Refused for safety",
        [RunRefusedExplanation] =
            "The tool stopped before doing anything that could harm this machine. The log says "
            + "what it refused and why.",
        [RunDeclinedHeadline] = "Not started - the program was not agreed to",
        [RunDeclinedExplanation] =
            "The answer to starting the program was no, so nothing was created and nothing ran. "
            + "Press Run again to be asked again.",
        [RunScenarioWrongHeadline] = "The scenario file needs fixing",
        [RunScenarioWrongExplanation] =
            "The scenario could not be used as written. The log names the place in the file.",
        [RunNotPossibleHeadline] = "The scenario asks for something this machine cannot do",
        [RunNotPossibleExplanation] =
            "The file is correct, but what it asks for cannot be built here. The log says what.",
        [RunToolFailedHeadline] = "The tool failed - this is not about your application",
        [RunToolFailedExplanation] =
            "Something went wrong in the tool itself. The log has the details. If it happens "
            + "again, please report it.",

        [CaptionSection] = "Section: a heading and what belongs under it",
        [CaptionBadge] = "Virtual device badge",
        [CaptionResult] = "Run result: headline, facts and a verdict for each rule",
        [CaptionLog] = "Log: empty, then with lines",
        [CaptionCopyButton] = "Copy button: ready, disabled, after a copy, after the clipboard refused",
        [CaptionElevationOffer] =
            "Restart as administrator: offered, during a run, after a declined prompt, after a failure with the longest text",
        [CaptionActivityBadge] = "Run activity: starting, running, stopping, finishing",
        [CaptionScenarioSummary] =
            "Scenario summary: name and description, then a device no program saving files finds, then one "
            + "with a description too long to show whole",
        [SampleScenarioDescription] =
            "A pendrive wearing out while the application writes to it. After the first megabyte it slows "
            + "down, after four it refuses one write in five, and after eight it turns read only.",
        [SampleSectionHeading] = "Scenario",
        [SampleApplicationPath] = "C:\\Program Files\\Example\\example-app.exe",
        [SampleMountFolderPath] = "C:\\Tests\\example-app\\Data",
        [SampleVerdictReason] =
            "The files on the device were not checked after the application ended, so nothing says "
            + "whether they are still there.",
        [SampleReportPath] = "C:\\Users\\Example\\Documents\\run-report.json",

        [ScenarioSchemaRefused] =
            "The scenario does not say which version of the scenario format it is written in, or "
            + "says it in a form this tool cannot read. Its first line should be 'scenarioSchema: 1'.",
        [ScenarioSchemaTooNew] =
            "The scenario is written in a newer version of the format than this tool understands. "
            + "The file is probably fine - this tool is older than it.",
        [ScenarioMetaRefused] =
            "The scenario's 'meta' section is missing, lacks a name, a description or a seed, or "
            + "writes one of them in a form this tool cannot read.",

        [ScenarioNameField] = "Scenario",
        [ScenarioDescriptionField] = "Description",
        [ScenarioDescriptionShortened] = "{0}... (shortened here, the scenario file has the rest)",

        [RunScenarioReady] = "Scenario loaded. Press Run to see what it proves.",
        [RunScenarioPathChanged] =
            "The path now names another file. It is read as soon as you stop typing or press Enter.",
        [RunWorkingReadOnly] = "Reading the scenario and working out what it can prove. Nothing is created.",
        [RunPhaseBeforeDevice] = "Preparing the run. Nothing has been created yet.",
        [RunPhaseCreatingDevice] =
            "Creating the virtual device. This reaches the storage layer and can take up to a minute.",
        [RunPhaseHoldingDevice] =
            "The virtual device is attached and the application under test works on it. Stop ends "
            + "the application and releases the device.",
        [RunPhaseReleasingDevice] = "Releasing the virtual device.",
        [RunStopping] = "Stopping. The application is being ended and the device released.",
        [RunWillClose] = "The window closes once the run has stopped and the device is released.",
        [RunFinished] = "The run has finished. Its result is below.",
        [RunStayedOpen] =
            "The window stayed open because the run left something to read below. Close it again "
            + "to leave.",
        [RunThrew] =
            "The run stopped on an error it could not handle. If it held a device, it released it "
            + "on the way out, and the lines above say how that went. The error follows.",
        [StopQuestion] =
            "Stopping ends the application under test and every program it started, then releases "
            + "the virtual device. The run will not finish, so it will prove nothing about the "
            + "application. Stop the run?",
        [StopQuestionClosing] =
            "A run is going. Closing this window stops it first: the application under test and "
            + "every program it started are ended, and the virtual device is released. Then the "
            + "window closes. Stop the run and close?",
        [ActionConfirmStop] = "Stop the run",
        [ActionKeepRunning] = "Keep running",
        [ElevationOffer] =
            "A run with an application creates a virtual device, which needs administrator rights this "
            + "window does not have. Restart the window as administrator - Windows asks for permission, and "
            + "the scenario, application and folder chosen here move to the new window, where the Run button "
            + "is available. Without an application these rights are not needed.",
        [ActionRestartAsAdministrator] = "Restart as administrator",
        [ElevationDeclined] =
            "The window was not restarted, because the request for administrator rights was declined. "
            + "This window stays as it was.",
        [ElevationNotStarted] = "Windows could not restart the window as administrator. {0}",
        [HandoverRefused] =
            "This window was started with the form of another window, but that form could not be read, "
            + "so the fields start empty.",
        [HandoverLeftBehind] =
            "These fields were too long to carry over from the previous window and start empty: {0}.",
        [FactApplicationStopped] = "ended when the run was stopped",
        [FactDeviceNotReleased] = "{0}, not fully released - it may still be attached, see the run log",
        [FactDeviceNoLetter] = "{0}, no drive letter",

        [ReportFileFilter] = "Run reports (*.json)|*.json|JUnit XML test reports for CI (*.xml)|*.xml|All files (*.*)|*.*",
        [ReportFileName] = "run-report",
        [ReportSaved] = "Report saved to {0}.",
        [ReportNotSaved] =
            "The report was not saved to {0}. Whatever was at that path before is unchanged. The "
            + "system said: {1}",

        [ConsentHeading] = "Start this program?",
        [ConsentExplanation] =
            "Nothing has been created yet. If you agree, the run creates the virtual device, starts "
            + "the program below and injects the faults while it works. Every part of the command "
            + "is shown on its own and in three forms, so that what you see is exactly what runs.",
        [ConsentLooksHostile] =
            "This command carries characters that can change what a screen shows without changing "
            + "what runs. Compare the three forms of every part before trusting any of them. The "
            + "byte form is the one that settles it.",
        [ConsentProgram] = "Program",
        [ConsentArgument] = "Argument {0} of {1}",
        [ConsentArgumentEmpty] = "Argument {0} of {1}, empty - the program receives it as an empty value",
        [ConsentWorkingDirectory] = "Working directory",
        [ConsentMountPath] = "Folder the device will also appear in (created if missing, removed afterwards if this run created it)",
        [ConsentNoArguments] = "The program gets no arguments.",
        [ConsentNoWorkingDirectory] =
            "No working directory is named, so the program starts in the folder this tool was "
            + "started from.",
        [ConsentFormAsWritten] = "As written",
        [ConsentFormRevealed] = "Hidden characters shown",
        [ConsentFormBytes] = "Bytes (UTF-8, hex)",
        [ActionStartProgram] = "Start the program",
        [ActionDoNotStart] = "Do not start",

        // ----- what a run says, in the log --------------------------------------
        //
        // The use case emits keys and never sentences, so this screen says them in its own
        // words - the command line in English by rule, this one in whichever language is on.
        // The words follow the command line's where nothing about a terminal is in them, so a
        // person who knows one surface recognises the other.
        [ApplicationMessageKeys.ScenarioAccepted] = "Scenario accepted.",
        [ApplicationMessageKeys.ScenarioProvedNothing] =
            "This run proved nothing. No fault reached the device, so no rule had anything to judge. "
            + "Every rule's verdict is in the result.",
        [ApplicationMessageKeys.ScenarioAsksForNoFault] =
            "This scenario asks for no fault, so none was injected. Every rule's verdict is in the result.",
        [ApplicationMessageKeys.SoftRuleRaisedToAssertion] =
            "Rule '{0}' is a soft rule and this scenario raised it to a hard assertion. Soft rules "
            + "describe behaviour that is sometimes correct, so expect it to fail on applications "
            + "that are doing nothing wrong.",
        [ApplicationMessageKeys.UnknownRule] =
            "There is no verdict rule called '{0}', and no name in the catalogue is close enough to "
            + "suggest one.",
        [ApplicationMessageKeys.UnknownRuleWithSuggestion] =
            "There is no verdict rule called '{0}'. The nearest one is '{1}'.",
        [ApplicationMessageKeys.AssertionEntryIsNotARuleName] =
            "Entry {0} under 'assertions' is not a rule name. Write each rule as one name after a "
            + "dash, one per line.",
        [ApplicationMessageKeys.RuleCouldNotBeJudged] = "Rule '{0}' could not be judged: {1}",
        [ApplicationMessageKeys.RuleBroken] = "Rule '{0}' was broken: {1}",
        [ApplicationMessageKeys.RuleKept] = "Rule '{0}' was kept: {1}",
        [ApplicationMessageKeys.RuleHadNothingToJudge] = "Rule '{0}' had nothing to judge: {1}",
        [ApplicationMessageKeys.TimelineStepsRefused] =
            "{0} of {1} timeline steps cannot run as written, each for a named reason:",
        [ApplicationMessageKeys.LaunchProfileNotUsable] =
            "The launch profile at {0} could not be read, so nothing about starting an application "
            + "is known. A profile is a local file that belongs to you - it never arrives inside a "
            + "scenario, and this tool never looks for one on its own.",
        [ApplicationMessageKeys.LaunchProfileIncomplete] =
            "The launch profile at {0} names no executable, so it could not start anything. "
            + "Arguments and a working directory are optional. The program is not.",
        [ApplicationMessageKeys.LaunchProfileFieldOfTheWrongNodeKind] =
            "The launch profile at {0} writes '{1}' in a form this version does not read, so "
            + "nothing was started. executable and workingDirectory are one value each, and "
            + "arguments is one value or a list of single values.",
        [ApplicationMessageKeys.LaunchProfileProgramNotInFull] =
            "The program '{1}' (from {0}) is not named by its full path, so nothing was started. "
            + "Name the full path to a .exe file, for example C:\\Program Files\\App\\app.exe. "
            + "Anything shorter is looked up by Windows in places of its own choosing, never in the "
            + "working directory, and a batch file is read again by cmd.exe, which splits the "
            + "arguments by rules of its own. To run a batch file, write a launch profile that names "
            + "cmd.exe as the program and passes /c and the file as arguments, so the consent window "
            + "shows who reads them.",
        [ApplicationMessageKeys.LaunchProfileMountPathNotAFolder] = 
            "The folder for the device '{1}' (from {0}) is not a full path to a folder on a lettered drive, so "
            + "nothing was created or started. Choose a folder like C:\\Tests\\AppData - not a network share, not "
            + "a drive root.",
        [ApplicationMessageKeys.LaunchProfileWorkingDirectoryNotInFull] =
            "The working directory '{1}' (from {0}) is not a full path, so nothing was started. "
            + "Windows would take it from the folder this tool was started from, which changes with "
            + "every place it is run. Write the full path, or leave the field out.",
        [ApplicationMessageKeys.ScenarioValueLooksHostile] =
            "That field or value carries characters that can change what a screen shows without "
            + "changing what the file says. Spelled out, they read: {0} and {1}. The refusal above "
            + "is the truth about the file - what it looked like may not have been.",
        [ApplicationMessageKeys.LaunchRefusedNobodyToAsk] =
            "Nothing was started. Starting a program needs a person to agree to it, and there was "
            + "nobody to ask.",
        [ApplicationMessageKeys.LaunchDeclined] =
            "Nothing was started. The program was not agreed to, and anything other than a yes is a no.",
        [ApplicationMessageKeys.DeviceHeldForApplication] =
            "The virtual device {0} exists and stays for exactly as long as the application does. "
            + "It is released when the application ends, however it ends.",
        [ApplicationMessageKeys.DeviceHeldUntilPulledOut] =
            "The virtual device {0} exists. The scenario pulls it out while the application runs, the "
            + "way somebody pulls out a USB stick without ejecting it, so errors after that moment are "
            + "what this run is about.",
        [ApplicationMessageKeys.DeviceGoneBeforeApplication] =
            "The virtual device {0} was created and then pulled out, as the scenario asks from the "
            + "start. The application starts without it.",

        // Also under the scenario row, before anything runs (ScenarioSummary) - one sentence for
        // both places, so the warning cannot say one thing there and another in the log.
        [ApplicationMessageKeys.DeviceWithoutVolume] =
            "The device gets no file system, so it has no drive letter and no folder. A program that "
            + "saves files cannot find it and keeps saving somewhere else, so the run says nothing about "
            + "how it copes with the faults. Such a device suits only a program that writes to the disk "
            + "directly. For one that saves files, add 'fileSystem: exFAT' and 'driveLetter: auto' to the "
            + "scenario's device section.",
        [ApplicationMessageKeys.DeviceWithoutPath] =
            "The device gets a file system but no drive letter and no folder, so a program that saves "
            + "files cannot find it. Add 'driveLetter: auto' to the scenario's device section, choose a "
            + "folder for the device in the Application to test section, or name one with 'mountPath' in a "
            + "launch profile.",
        // Said for every scenario, the ones that ask for no fault included, so they speak of what
        // reaches the device rather than of faults reaching it.
        [ApplicationMessageKeys.DeviceFoundAtLetter] =
            "The device is drive {0}:. Only what the application saves there reaches the device.",
        [ApplicationMessageKeys.DeviceFoundInFolder] =
            "The device is mounted in the folder {0}. Only what the application saves there reaches "
            + "the device.",
        [ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder] =
            "The device is drive {0}: and is also mounted in the folder {1}. Only what the application "
            + "saves in one of them reaches the device.",
        [ApplicationMessageKeys.DeviceFoundNowhere] =
            "A drive letter or a folder was asked for, and the device carries neither, so a program that "
            + "saves files cannot find it. The run goes on.",
        [ApplicationMessageKeys.DeviceNeverUsedByApplication] =
            "While the application ran, nothing reached this device - not a single read or write. "
            + "That is not a sign that the device or the scenario failed: the application most likely "
            + "saved its files somewhere else. Check which drive or folder it was pointed at.",
        [ApplicationMessageKeys.DeviceUsedWhileApplicationRan] =
            "While the application ran, the device served {0} operations, refused {1} and its medium "
            + "accepted {2} bytes. Windows also reads and writes on the device by itself, so these "
            + "numbers alone do not show that the application used it.",
        [ApplicationMessageKeys.FaultTookEffectOnTheDevice] =
            "A fault took effect on the device: it refused, delayed, altered or withheld operations "
            + "it served, reported the medium read only, or was gone, as a step asked. Those operations come "
            + "from every program that used the device: the application under test, the file "
            + "system and Windows itself.",
        [ApplicationMessageKeys.LaunchStarting] =
            "Starting the application now. Everything it prints appears under Application output.",
        [ApplicationMessageKeys.LaunchApplicationEnded] =
            "The application ended with code {0}. That is the application's own code, not this "
            + "tool's - it is evidence about the program under test, and what this run proved is "
            + "reported separately.",
        [ApplicationMessageKeys.DeviceSectionMissing] =
            "The scenario has no 'device' section, so there is no device to create.",
        [ApplicationMessageKeys.DeviceFieldNotUnderstood] =
            "Field 'device.{0}' is not understood: '{1}'. Correct the scenario.",
        [ApplicationMessageKeys.DriveLetterStatusWas] =
            "The storage layer answered status {0} when asked for the drive letter. That number is "
            + "from the AddAccessPath table and can be looked up: 5 means the request itself was "
            + "malformed, 42002 that the letter is taken, 42007 that it is not a letter, and 40001 "
            + "that this process may not assign one.",
        [ApplicationMessageKeys.DriveLetterRemovalStatusWas] =
            "The storage layer answered status {0} when asked to take the drive letter away. That "
            + "number is from the RemoveAccessPath table, or from the common return codes of the "
            + "storage API one page away, and can be looked up there.",

        [ApplicationMessageKeys.DeviceReleasedAfterApplication] =
            "The virtual device was released after the application ended.",
        [ApplicationMessageKeys.DeviceReleasedWithoutApplication] =
            "The virtual device was released. The application under test never ran on it.",
        [ApplicationMessageKeys.DeviceReleasedAfterFailure] = "The device was released before the run ended.",
        [ApplicationMessageKeys.MonitorApplicationOnDevice] =
            "What the application's own processes did on this device: bytes written {0} (files: {1}), "
            + "bytes read {2}, failed operations {3}. Unlike the device's numbers, these leave out "
            + "Windows and every other program.",
        [ApplicationMessageKeys.MonitorApplicationNothingOnDevice] =
            "The application's own processes did not read or write a single byte on this device, so "
            + "everything the device served came from Windows or other programs. If the application was "
            + "meant to save files here, check which drive or folder it was pointed at.",
        [ApplicationMessageKeys.MonitorIncomplete] =
            "The monitor that follows the application's own files did not see everything ({0}), so the "
            + "numbers about those files may fall short of what really happened.",
        [ApplicationMessageKeys.MediumFilesChanged] =
            "The device was then read again, the way you would find it after unplugging it and plugging "
            + "it in. Files that are not as they were when the application ended: {0}.",
        [ApplicationMessageKeys.MediumFileLine] = "{0}",
        [ApplicationMessageKeys.MediumFileMissing] = "{0} is not there any more.",
        [ApplicationMessageKeys.MediumFileOtherVersion] =
            "{0} is there in another version, usually the one from before it was saved.",
        [ApplicationMessageKeys.MediumFileDamaged] =
            "{0} is there, but part of its content is lost, starting at byte {1}.",
        [ApplicationMessageKeys.MediumFileCameBack] =
            "{0} is there again, although it had been deleted or renamed.",
        [ApplicationMessageKeys.MediumWhole] =
            "The device was then read again, the way you would find it after unplugging it and plugging "
            + "it in. Every file is as it was when the application ended.",
        [ApplicationMessageKeys.MediumPartlyChecked] =
            "Not every file on the device could be checked ({0}), so more of them may be lost.",
        [ApplicationMessageKeys.MediumNoneMissing] =
            "The scenario had pulled the device out, so it was plugged in again to look for the "
            + "application's files. None of them is missing.",
        [ApplicationMessageKeys.MediumContentNotCompared] =
            "What the files hold was not compared ({0}). A file that was being written when the "
            + "device went away can be shorter than it should be, or empty.",
        [ApplicationMessageKeys.MediumNotChecked] =
            "The files on the device were not checked after the application ended ({0}), so this run "
            + "cannot say whether any of them is lost.",
        [ApplicationMessageKeys.MonitorNotStarted] =
            "The monitor that follows the application's own files did not start ({0}), so this run "
            + "cannot say which files on the device the application read or wrote. The device's own "
            + "numbers are unaffected.",

        [RunMessageKeys.ProgramsLeftRunning] =
            "Programs the application started are still running: {0}. The run ends with the application "
            + "and does not wait for them, so the device is released under them now, and what they print "
            + "from here on is not shown. If one of them is the program you meant to test, choose that "
            + "program in this window instead.",
        [RunMessageKeys.OutputStillHeld] =
            "The application ended, but something it started is still running and holds its output. "
            + "Windows did not say which program it is, so look for it in Task Manager. The run ends "
            + "with the application and does not wait for it, so the device is released under it now, "
            + "and what it prints from here on is not shown.",
        [RunMessageKeys.OutputNotRelayed] =
            "Some of the application's output could not be passed on, because writing it failed: {0}",
        [RunMessageKeys.InterruptedBeforeDevice] =
            "Stopped. Nothing had been created, so there is nothing to release.",
        [RunMessageKeys.InterruptedWhileCreating] =
            "Stopping while the device is being created. Creation is finished first and the device "
            + "is then released, because stopping halfway would leave it attached.",
        [RunMessageKeys.InterruptedWhileHolding] =
            "Stopping. Ending the application under test, if one is running, and releasing the device.",
        [RunMessageKeys.InterruptedWhileReleasing] =
            "The device is being released and the release goes on. Ending this process now would "
            + "leave the device attached.",
        [RunMessageKeys.InterruptedAgain] = "Already stopping. The device is released before this run ends.",
        [RunMessageKeys.ApplicationEndedByInterruption] =
            "The application under test was ended because the run was stopped. It ended with code "
            + "{0}. Stopping reached it first, so that code says nothing about how it would have "
            + "finished on its own.",
        [RunMessageKeys.ApplicationNotStartedByInterruption] =
            "The application under test was not started, because the run was stopped just before it.",
        [RunMessageKeys.ApplicationTreeNotEnded] =
            "Stopping may not have reached every program the application under test started, so some "
            + "of them may still be running. Check Task Manager and end any that are left. Windows said: {0}",
        [RunMessageKeys.ApplicationEndedAroundInterruption] =
            "The run was stopped while the application under test was running, and the application "
            + "ended before this tool could end it. The code it ended with may have come from the "
            + "stop rather than from its own work.",
        [RunMessageKeys.ApplyOutsideTimeline] =
            "The scenario uses 'apply' outside the timeline ({0} in all). This version reads faults "
            + "only from timeline steps, so those were ignored, and they count as asked for and not "
            + "injected.",
        [RunMessageKeys.ApplicationNotStartedArmingFailed] =
            "The application was not started: the faults this scenario asks for could not be armed, "
            + "so running it would prove nothing about the application. The device is released.",
        [RunMessageKeys.StepsTookEffect] =
            "{0} of the {1} faults this scenario asks for took effect on the device.",
        [RunMessageKeys.StepThresholdNotReached] =
            "Step {0} ('{1}'): never switched on. It waited for {2} bytes and the medium accepted {3} in all.",
        [RunMessageKeys.StepSwitchNotCompleted] =
            "Step {0} ('{1}'): its threshold of {2} bytes was reached, but the switch did not "
            + "complete before the application ended.",
        [RunMessageKeys.StepReplacedBeforeAnyOperation] =
            "Step {0} ('{1}'): switched on at {2} bytes and was replaced by the next step before the "
            + "device served a single operation, so nothing met it.",
        [RunMessageKeys.StepNoEffect] =
            "Step {0} ('{1}'): switched on at {2} bytes, but nothing it could refuse, delay, alter or "
            + "withhold showed on the device while it held.",
        [RunMessageKeys.StepNotArmed] =
            "Step {0} ('{1}'): the device never received it, for the reason given above.",
        [RunMessageKeys.StepTookEffect] = "Step {0} ('{1}'): took effect - {2}.",
        [RunMessageKeys.StepEffectRefused] = "refused operations: {0}",
        [RunMessageKeys.StepEffectReadOnly] = "the system holds the medium read only",
        [RunMessageKeys.StepEffectAltered] = "altered bytes: {0}",
        [RunMessageKeys.StepEffectDelayed] = "delayed operations: {0}",
        [RunMessageKeys.StepEffectWithheld] = "bytes not kept: {0}, kept on request: {1}, flush requests: {2}",
        [RunMessageKeys.StepEffectFreeSpace] = "free bytes left: {0}",
        [RunMessageKeys.StepEffectGone] = "Windows no longer shows the device's disk",
        [RunMessageKeys.StepEffectUnnamed] = "no counter names what it did",
        [RunMessageKeys.StepEffectWithStrikes] = "{0}, strikes: {1} of {2} judged operations",
        [RunMessageKeys.VolumeWasAlreadyFuller] =
            "The device's volume had only {0} bytes free when 'no-space' was armed, fewer than the "
            + "{1} the scenario asked to leave. Nothing was filled, because the volume was already as "
            + "full as the scenario asked.",

        [DeviceRefusalKeys.SizeBeyondWhatCanBeBacked] =
            "The value {1} given for '{0}' is larger than any device this tool can put behind a "
            + "scenario. A device is held in memory as one block, so the ceiling is the largest "
            + "block the runtime allows, which is 2147483591 bytes. Nothing was created.",
        [DeviceRefusalKeys.SizeIsNotWholeSectors] =
            "The value {1} given for '{0}' is not a whole number of sectors for the sector size this "
            + "scenario asks for. A device is addressed in sectors, so the remainder would simply not "
            + "exist, and the device would be smaller than the file says. Nothing was rounded and "
            + "nothing was created.",
        [DeviceRefusalKeys.MountPathNotDelivered] =
            "The scenario names a folder to mount the device in, and a scenario cannot carry one: the "
            + "folder is a place on your machine, chosen for your application. Nothing was created. "
            + "Remove the field from the scenario and choose the folder in the row under the application.",
        [DeviceRefusalKeys.FieldIsNotASingleValue] =
            "Field 'device.{0}' is written as a list or a block, and it holds one value. Correct the scenario.",

        [LaunchMessageKeys.CouldNotStart] =
            "The application could not be started, so this run has nothing to say about how it "
            + "behaves. The command itself was understood - what failed was carrying it out, so the "
            + "program is missing, unreachable, or not something this machine can run.",

        [TargetRefusalKeys.UnresolvedIdentity] =
            "The target could not be resolved, so it cannot be proven to belong to this run.",
        [TargetRefusalKeys.NotCreatedByThisRun] =
            "The target is not a virtual device created by this run. Nothing was done to it.",

        [TimelineRefusalKeys.FaultNotSupported] = "Step {0}: this version cannot inject '{1}' yet.",
        [TimelineRefusalKeys.TriggerNotSupported] =
            "Step {0}: only 'start: true' and 'bytesWritten: <number>' are understood so far, and "
            + "this step waits for something else.",
        [TimelineRefusalKeys.ThresholdIsNotAWholeNumber] =
            "Step {0}: 'bytesWritten' is not a whole number of bytes.",
        [TimelineRefusalKeys.ThresholdOutOfRange] =
            "Step {0}: 'bytesWritten' has to be greater than zero. A device that has accepted no "
            + "bytes has already reached zero, which is what 'start: true' says - and one meaning "
            + "needs one spelling.",
        [TimelineRefusalKeys.TriggerDoesNotAdvance] =
            "Step {0}: fires no later than a step written before it. 'bytesWritten' counts from the "
            + "beginning of the run, not from the previous step, so this one would already be due "
            + "when the earlier one arrives and would replace it before the earlier one was ever the "
            + "device's state.",
        [TimelineRefusalKeys.StepAfterScheduleEnd] =
            "Step {0}: comes after 'write-protect', 'no-space' or 'abrupt-disconnect', and nothing can "
            + "follow any of them in this version. Under 'write-protect' the medium accepts no bytes, "
            + "under 'no-space' only the file system's own, and after 'abrupt-disconnect' there is no "
            + "device, so the byte count this step waits for cannot be relied on. Put this step before "
            + "that fault or remove it.",
        [TimelineRefusalKeys.FaultNeedsAFileSystem] =
            "Step {0}: '{1}' fills the device's volume, and this device will have none. Set "
            + "'device.fileSystem' to a file system other than RAW, for example exFAT.",
        [TimelineRefusalKeys.FreeBytesIsNotAWholeNumber] =
            "Step {0}: 'freeBytes' is not a whole number of bytes.",
        [TimelineRefusalKeys.FreeBytesOutOfRange] =
            "Step {0}: 'freeBytes' must be from 0 up to the device's 'sizeBytes'. A volume cannot "
            + "have more free space than the device behind it.",
        [TimelineRefusalKeys.ModifierNotSupported] =
            "Step {0}: this version applies one modifier, 'frequency'. The others change which "
            + "operations a fault touches, so running the step without them would be a different "
            + "experiment under the name in the file.",
        [TimelineRefusalKeys.ModifiersAreNotAMapping] =
            "Step {0}: 'modifiers' has to be a block of named modifiers.",
        [TimelineRefusalKeys.FrequencyNotApplicable] =
            "Step {0}: a frequency cannot be applied to '{1}'. This version thins out the faults it "
            + "decides per operation, and that one is either a state the medium is in or an effect "
            + "on a whole range - neither has operations to count.",
        [TimelineRefusalKeys.FrequencyIsNotAMapping] =
            "Step {0}: 'frequency' has to be a block, as in 'frequency: {{ oneIn: 5 }}'.",
        [TimelineRefusalKeys.FrequencyNotSupported] =
            "Step {0}: this version reads one shape of frequency, 'oneIn'.",
        [TimelineRefusalKeys.OneInIsNotAWholeNumber] =
            "Step {0}: 'oneIn' has to be a whole number of operations.",
        [TimelineRefusalKeys.OneInOutOfRange] =
            "Step {0}: 'oneIn' has to be at least 2. One in one is what a step without the modifier "
            + "already means.",
        [TimelineRefusalKeys.ParametersNotSupported] =
            "Step {0}: '{1}' takes no parameters, so a 'with' block here would be silently dropped.",
        [TimelineRefusalKeys.ParametersAreNotAMapping] =
            "Step {0}: 'with' is not a mapping of parameter names to values.",
        [TimelineRefusalKeys.ParameterNotSupported] =
            "Step {0}: 'with' carries a parameter '{1}' does not take here. Honouring the ones "
            + "understood and dropping the rest would run a different experiment under the same name.",
        [TimelineRefusalKeys.LatencyNeedsDelay] =
            "Step {0}: '{1}' needs 'with: {{ delayMs: <number> }}'. There is no default, because any "
            + "delay chosen here would be this tool deciding how large your experiment is.",
        [TimelineRefusalKeys.DelayIsNotAWholeNumber] =
            "Step {0}: 'delayMs' is not a whole number of milliseconds.",
        [TimelineRefusalKeys.DelayOutOfRange] =
            "Step {0}: 'delayMs' is outside the range this tool has measured, which is {2} to {3}. "
            + "The ceiling is the largest delay proven to keep the device alive, not the largest the "
            + "mechanism can take.",
        [TimelineRefusalKeys.ClearNotSupported] =
            "Step {0}: lifting a fault is not implemented, so a cleared fault would stay on.",
        [TimelineRefusalKeys.StepAppliesNothing] = "Step {0}: names no fault to apply.",
        [TimelineRefusalKeys.ApplyIsNotASingleValue] =
            "Step {0}: 'apply' is written as a list or a block. A step applies one fault, named on "
            + "the same line.",
        [TimelineRefusalKeys.StepIsNotAMapping] =
            "Step {0}: is not a mapping, so it carries neither a trigger nor an action.",

        // Reasons are written to follow "could not be judged:" or "was broken:" in the log, so they start in
        // lower case. The result card shows them on their own and raises the first letter there.
        [VerdictReasons.NoFeedingFault] = "no fault feeding this rule was injected.",
        [VerdictReasons.ThresholdNotMeasured] =
            "the threshold it needs has not been measured yet, so judging it would mean picking a "
            + "number out of the air. A threshold set too low produces false alarms, and false "
            + "alarms teach people to ignore true ones.",
        [VerdictReasons.NoInterfaceObservation] =
            "this version cannot watch the windows of the application under test, so it cannot "
            + "tell whether anything was shown to a person.",
        [VerdictReasons.ApplicationDidNotFinish] =
            "the application was stopped or ended with an error code, so it did not say its work was "
            + "saved.",
        [VerdictReasons.ApplicationWroteNothing] =
            "the application left no file on the device for this rule to look at. A rule about a "
            + "fault looks only at files written while that fault was on.",
        [VerdictReasons.MonitorMissedEvents] =
            "the monitor did not see everything the application did, so judging this rule would rest "
            + "on an incomplete record. The report says why, under 'monitor'.",
        [VerdictReasons.CompletedWithoutFlush] =
            "the application ended normally without asking for everything it wrote to be flushed to "
            + "the device. A device pulled out right after such a save can lose that data. Not "
            + "flushed - files: {0}, bytes: {1}, largest first: {2}.",
        [VerdictReasons.EverythingFlushed] =
            "the application flushed everything it wrote to the device while the fault was on.",
        [VerdictReasons.FlushedWithoutBeingAsked] =
            "the application left data it had not flushed, but Windows flushed the device on its own, "
            + "so the data may be safe. Flushes the device received: {0}, asked for by the "
            + "application: {1}. This is usual with NTFS, and with a fixed device that Windows is "
            + "encrypting. To have this rule judged, use 'fileSystem: exFAT' or FAT32 and "
            + "'removable: true' in the scenario.",
        [VerdictReasons.ApplicationStillRunning] =
            "a program started by the application was still running when the run ended, and it could "
            + "still have gone on with its files.",
        [VerdictReasons.WriterUnknown] =
            "it is not known which program wrote the data. Windows does not say it for a file mapped "
            + "into memory or opened under a second name.",
        [VerdictReasons.MediumNotChecked] =
            "the files on the device were not checked after the run, or not in full. If the "
            + "application ran on a device, the report says why, under 'medium'.",
        [VerdictReasons.MediumMatchesWhatWasWritten] =
            "every file the application left on the device is still there, whole, after the device is "
            + "unplugged and plugged in again.",
        [VerdictReasons.MediumDiffersFromWhatWasWritten] =
            "the application ended normally, but files it wrote did not survive unplugging the device "
            + "and plugging it in again, and nothing had told the application so. Files that are gone: "
            + "{0}, there in another version: {1}, damaged: {2}. Names: {3}.",
        [VerdictReasons.ApplicationWasTold] =
            "files the application wrote did not survive, but it got an error while working on each of "
            + "them, so it had a chance to react. Files: {0}. Names: {1}.",
    }));

    private static readonly Dictionary<string, string> Polish = SessionStrings.InPolish(ManualStrings.InPolish(new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
        [WindowTitleFormat] = "{0} - {1}",
        [GalleryHeading] = "Galeria kontrolek",
        [GalleryExplanation] =
            "Każda kontrolka w każdym stanie, na jednym ekranie. Rozjazd widać tutaj, "
            + "zamiast odkrywać go po pięciu ekranach.",
        [ActionPreview] = "Podejrzyj urządzenie",
        [ActionClose] = "Zamknij",
        [ActionOverlong] = "Podpis znacznie dłuższy, niż jakikolwiek przycisk powinien dostać",
        [CaptionButtons] = "Przyciski: zwykły, wyłączony, pusty, za długi, potem główny i zatrzymujący, każdy też wyłączony",
        [CaptionType] = "Typografia: każdy stopień zamkniętej skali",
        [CaptionVerdicts] = "Werdykty: kształt i etykieta, nigdy sam kolor",
        [CaptionLongest] = "Najdłuższe tłumaczenie, jakie ten projekt dopuszcza",
        [CaptionInputs] = "Pola tekstowe: zwykłe, wyłączone",
        [CaptionStates] = "Praca w toku, a potem dwa zakończenia, jakie przebieg może mieć",
        [CaptionResidue] = "Czego przebieg nie umiał posprzątać",
        [CaptionPathRow] = "Wiersz ścieżki pliku: zwykły, wyłączony, pusty, za długa ścieżka, potem wiersz aplikacji i wiersz folderu",
        // A path is not prose and is not translated, exactly as fault names and
        // scenario field names are not: it is a value a person types into a file.
        [SampleScenarioPath] = "scenarios/dying-pendrive.yaml",
        [SampleOverlongPath] =
            "scenarios/library/removable/a-scenario-name-far-longer-than-any-field-"
            + "can-show-at-once-so-the-row-has-to-give-way-without-pushing-the-button.yaml",
        [SampleDisplay] = "Nagłówek",
        [SampleTitle] = "Tytuł",
        [SampleBody] = "Tekst zwykły, stopień, względem którego mierzy się resztę.",
        [SampleCaption] = "Podpis, próg, poniżej którego nie istnieje żaden rozmiar pisma.",
        [SampleDisabled] = "Tekst wyłączony, przygaszony, ale nadal czytelny.",
        [SampleLongest] =
            "Urządzenie zgłosiło pojemność inną niż faktyczna, więc zapisy poza realnym "
            + "końcem zostały przyjęte i utracone, a przebieg nie mógł ocenić reguły, "
            + "która od nich zależy.",

        [ScenarioFileLabel] = "Plik scenariusza",
        [PlanHeading] = "Plan urządzenia",
        [Unspecified] = "Scenariusz nie mówi o:",
        [MissingForCreation] = "Utworzenie urządzenia wymaga podania:",
        [NothingLoadedYet] = "Nie ma jeszcze scenariusza. Wybierz plik przyciskiem Przeglądaj albo wpisz lub wklej jego ścieżkę.",
        [ReadingScenario] =
            "Wczytuję scenariusz. Plik na wolnym albo zdalnym dysku może czytać się dłużej, "
            + "a to okno pozostaje w tym czasie używalne.",

        [PreviewHeading] = "Podgląd urządzenia",
        [PreviewExplanation] =
            "Czyta scenariusz i pokazuje urządzenie, które on opisuje. Nic nie powstaje "
            + "i nic nie jest zapisywane.",

        [CreateHeading] = "Utwórz urządzenie",
        [CreateExplanation] =
            "Czyta scenariusz i buduje urządzenie, które on opisuje. To okno naprawdę "
            + "tworzy urządzenie, a zwalnia je przy zamknięciu.",
        [ActionCreate] = "Utwórz urządzenie",
        [VirtualDeviceBadge] = "URZĄDZENIE WIRTUALNE",
        [CreateReady] = "Gotowe do utworzenia. Nic jeszcze nie powstało.",
        [CreateBlocked] = "Nie można tworzyć, dopóki scenariusz nie poda każdej właściwości poniżej.",
        [CreateSucceeded] = "Urządzenie utworzone.",
        [CreateFailed] = "Urządzenie nie powstało.",
        [FileSystemNotCreated] =
            "Urządzenie powstało, a system plików nie, więc nie jest to urządzenie, które "
            + "opisuje scenariusz.",
        [FileSystemDiffers] =
            "Powstał inny system plików niż ten, który nazwał scenariusz. FAT12 i FAT16 dzielą "
            + "jedną nazwę w API formatowania, więc prośba o jeden może dać drugi.",
        [CreateWorking] =
            "Tworzę urządzenie. Ta ścieżka schodzi do warstwy magazynowej i może zająć "
            + "do minuty. To okno pozostaje w tym czasie używalne.",
        [CreateThrew] =
            "Warstwa magazynowa skończyła błędem, a nie odpowiedzią, więc to okno nie umie "
            + "powiedzieć, czy urządzenie istnieje. To, co wie, stoi niżej.",
        [ReleaseWorking] = "Zwalniam urządzenie, zanim to okno się zamknie.",
        [ReleaseSucceeded] = "Urządzenie zwolnione.",
        [ReleaseFailed] =
            "Urządzenie nie zostało zwolnione w całości. Może być nadal podpięte do tej maszyny.",
        [ReleaseHasSomethingToRead] =
            "To okno zostało otwarte, bo wyżej jest coś do przeczytania. Zamknij je ponownie, "
            + "żeby wyjść.",
        [CreateHolding] =
            "Urządzenie jest podpięte i zostaje podpięte, dopóki to okno jest otwarte. "
            + "Zamknięcie okna je zwalnia.",
        [CreateSpent] = "To okno zwolniło swoje urządzenie i nie tworzy drugiego.",
        [RunMessageKeys.ReleaseThrew] =
            "Zwalnianie zatrzymało się w połowie na błędzie, więc urządzenie może być nadal "
            + "podpięte. Treść błędu stoi niżej.",
        [RunMessageKeys.ConnectionRebuilt] =
            "W czasie działania urządzenia przyszedł komunikat, którego program nie umiał odczytać. "
            + "Zerwał więc połączenie między Windowsem a urządzeniem i Windows musiał połączyć się "
            + "ponownie. Aplikacja mogła wtedy czekać na urządzenie kilka sekund. To czekanie wzięło "
            + "się z tego programu, a nie ze scenariusza.",
        [RunMessageKeys.SurpriseRemoval] =
            "Windows nie chciał usunąć urządzenia, bo miał je jeszcze otwarte program {0}, więc "
            + "zostało wyciągnięte tak, jak wyciąga się kabel. Urządzenia już nie ma. Windows może "
            + "zapisać w dzienniku zdarzeń, że dysk usunięto niespodziewanie - to skutek tego "
            + "zwolnienia, a nie testowanej aplikacji.",
        [RunMessageKeys.SurpriseRemovalHolderUnknown] =
            "Windows nie chciał usunąć urządzenia, bo jakiś program miał je jeszcze otwarte, więc "
            + "zostało wyciągnięte tak, jak wyciąga się kabel. Urządzenia już nie ma. Windows może "
            + "zapisać w dzienniku zdarzeń, że dysk usunięto niespodziewanie - to skutek tego "
            + "zwolnienia, a nie testowanej aplikacji.",
        [UnhandledFailureTitle] = "Virtual Peripheral Lab zatrzymał się nieoczekiwanie",
        [UnhandledFailure] =
            "Interfejs zatrzymał się na błędzie, którego nie umiał obsłużyć. Ponieważ mogło "
            + "być podpięte urządzenie, przed tym komunikatem podjęto próbę jego zwolnienia. "
            + "To, co ta próba znalazła, stoi niżej.",

        [ScenarioNotFound] = "Pod tą ścieżką nie ma pliku.",
        [ScenarioUnreadable] = "Plik jest na miejscu i nie dało się go odczytać.",
        [ScenarioTooLarge] = "Większy, niż to narzędzie w ogóle czyta.",
        [ScenarioTooDeep] = "Zagnieżdżony głębiej, niż to narzędzie przechodzi.",
        [ScenarioUsesAnchor] = "Plik niesie kotwicę, której scenariusz mieć nie może.",
        [ScenarioUsesAlias] = "Plik niesie alias, którego scenariusz mieć nie może.",
        [ScenarioUsesTypeTag] = "Plik niesie jawny znacznik typu, którego scenariusz mieć nie może.",
        [ScenarioNotParseable] = "Nie dało się zamienić pliku na dokument.",
        [ScenarioForbiddenField] = "Scenariusz niesie pole, którego mieć nie może.",
        [ScenarioSectionWrongNodeKind] =
            "Sekcja scenariusza jest zapisana w postaci, której ta wersja nie czyta: "
            + "meta i device to bloki pól, timeline i assertions to listy.",
        [DeviceSectionMissing] = "Scenariusz nie ma sekcji urządzenia.",
        [DeviceFieldNotUnderstood] = "Pole urządzenia niesie wartość spoza swojego słownika.",

        [AdapterMessageKeys.AdministratorRequired] =
            "Utworzenie urządzenia wymaga praw administratora. Bez nich Windows zgłasza, "
            + "że usługa iSCSI nie istnieje, co nie jest prawdą.",
        [Vpl.Core.Scenarios.DeviceRefusalKeys.PropertiesMissingForCreation] =
            "Scenariusz przemilcza właściwości, bez których urządzenia zbudować się nie da.",
        [AdapterMessageKeys.InitiatorServiceUnavailable] =
            "Nie dało się uruchomić usługi inicjatora iSCSI, więc nic nie zostało podpięte.",
        [AdapterMessageKeys.PortUnavailable] =
            "Port 3260 na 127.0.0.1 jest już zajęty. Może go nadal trzymać przerwany przebieg.",
        [ApplicationMessageKeys.RunLockHeldByAnotherRun] =
            "Inny przebieg tego narzędzia trzyma urządzenie na tej maszynie, więc nic nie zostało "
            + "utworzone. Poczekaj, aż się skończy i zwolni swoje urządzenie, i spróbuj ponownie.",
        [ApplicationMessageKeys.RunLockUnavailable] =
            "Narzędzie nie mogło sprawdzić, czy inny przebieg trzyma urządzenie na tej maszynie, "
            + "więc nic nie zostało utworzone. Poniżej to, co odpowiedział system.",
        [AdapterMessageKeys.DeviceNeverAppeared] =
            "Nie pojawił się żaden dysk z numerem seryjnym tego przebiegu, więc urządzenia "
            + "nie da się rozpoznać i nic nie zostało na nim zapisane.",
        [AdapterMessageKeys.CreationThrew] =
            "Tworzenie urządzenia skończyło się błędem zamiast odpowiedzią, więc to, co zdążyło "
            + "powstać, zostało zdjęte. To, co zostało na tej maszynie, ma osobny komunikat.",
        [AdapterMessageKeys.CreationCleanupIncomplete] =
            "Zdejmowanie urządzenia po tym błędzie nie skończyło się, więc może ono nadal być "
            + "podpięte do tej maszyny.",
        [AdapterMessageKeys.DeviceNotHeld] = "To urządzenie nie należy do tego przebiegu.",
        [AdapterMessageKeys.DeviceStillAttached] =
            "Urządzenie dostało polecenie odejścia i nadal jest podpięte: Windows najpewniej odmówił "
            + "jego usunięcia, bo coś miało jeszcze otwarty jego wolumin. Jego sesja iSCSI zostaje na "
            + "tym komputerze, dopóki ktoś jej nie wyloguje - restart usługi iSCSI jej nie usuwa. "
            + "Następny przebieg wyloguje ją przed utworzeniem urządzenia. Aby zrobić to od razu, "
            + "uruchom jako administrator „iscsicli SessionList”, znajdź sesję, której nazwa celu "
            + "zaczyna się od iqn.2026-08.dev.vpl, i uruchom „iscsicli LogoutTarget” "
            + "z identyfikatorem tej sesji.",
        [AdapterMessageKeys.ReleaseNotConfirmed] =
            "Dysku już nie ma, ale Windows nie odpowiedział, czy zakończyła się też jego sesja iSCSI, "
            + "więc nie ma pewności, że urządzenie zostało zwolnione. Jeśli sesja została, następny "
            + "przebieg zakończy ją przed utworzeniem urządzenia.",
        [AdapterMessageKeys.WriteFailed] = "Zapis na urządzenie nie powiódł się.",
        [AdapterMessageKeys.FileSystemNotCreated] =
            "Nie udało się utworzyć systemu plików na nowym urządzeniu.",
        [AdapterMessageKeys.FileSystemDiffers] =
            "Powstał inny system plików niż ten, który nazwał scenariusz.",
        [AdapterMessageKeys.LayoutNotAdopted] =
            "System nie przyjął układu partycji zapisanego na tym urządzeniu.",
        [AdapterMessageKeys.DeviceTooLargeForThisMachine] =
            "Ta maszyna nie ma tyle wolnej pamięci, żeby zbudować urządzenie tej wielkości.",
        [AdapterMessageKeys.EarlierDeviceRemoved] =
            "Wcześniejszy przebieg został przerwany i zostawił na tym komputerze swoje urządzenie. "
            + "Zostało usunięte przed utworzeniem tego urządzenia.",
        [AdapterMessageKeys.LeftoverDeviceFound] =
            "Wcześniejszy przebieg został przerwany i zostawił na tym komputerze swoje urządzenie, "
            + "a nie udało się potwierdzić, że już go nie ma. Tamto urządzenie nie jest używane, "
            + "powstało nowe.",
        [AdapterMessageKeys.InitiatorServiceLeftRunning] =
            "Usługa inicjatora iSCSI została uruchomiona na potrzeby tego przebiegu i zostaje "
            + "uruchomiona. Zatrzymanie odcięłoby inny magazyn podpięty przez nią.",
        [AdapterMessageKeys.MediumLeftProtected] =
            "Nie udało się zdjąć atrybutu tylko do odczytu z dysku tego przebiegu. Windows "
            + "go pamięta, więc każde utworzone później urządzenie wstanie jako tylko do "
            + "odczytu, dopóki atrybut nie zostanie wyczyszczony.",
        [AdapterMessageKeys.TargetEntryRemains] =
            "Wpis celu zostaje na liście inicjatora, dopóki usługa iSCSI się nie zrestartuje. "
            + "To narzędzie nie restartuje usługi współdzielonej z innymi.",
        [AdapterMessageKeys.ExecutorAlreadyHolds] =
            "Ten przebieg trzyma już urządzenie. Zwolnij je, zanim poprosisz o kolejne.",
        [AdapterMessageKeys.ReadFailed] = "Odczyt z urządzenia nie powiódł się.",
        [AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive] =
            "Folder dla urządzenia nie leży na lokalnym, stałym dysku NTFS, a Windows montuje wolumen "
            + "tylko w folderze na takim dysku. Nic nie zostało utworzone. Wybierz folder na dysku "
            + "takim jak C:.",
        [AdapterMessageKeys.MountFolderNotEmpty] =
            "Folder dla urządzenia zawiera pliki, a zamontowanie tam urządzenia by je zakryło. Nic "
            + "nie zostało utworzone i niczego w folderze nie ruszono. Wybierz pusty folder albo nazwę, "
            + "której jeszcze nie ma.",
        [AdapterMessageKeys.MountFolderInUse] =
            "W folderze dla urządzenia jest teraz zamontowany inny wolumen i to nie to narzędzie ma "
            + "go zdejmować. Nic nie zostało utworzone. Wybierz inny folder.",
        [AdapterMessageKeys.MountFolderParentMissing] =
            "Nie ma ani folderu dla urządzenia, ani folderu nad nim. Tworzony jest tylko ostatni "
            + "folder, żeby literówka w ścieżce nie utworzyła całego drzewa. Nic nie zostało utworzone.",
        [AdapterMessageKeys.MountFolderNotAPlainFolder] =
            "Folder dla urządzenia jest dowiązaniem, złączem albo plikiem, a nie zwykłym folderem, a "
            + "to narzędzie niczego nie montuje za dowiązaniem. Nic nie zostało utworzone. Wybierz "
            + "zwykły folder.",
        [AdapterMessageKeys.MountFolderNotCreated] =
            "Folderu dla urządzenia nie było i nie udało się go utworzyć. Nic więcej nie zostało "
            + "utworzone. Sprawdź, czy możesz tam tworzyć foldery.",
        [AdapterMessageKeys.MountFolderLeftoverNotCleared] =
            "W folderze dla urządzenia został punkt montowania po wolumenie, którego już nie ma - "
            + "pozostałość po wcześniejszym przebiegu - i nie dało się go usunąć. Nic nie zostało "
            + "utworzone. Uruchom mountvol z tym folderem i /D, potem spróbuj ponownie.",
        [AdapterMessageKeys.MountFolderLeftoverCleared] =
            "W folderze dla urządzenia był punkt montowania po wolumenie, którego już nie ma - "
            + "pozostałość po wcześniejszym przebiegu, który nie zwolnił urządzenia. Został usunięty, "
            + "zanim ten przebieg zamontował tam swoje urządzenie - inaczej Windows zamontowałby tam "
            + "znowu stare.",
        [AdapterMessageKeys.MountPathNotAdded] =
            "Urządzenie powstało, ale Windows nie chciał go zamontować w folderze. Aplikacja "
            + "skierowana do tego folderu pisałaby do samego folderu, na Twoim dysku, więc przebieg "
            + "zatrzymał się tutaj, a urządzenie zostało zwolnione.",
        [AdapterMessageKeys.MountPointLeftInFolder] =
            "Po zwolnieniu w folderze dla urządzenia nadal jest punkt montowania. Uruchom mountvol z "
            + "tym folderem i /D, żeby go usunąć - inaczej Windows może sam zamontować tam późniejsze "
            + "urządzenie.",
        [AdapterMessageKeys.MountFolderNotRemoved] =
            "Ten przebieg utworzył folder dla urządzenia i go nie usunął, bo coś w nim teraz jest "
            + "albo nie dał się usunąć. Niczego z niego nie skasowano.",
        [AdapterMessageKeys.DriveLetterAlreadyInUse] =
            "Litera dysku, którą nazwał scenariusz, jest już zajęta. Nic nie powstało.",
        [AdapterMessageKeys.DriveLetterNotValid] =
            "Windows nie przyjmuje tego jako litery dysku.",
        [AdapterMessageKeys.DriveLetterAccessDenied] =
            "Ten przebieg nie może przypisywać liter dysku. Wymaga to praw administratora.",
        [AdapterMessageKeys.DriveLetterPartitionMissing] =
            "Nie ma partycji, do której dałoby się przypiąć literę dysku.",
        [AdapterMessageKeys.DriveLetterNotAssigned] =
            "Nie udało się przypisać litery dysku, a warstwa magazynu nie podała powodu.",
        [AdapterMessageKeys.DriveLetterNotRemoved] =
            "Windows nadał urządzeniu własną literę dysku i nie udało się jej zdjąć.",
        [AdapterMessageKeys.FaultNotSupported] =
            "Ta wersja nie umie wstrzyknąć awarii, o którą prosi scenariusz. Nic nie zostało wstrzyknięte.",
        [AdapterMessageKeys.NoDeviceToFault] =
            "Awaria została zamówiona, zanim powstało jakiekolwiek urządzenie, więc nie było na czym jej wykonać.",
        [AdapterMessageKeys.FaultHasNowhereToBite] =
            "To urządzenie jest za małe, żeby pomieścić zakres, którego dotknęłaby awaria.",
        [AdapterMessageKeys.MediumCouldNotBeProtected] =
            "Windows nie przyjął tego urządzenia jako tylko do odczytu, więc write-protect nie została uzbrojona.",
        [AdapterMessageKeys.VolumeToFillNotFound] =
            "Nie udało się znaleźć woluminu na urządzeniu tego przebiegu, więc no-space nie została uzbrojona.",
        [AdapterMessageKeys.VolumeCouldNotBeFilled] =
            "Nie udało się zapełnić woluminu na urządzeniu tego przebiegu, więc no-space nie została "
            + "uzbrojona. Nie dało się odczytać wolnego miejsca, w katalogu głównym był już plik "
            + "vpl-no-space.ballast albo inny program zmieniał wolne miejsce, gdy narzędzie je zajmowało.",
        [AdapterMessageKeys.DiskStayedAfterTheDeviceWent] =
            "Urządzenie zostało wyciągnięte, ale Windows dalej pokazywał jego dysk. Z prawdziwym "
            + "urządzeniem tak się nie dzieje, więc awaria abrupt-disconnect nie zadziałała do końca, a "
            + "ten przebieg niczego nie dowodzi o aplikacji, choć mogła ona trafić na błędy odczytu i "
            + "zapisu. Uruchom scenariusz jeszcze raz.",
        [AdapterMessageKeys.WriteBackCacheNotAllocatable] =
            "Ta maszyna nie dała awarii unflushed-write-cache bufora zapisu wielkości urządzenia. Nic nie zostało wstrzyknięte.",
        [AdapterMessageKeys.FlushFailed] =
            "Żądanie zrzutu wysłane do urządzenia nie powiodło się, więc druga połowa dowodu nie została wykonana.",

        [ActionBrowse] = "Przeglądaj...",
        [ScenarioFileFilter] = "Scenariusze (*.yaml, *.yml)|*.yaml;*.yml|Wszystkie pliki (*.*)|*.*",
        [ApplicationFileFilter] =
            "Programy i profile uruchomienia (*.exe, *.yaml, *.yml)|*.exe;*.yaml;*.yml|Wszystkie pliki (*.*)|*.*",

        [RunHeading] = "Uruchom scenariusz",
        [RunExplanation] =
            "Wybierz scenariusz, wskaż aplikację, którą chcesz przetestować, i uruchom. Zobaczysz, "
            + "co zrobiły awarie, co aplikacja zrobiła na urządzeniu, i werdykt tam, gdzie ta "
            + "wersja umie go wydać. Twoich dysków nic nie dotyka: awarie trafiają na urządzenie "
            + "wirtualne, które tworzy to narzędzie.",
        [RunScenarioSection] = "Scenariusz",
        [RunApplicationSection] = "Aplikacja do przetestowania",
        [ApplicationFileLabel] = "Program (.exe) albo profil uruchomienia (.yaml)",
        [MountFolderLabel] = "Folder dla urządzenia (opcjonalnie)",
        [MountFolderHint] =
            "Większość programów zapisuje do własnych folderów, a nie na nowy dysk. Wybierz pusty folder, do "
            + "którego program pisze - gdzie zapisuje, importuje albo trzyma dane - a urządzenie pojawi się "
            + "także tam. Brakujący folder zostanie utworzony i potem usunięty. Przy profilu uruchomienia "
            + "folder podaje sam profil (mountPath).",
        [FactMountFolder] = "Folder",
        [ApplicationHint] =
            "Z aplikacją przebieg utworzy urządzenie wirtualne, zapyta Cię, zanim uruchomi "
            + "program, wstrzyknie awarie w trakcie jego pracy i pokaże, jak sobie poradził. "
            + "Zostaw puste, żeby tylko odczytać scenariusz: wtedy nic nie powstaje.",
        [ActionRun] = "Uruchom",
        [ActionStop] = "Zatrzymaj",
        [RunIdle] = "Nic jeszcze nie zostało uruchomione.",
        [RunResultSection] = "Wynik",
        [RunLogSection] = "Dziennik przebiegu",
        [ApplicationOutputSection] = "Wyjście aplikacji",
        [RunLogEmpty] = "Tu pojawi się na bieżąco, linia po linii, wszystko, co mówi przebieg.",
        [ApplicationOutputEmpty] = "Tu pojawi się to, co wypisuje aplikacja.",
        [RunLogLinesDropped] = "Starszych linii nie pokazano: {0}. Dziennik trzyma tylko najnowsze.",
        [ActionCopyLog] = "Kopiuj",
        [ActionCopied] = "Skopiowano",
        [ActionNotCopied] = "Nie skopiowano",
        [ActivityStarting] = "Uruchamianie",
        [ActivityWorking] = "Działa",
        [ActivityStopping] = "Zatrzymywanie",
        [ActivityFinishing] = "Kończenie",
        [ActionSaveReport] = "Zapisz raport...",
        [RunVerdictsCaption] = "Werdykt dla każdej reguły",

        [FactExitCode] = "Kod wyjścia",
        [FactFaults] = "Awarie",
        [FactFaultsValue] = "zamówione: {0}, wstrzyknięte: {1}",
        [FactApplication] = "Aplikacja",
        [FactApplicationExited] = "zakończyła się kodem {0}",
        [FactApplicationNotStarted] = "nie wystartowała",
        [FactApplicationNotRequested] = "brak, przebieg tylko odczytał scenariusz",
        [FactDevice] = "Urządzenie",
        [FactDeviceValue] = "{0}, dysk {1}",
        [FactDeviceNone] = "nie powstało",
        [FactFaultEffects] = "Co zrobiła awaria",
        [FactFaultEffectLine] = "{0}. {1} - {2}",
        [FactFaultEffectNone] = "nie zadziałała, powód jest w dzienniku",
        [FactApplicationPeriod] = "W czasie pracy aplikacji",
        [FactApplicationPeriodNothing] =
            "do urządzenia nic nie dotarło - aplikacja najpewniej zapisywała gdzie indziej",
        [FactApplicationPeriodValue] =
            "obsłużone operacje: {0}, odmowy: {1}, przyjęte bajty: {2} - Windows też korzysta "
            + "z urządzenia, więc nie wszystkie muszą pochodzić od aplikacji",
        [FactMedium] = "Po ponownym włożeniu",
        [FactMediumWhole] = "Każdy plik jest taki, jak zostawiła go aplikacja",
        [FactMediumChanged] = "Pliki inne, niż zostawiła je aplikacja: {0}",
        [FactMediumPartly] = "Nie każdy plik dało się sprawdzić ({0})",
        [FactMediumNoneMissing] = "Nie brakuje żadnego pliku aplikacji",
        [FactMediumContentNotCompared] = "Zawartości plików nie porównano ({0})",
        [FactMediumNotChecked] = "Plików nie sprawdzono ({0}), więc któryś mógł przepaść",
        [FactApplicationFiles] = "Pliki samej aplikacji",
        [FactApplicationFilesValue] =
            "zapisane bajty: {0} (pliki: {1}), odczytane bajty: {2}, nieudane operacje: {3} - tylko "
            + "procesy samej aplikacji, bez Windows",
        [FactApplicationFilesNothing] =
            "procesy samej aplikacji niczego na tym urządzeniu nie odczytały ani nie zapisały",
        [FactApplicationFilesIncomplete] = "{0} - co najmniej tyle, monitor nie widział wszystkiego ({1})",
        [FactApplicationFilesUnknown] =
            "nie wiadomo - monitor nie widział dość, żeby to powiedzieć ({0}), powód jest w dzienniku",

        [RunReadOnlyHeadline] = "Tylko odczyt - żadna aplikacja nie została uruchomiona",
        [RunReadOnlyExplanation] =
            "Przebieg odczytał scenariusz i ocenił to, co dało się ocenić bez urządzenia. Wskaż "
            + "aplikację, żeby utworzyć urządzenie, wstrzyknąć awarie i dostać o niej werdykt.",
        [RunOkHeadline] = "Zaliczone - żadna asercja nie padła",
        [RunOkExplanation] =
            "Przebieg nie znalazł nic złego: każda awaria, o którą prosi scenariusz, zadziałała, "
            + "a żadna reguła podniesiona w nim do asercji nie została złamana. Odpowiedź każdej "
            + "reguły jest na liście poniżej.",
        [RunAssertionFailedHeadline] = "Niezaliczone - aplikacja złamała asercję",
        [RunAssertionFailedExplanation] =
            "Reguła, którą scenariusz podniósł do asercji, została złamana w trakcie działania "
            + "awarii. Lista poniżej mówi, która i dlaczego. To jest ustalenie o Twojej aplikacji.",
        [RunNotEvaluableHeadline] = "Bez oceny - reguła nie miała czym oceniać",
        [RunNotEvaluableExplanation] =
            "Przebieg się zakończył, ale co najmniej jednej reguły nie dało się ocenić. Lista "
            + "poniżej mówi, czego zabrakło. O Twojej aplikacji to jeszcze nic nie mówi.",
        [RunRuleBrokenHeadline] = "Ostrzeżenie - aplikacja złamała regułę",
        [RunRuleBrokenExplanation] =
            "Reguła na początku listy poniżej została złamana w trakcie działania awarii. To jest "
            + "ustalenie o Twojej aplikacji. Innych reguł nie dało się ocenić, więc przebieg i tak "
            + "kończy się kodem 11. Żeby złamana reguła oznaczała niezaliczony przebieg, dopisz ją "
            + "do 'assertions' w scenariuszu.",
        [RunFaultNotInjectedHeadline] = "Nic nie dowiedzione - awaria nie zadziałała",
        [RunFaultNotInjectedExplanation] =
            "Co najmniej jeden krok scenariusza nie dotarł do urządzenia wtedy, kiedy miał, więc "
            + "przebieg nie może powiedzieć, jak aplikacja sobie z nim radzi. Dziennik mówi, który krok i dlaczego.",
        [RunInterruptedHeadline] = "Zatrzymane przez Ciebie",
        [RunInterruptedExplanation] =
            "Przebieg się nie skończył, więc nie dowodzi niczego o aplikacji. Dziennik mówi, "
            + "w którym miejscu stanął.",
        [RunTerminatedHeadline] = "Zatrzymane przez system",
        [RunTerminatedExplanation] =
            "Windows zakończył przebieg, zanim on się skończył, więc nie dowodzi on niczego o aplikacji.",
        [RunRefusedHeadline] = "Odmowa ze względów bezpieczeństwa",
        [RunRefusedExplanation] =
            "Narzędzie zatrzymało się, zanim zrobiło cokolwiek, co mogłoby zaszkodzić tej maszynie. "
            + "Dziennik mówi, czego odmówiło i dlaczego.",
        [RunDeclinedHeadline] = "Nie uruchomiono - program nie dostał zgody",
        [RunDeclinedExplanation] =
            "Na pytanie o uruchomienie programu padła odpowiedź nie, więc nic nie powstało i nic "
            + "nie zostało uruchomione. Naciśnij Uruchom ponownie, żeby odpowiedzieć jeszcze raz.",
        [RunScenarioWrongHeadline] = "Plik scenariusza wymaga poprawki",
        [RunScenarioWrongExplanation] =
            "Scenariusza nie dało się użyć w obecnym kształcie. Dziennik wskazuje miejsce w pliku.",
        [RunNotPossibleHeadline] = "Scenariusz żąda czegoś, czego ta maszyna nie zrobi",
        [RunNotPossibleExplanation] =
            "Plik jest poprawny, ale tego, czego żąda, nie da się tu zbudować. Dziennik mówi czego.",
        [RunToolFailedHeadline] = "Narzędzie zawiodło - to nie dotyczy Twojej aplikacji",
        [RunToolFailedExplanation] =
            "Coś poszło nie tak w samym narzędziu. Szczegóły są w dzienniku. Jeśli się powtórzy, "
            + "zgłoś to proszę.",

        [CaptionSection] = "Sekcja: nagłówek i to, co pod nim należy",
        [CaptionBadge] = "Plakietka urządzenia wirtualnego",
        [CaptionResult] = "Wynik przebiegu: nagłówek, fakty i werdykt dla każdej reguły",
        [CaptionLog] = "Dziennik: pusty, potem z liniami",
        [CaptionCopyButton] = "Przycisk kopiowania: gotowy, wyłączony, po skopiowaniu, po odmowie schowka",
        [CaptionElevationOffer] =
            "Ponowne uruchomienie jako administrator: oferta, w trakcie przebiegu, po odmowie, po błędzie z najdłuższym tekstem",
        [CaptionActivityBadge] = "Stan przebiegu: uruchamianie, działa, zatrzymywanie, kończenie",
        [CaptionScenarioSummary] =
            "Podsumowanie scenariusza: nazwa i opis, potem urządzenie, którego program zapisujący pliki nie "
            + "znajdzie, potem opis za długi, żeby pokazać go w całości",
        // A description is the scenario's own words and comes in the file's language, which for the
        // shipped library is English - so the sample is the same in every interface language.
        [SampleScenarioDescription] =
            "A pendrive wearing out while the application writes to it. After the first megabyte it slows "
            + "down, after four it refuses one write in five, and after eight it turns read only.",
        [SampleSectionHeading] = "Scenariusz",
        // A path is a value, not prose, and stays as it is in every language.
        [SampleApplicationPath] = "C:\\Program Files\\Example\\example-app.exe",
        [SampleMountFolderPath] = "C:\\Tests\\example-app\\Data",
        [SampleVerdictReason] =
            "Plików na urządzeniu nie sprawdzono po zakończeniu aplikacji, więc nie wiadomo, czy "
            + "dalej tam są.",
        [SampleReportPath] = "C:\\Users\\Example\\Documents\\raport-przebiegu.json",

        [ScenarioSchemaRefused] =
            "Scenariusz nie mówi, w której wersji formatu jest zapisany, albo mówi to w postaci, "
            + "której to narzędzie nie czyta. Jego pierwszy wiersz powinien brzmieć 'scenarioSchema: 1'.",
        [ScenarioSchemaTooNew] =
            "Scenariusz jest zapisany w nowszej wersji formatu, niż rozumie to narzędzie. Plik jest "
            + "najpewniej w porządku - to narzędzie jest od niego starsze.",
        [ScenarioMetaRefused] =
            "W scenariuszu brakuje sekcji 'meta', brakuje w niej nazwy, opisu albo ziarna (seed), "
            + "albo któreś z nich jest zapisane w postaci, której to narzędzie nie czyta.",

        [ScenarioNameField] = "Scenariusz",
        [ScenarioDescriptionField] = "Opis",
        [ScenarioDescriptionShortened] = "{0}... (tu skrócone, resztę ma plik scenariusza)",

        [RunScenarioReady] = "Scenariusz wczytany. Naciśnij Uruchom, żeby zobaczyć, czego dowodzi.",
        [RunScenarioPathChanged] =
            "Ścieżka wskazuje teraz inny plik. Zostanie wczytany, gdy przestaniesz pisać albo naciśniesz Enter.",
        [RunWorkingReadOnly] = "Czytam scenariusz i ustalam, czego może dowieść. Nic nie powstaje.",
        [RunPhaseBeforeDevice] = "Przygotowuję przebieg. Nic jeszcze nie powstało.",
        [RunPhaseCreatingDevice] =
            "Tworzę urządzenie wirtualne. To schodzi do warstwy magazynowej i może zająć do minuty.",
        [RunPhaseHoldingDevice] =
            "Urządzenie wirtualne jest podpięte, a testowana aplikacja na nim pracuje. Zatrzymaj "
            + "kończy aplikację i zwalnia urządzenie.",
        [RunPhaseReleasingDevice] = "Zwalniam urządzenie wirtualne.",
        [RunStopping] = "Zatrzymuję. Aplikacja jest kończona, a urządzenie zwalniane.",
        [RunWillClose] = "Okno zamknie się, gdy przebieg stanie, a urządzenie zostanie zwolnione.",
        [RunFinished] = "Przebieg się zakończył. Jego wynik jest poniżej.",
        [RunStayedOpen] =
            "Okno zostało otwarte, bo przebieg zostawił niżej coś do przeczytania. Zamknij je "
            + "ponownie, żeby wyjść.",
        [RunThrew] =
            "Przebieg zatrzymał się na błędzie, którego nie umiał obsłużyć. Jeśli trzymał "
            + "urządzenie, zwolnił je po drodze, a linie wyżej mówią, jak to poszło. Treść błędu stoi niżej.",
        [StopQuestion] =
            "Zatrzymanie kończy testowaną aplikację i każdy program, który ona uruchomiła, a potem "
            + "zwalnia urządzenie wirtualne. Przebieg się nie dokończy, więc nie dowiedzie niczego "
            + "o aplikacji. Zatrzymać przebieg?",
        [StopQuestionClosing] =
            "Trwa przebieg. Zamknięcie okna najpierw go zatrzyma: testowana aplikacja i każdy "
            + "program, który uruchomiła, zostaną zakończone, a urządzenie wirtualne zwolnione. "
            + "Potem okno się zamknie. Zatrzymać przebieg i zamknąć?",
        [ActionConfirmStop] = "Zatrzymaj przebieg",
        [ActionKeepRunning] = "Nie zatrzymuj",
        [ElevationOffer] =
            "Przebieg z aplikacją tworzy urządzenie wirtualne, a to wymaga praw administratora, których "
            + "to okno nie ma. Uruchom okno ponownie jako administrator - Windows zapyta o zgodę, a wybrany "
            + "scenariusz, aplikacja i folder przejdą do nowego okna, w którym przycisk „Uruchom” będzie "
            + "dostępny. Bez aplikacji te prawa nie są potrzebne.",
        [ActionRestartAsAdministrator] = "Uruchom ponownie jako administrator",
        [ElevationDeclined] =
            "Okno nie zostało uruchomione ponownie, bo prośba o prawa administratora została odrzucona. "
            + "To okno zostaje bez zmian.",
        [ElevationNotStarted] = "Windows nie uruchomił okna ponownie jako administrator. {0}",
        [HandoverRefused] =
            "To okno uruchomiono z formularzem innego okna, ale nie dało się go odczytać, więc pola są puste.",
        [HandoverLeftBehind] =
            "Te pola były za długie, żeby przejść z poprzedniego okna, i są puste: {0}.",
        [FactApplicationStopped] = "zakończona przy zatrzymaniu przebiegu",
        [FactDeviceNotReleased] = "{0}, nie zwolnione w całości - może być nadal podpięte, zobacz dziennik przebiegu",
        [FactDeviceNoLetter] = "{0}, bez litery dysku",

        [ReportFileFilter] = "Raporty przebiegu (*.json)|*.json|Raporty testów JUnit XML dla CI (*.xml)|*.xml|Wszystkie pliki (*.*)|*.*",
        [ReportFileName] = "raport-przebiegu",
        [ReportSaved] = "Raport zapisany: {0}.",
        [ReportNotSaved] =
            "Raport nie został zapisany: {0}. To, co było wcześniej pod tą ścieżką, się nie zmieniło. "
            + "System odpowiedział: {1}",

        [ConsentHeading] = "Uruchomić ten program?",
        [ConsentExplanation] =
            "Nic jeszcze nie powstało. Jeśli się zgodzisz, przebieg utworzy urządzenie wirtualne, "
            + "uruchomi poniższy program i wstrzyknie awarie w trakcie jego pracy. Każda część "
            + "polecenia jest pokazana osobno i w trzech postaciach, żeby to, co widzisz, było "
            + "dokładnie tym, co zostanie uruchomione.",
        [ConsentLooksHostile] =
            "To polecenie zawiera znaki, które mogą zmienić to, co pokazuje ekran, nie zmieniając "
            + "tego, co zostanie uruchomione. Zanim zaufasz którejkolwiek części, porównaj jej trzy "
            + "postacie. Rozstrzyga postać bajtowa.",
        [ConsentProgram] = "Program",
        [ConsentArgument] = "Argument {0} z {1}",
        [ConsentArgumentEmpty] = "Argument {0} z {1}, pusty - program dostanie go jako pustą wartość",
        [ConsentWorkingDirectory] = "Katalog roboczy",
        [ConsentMountPath] = "Folder, w którym urządzenie też się pojawi (utworzony, jeśli go nie ma, i usunięty po przebiegu, jeśli ten przebieg go utworzył)",
        [ConsentNoArguments] = "Program nie dostaje żadnych argumentów.",
        [ConsentNoWorkingDirectory] =
            "Katalog roboczy nie jest podany, więc program wystartuje w katalogu, z którego "
            + "uruchomiono to narzędzie.",
        [ConsentFormAsWritten] = "Tak, jak zapisano",
        [ConsentFormRevealed] = "Z ukrytymi znakami",
        [ConsentFormBytes] = "Bajty (UTF-8, szesnastkowo)",
        [ActionStartProgram] = "Uruchom program",
        [ActionDoNotStart] = "Nie uruchamiaj",

        // ----- what a run says, in the log --------------------------------------
        //
        // Fault names, rule names, scenario field names and the values quoted from a file stay
        // as they are, exactly as in the command line: they are identifiers a person writes into
        // the file, not prose.
        [ApplicationMessageKeys.ScenarioAccepted] = "Scenariusz przyjęty.",
        [ApplicationMessageKeys.ScenarioProvedNothing] =
            "Ten przebieg niczego nie dowiódł. Żadna awaria nie dotarła do urządzenia, więc żadna "
            + "reguła nie miała czego ocenić. Werdykt każdej reguły jest w wyniku.",
        [ApplicationMessageKeys.ScenarioAsksForNoFault] =
            "Ten scenariusz nie prosi o żadną awarię, więc żadnej nie wstrzyknięto. Werdykt każdej "
            + "reguły jest w wyniku.",
        [ApplicationMessageKeys.SoftRuleRaisedToAssertion] =
            "Reguła '{0}' jest miękka, a ten scenariusz podniósł ją do twardej asercji. Reguły "
            + "miękkie opisują zachowanie, które bywa poprawne, więc spodziewaj się, że nie przejdzie "
            + "także w aplikacjach, które nie robią nic złego.",
        [ApplicationMessageKeys.UnknownRule] =
            "Nie ma reguły werdyktu o nazwie '{0}' i żadna nazwa w katalogu nie jest na tyle "
            + "bliska, żeby ją podpowiedzieć.",
        [ApplicationMessageKeys.UnknownRuleWithSuggestion] =
            "Nie ma reguły werdyktu o nazwie '{0}'. Najbliższa to '{1}'.",
        [ApplicationMessageKeys.AssertionEntryIsNotARuleName] =
            "Wpis {0} w sekcji 'assertions' nie jest nazwą reguły. Zapisz każdą regułę jako jedną "
            + "nazwę po myślniku, jedną w wierszu.",
        [ApplicationMessageKeys.RuleCouldNotBeJudged] = "Reguły '{0}' nie dało się ocenić: {1}",
        [ApplicationMessageKeys.RuleBroken] = "Reguła '{0}' złamana: {1}",
        [ApplicationMessageKeys.RuleKept] = "Reguła '{0}' dotrzymana: {1}",
        [ApplicationMessageKeys.RuleHadNothingToJudge] = "Reguła '{0}' nie miała czego oceniać: {1}",
        [ApplicationMessageKeys.TimelineStepsRefused] =
            "Kroki osi czasu, których nie da się wykonać tak, jak je zapisano: {0} z {1}. Powód "
            + "każdego stoi niżej:",
        [ApplicationMessageKeys.LaunchProfileNotUsable] =
            "Profilu uruchomienia {0} nie dało się odczytać, więc nic nie wiadomo o tym, jak "
            + "uruchomić aplikację. Profil to lokalny plik, który należy do Ciebie - nigdy nie "
            + "przychodzi w scenariuszu, a to narzędzie nigdy nie szuka go samo.",
        [ApplicationMessageKeys.LaunchProfileIncomplete] =
            "Profil uruchomienia {0} nie podaje programu (executable), więc nie mógł niczego "
            + "uruchomić. Argumenty i katalog roboczy są opcjonalne. Program nie jest.",
        [ApplicationMessageKeys.LaunchProfileFieldOfTheWrongNodeKind] =
            "Profil uruchomienia {0} zapisuje '{1}' w postaci, której ta wersja nie czyta, więc nic "
            + "nie zostało uruchomione. executable i workingDirectory to po jednej wartości, a "
            + "arguments to jedna wartość albo lista pojedynczych wartości.",
        [ApplicationMessageKeys.LaunchProfileProgramNotInFull] =
            "Program '{1}' (z {0}) nie jest podany pełną ścieżką, więc nic nie zostało uruchomione. "
            + "Podaj pełną ścieżkę do pliku .exe, na przykład C:\\Program Files\\App\\app.exe. "
            + "Krótszą nazwę Windows szuka w miejscach, które sam wybiera, nigdy w katalogu "
            + "roboczym, a plik wsadowy czyta jeszcze raz cmd.exe, który dzieli argumenty według "
            + "własnych reguł. Żeby uruchomić plik wsadowy, napisz profil uruchomienia, który podaje "
            + "cmd.exe jako program, a /c i plik jako argumenty - wtedy okno zgody pokaże, kto je czyta.",
        [ApplicationMessageKeys.LaunchProfileMountPathNotAFolder] = 
            "Folder dla urządzenia '{1}' (z {0}) nie jest pełną ścieżką do folderu na dysku z literą, więc nic "
            + "nie zostało utworzone ani uruchomione. Wybierz folder w rodzaju C:\\Tests\\AppData - nie udział "
            + "sieciowy i nie katalog główny dysku.",
        [ApplicationMessageKeys.LaunchProfileWorkingDirectoryNotInFull] =
            "Katalog roboczy '{1}' (z {0}) nie jest pełną ścieżką, więc nic nie zostało "
            + "uruchomione. Windows liczyłby go od katalogu, z którego uruchomiono to narzędzie, a "
            + "ten zmienia się z każdym miejscem uruchomienia. Podaj pełną ścieżkę albo pomiń to pole.",
        [ApplicationMessageKeys.ScenarioValueLooksHostile] =
            "To pole albo wartość niesie znaki, które mogą zmienić to, co pokazuje ekran, nie "
            + "zmieniając tego, co mówi plik. Rozpisane wyglądają tak: {0} i {1}. Odmowa wyżej mówi "
            + "prawdę o pliku - to, jak wyglądał, mogło jej nie mówić.",
        [ApplicationMessageKeys.LaunchRefusedNobodyToAsk] =
            "Nic nie zostało uruchomione. Uruchomienie programu wymaga zgody człowieka, a nie było "
            + "kogo zapytać.",
        [ApplicationMessageKeys.LaunchDeclined] =
            "Nic nie zostało uruchomione. Na uruchomienie programu nie było zgody, a wszystko, co "
            + "nie jest zgodą, jest odmową.",
        [ApplicationMessageKeys.DeviceHeldForApplication] =
            "Urządzenie wirtualne {0} istnieje i zostaje dokładnie tak długo jak aplikacja. Zostanie "
            + "zwolnione, gdy aplikacja się zakończy, jakkolwiek się zakończy.",
        [ApplicationMessageKeys.DeviceHeldUntilPulledOut] =
            "Urządzenie wirtualne {0} istnieje. Scenariusz wyciągnie je w trakcie pracy aplikacji, tak "
            + "jak ktoś wyciąga pendrive bez bezpiecznego usuwania, więc błędy po tej chwili są tym, co "
            + "ten przebieg sprawdza.",
        [ApplicationMessageKeys.DeviceGoneBeforeApplication] =
            "Urządzenie wirtualne {0} powstało i od razu zostało wyciągnięte, bo scenariusz każe to "
            + "zrobić na starcie. Aplikacja uruchomi się bez niego.",
        [ApplicationMessageKeys.DeviceWithoutVolume] =
            "Urządzenie nie dostanie systemu plików, więc nie będzie miało litery dysku ani folderu. "
            + "Program, który zapisuje pliki, go nie znajdzie i będzie zapisywał gdzie indziej, więc "
            + "przebieg nie powie nic o tym, jak radzi sobie z awariami. Takie urządzenie nadaje się "
            + "tylko dla programu, który pisze prosto na dysk. Dla programu zapisującego pliki dopisz "
            + "w sekcji device scenariusza 'fileSystem: exFAT' i 'driveLetter: auto'.",
        [ApplicationMessageKeys.DeviceWithoutPath] =
            "Urządzenie dostanie system plików, ale nie dostanie litery dysku ani folderu, więc program, "
            + "który zapisuje pliki, go nie znajdzie. Dopisz w sekcji device scenariusza 'driveLetter: auto', "
            + "wybierz folder dla urządzenia w sekcji Aplikacja do przetestowania albo podaj go jako "
            + "'mountPath' w profilu uruchomienia.",
        [ApplicationMessageKeys.DeviceFoundAtLetter] =
            "Urządzenie to dysk {0}:. Do urządzenia trafia tylko to, co aplikacja zapisze właśnie tam.",
        [ApplicationMessageKeys.DeviceFoundInFolder] =
            "Urządzenie jest podpięte w folderze {0}. Do urządzenia trafia tylko to, co aplikacja "
            + "zapisze właśnie tam.",
        [ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder] =
            "Urządzenie to dysk {0}: i jest też podpięte w folderze {1}. Do urządzenia trafia tylko to, "
            + "co aplikacja zapisze w jednym z tych miejsc.",
        [ApplicationMessageKeys.DeviceFoundNowhere] =
            "Przebieg prosił o literę dysku albo folder, a urządzenie nie ma żadnego z nich, więc "
            + "program, który zapisuje pliki, go nie znajdzie. Przebieg idzie dalej.",
        [ApplicationMessageKeys.DeviceNeverUsedByApplication] =
            "Podczas pracy aplikacji do tego urządzenia nie dotarł żaden odczyt ani zapis. To nie "
            + "znaczy, że zawiodło urządzenie albo scenariusz: aplikacja najpewniej zapisywała pliki "
            + "gdzie indziej. Sprawdź, na który dysk albo folder była skierowana.",
        [ApplicationMessageKeys.DeviceUsedWhileApplicationRan] =
            "Podczas pracy aplikacji urządzenie obsłużyło operacji: {0}, odmówiło: {1}, a nośnik "
            + "przyjął bajtów: {2}. Windows też sam czyta i zapisuje na urządzeniu, więc same te "
            + "liczby nie pokazują, że aplikacja go użyła.",
        [ApplicationMessageKeys.FaultTookEffectOnTheDevice] =
            "Awaria zadziałała na urządzeniu: odmawiało, opóźniało, przekłamywało albo wstrzymywało "
            + "obsługiwane operacje, zgłaszało nośnik tylko do odczytu albo zniknęło, tak jak kazał krok. "
            + "Te operacje pochodzą od każdego programu, który korzystał z urządzenia: testowanej "
            + "aplikacji, systemu plików i samego Windows.",
        [ApplicationMessageKeys.LaunchStarting] =
            "Uruchamiam aplikację. Wszystko, co wypisze, pojawi się w sekcji Wyjście aplikacji.",
        [ApplicationMessageKeys.LaunchApplicationEnded] =
            "Aplikacja zakończyła się kodem {0}. To kod samej aplikacji, nie tego narzędzia - to "
            + "dowód o testowanym programie, a to, czego dowiódł przebieg, stoi osobno.",
        [ApplicationMessageKeys.DeviceSectionMissing] =
            "Scenariusz nie ma sekcji 'device', więc nie ma urządzenia do utworzenia.",
        [ApplicationMessageKeys.DeviceFieldNotUnderstood] =
            "Pole 'device.{0}' nie jest zrozumiałe: '{1}'. Popraw scenariusz.",
        [ApplicationMessageKeys.DriveLetterStatusWas] =
            "Warstwa magazynowa odpowiedziała statusem {0} na prośbę o literę dysku. Ta liczba "
            + "pochodzi z tabeli AddAccessPath i można ją sprawdzić: 5 znaczy, że samo żądanie było "
            + "błędne, 42002, że litera jest zajęta, 42007, że to nie jest litera, a 40001, że ten "
            + "proces nie może jej nadać.",
        [ApplicationMessageKeys.DriveLetterRemovalStatusWas] =
            "Warstwa magazynowa odpowiedziała statusem {0} na prośbę o zdjęcie litery dysku. Ta "
            + "liczba pochodzi z tabeli RemoveAccessPath albo ze wspólnych kodów zwrotnych API "
            + "magazynu stronę dalej i można ją tam sprawdzić.",
        [ApplicationMessageKeys.DeviceReleasedAfterApplication] =
            "Urządzenie wirtualne zostało zwolnione po zakończeniu aplikacji.",
        [ApplicationMessageKeys.DeviceReleasedWithoutApplication] =
            "Urządzenie wirtualne zostało zwolnione. Testowana aplikacja nie została na nim uruchomiona.",
        [ApplicationMessageKeys.DeviceReleasedAfterFailure] =
            "Urządzenie zostało zwolnione, zanim przebieg się zakończył.",
        [ApplicationMessageKeys.MonitorApplicationOnDevice] =
            "Co procesy samej aplikacji zrobiły na tym urządzeniu: zapisane bajty {0} (pliki: {1}), "
            + "odczytane bajty {2}, nieudane operacje {3}. W odróżnieniu od liczb urządzenia te nie "
            + "obejmują Windows ani innych programów.",
        [ApplicationMessageKeys.MonitorApplicationNothingOnDevice] =
            "Procesy samej aplikacji nie odczytały ani nie zapisały na tym urządzeniu ani jednego bajtu, "
            + "więc wszystko, co urządzenie obsłużyło, pochodziło od Windows albo innych programów. Jeśli "
            + "aplikacja miała zapisywać tu pliki, sprawdź, na który dysk albo folder była skierowana.",
        [ApplicationMessageKeys.MonitorIncomplete] =
            "Monitor, który śledzi pliki samej aplikacji, nie widział wszystkiego ({0}), więc liczby o "
            + "tych plikach mogą być niższe niż w rzeczywistości.",
        [ApplicationMessageKeys.MediumFilesChanged] =
            "Potem urządzenie zostało odczytane jeszcze raz, tak jak zobaczysz je po wyjęciu i ponownym "
            + "włożeniu. Pliki, które nie są takie, jak na koniec pracy aplikacji: {0}.",
        [ApplicationMessageKeys.MediumFileLine] = "{0}",
        [ApplicationMessageKeys.MediumFileMissing] = "{0} - tego pliku już nie ma.",
        [ApplicationMessageKeys.MediumFileOtherVersion] =
            "{0} - plik jest w innej wersji, zwykle sprzed zapisu.",
        [ApplicationMessageKeys.MediumFileDamaged] =
            "{0} - plik jest, ale część jego treści przepadła, od bajtu {1}.",
        [ApplicationMessageKeys.MediumFileCameBack] =
            "{0} - plik znowu jest, choć został usunięty albo zmienił nazwę.",
        [ApplicationMessageKeys.MediumWhole] =
            "Potem urządzenie zostało odczytane jeszcze raz, tak jak zobaczysz je po wyjęciu i ponownym "
            + "włożeniu. Każdy plik jest taki, jak na koniec pracy aplikacji.",
        [ApplicationMessageKeys.MediumPartlyChecked] =
            "Nie każdy plik na urządzeniu dało się sprawdzić ({0}), więc straconych może być więcej.",
        [ApplicationMessageKeys.MediumNoneMissing] =
            "Scenariusz wyciągnął urządzenie, więc zostało podłączone jeszcze raz, żeby poszukać plików "
            + "aplikacji. Żadnego nie brakuje.",
        [ApplicationMessageKeys.MediumContentNotCompared] =
            "Zawartości plików nie porównano ({0}). Plik, który był zapisywany w chwili wyciągnięcia, "
            + "może być krótszy, niż powinien, albo pusty.",
        [ApplicationMessageKeys.MediumNotChecked] =
            "Plików na urządzeniu nie sprawdzono po zakończeniu aplikacji ({0}), więc ten przebieg nie "
            + "powie, czy któryś z nich przepadł.",
        [ApplicationMessageKeys.MonitorNotStarted] =
            "Monitor, który śledzi pliki samej aplikacji, nie wystartował ({0}), więc ten przebieg nie "
            + "powie, które pliki na urządzeniu aplikacja odczytała albo zapisała. Liczby samego "
            + "urządzenia są nienaruszone.",

        [RunMessageKeys.ProgramsLeftRunning] =
            "Programy uruchomione przez aplikację nadal działają: {0}. Przebieg kończy się razem "
            + "z aplikacją i na nie nie czeka, więc urządzenie zostaje teraz zwolnione, choć mogą z niego "
            + "korzystać, a tego, co od tej chwili wypiszą, już tu nie zobaczysz. Jeśli to właśnie jeden "
            + "z nich chcesz testować, wskaż w tym oknie ten program.",
        [RunMessageKeys.OutputStillHeld] =
            "Aplikacja się zakończyła, ale coś, co uruchomiła, nadal działa i trzyma jej wyjście. "
            + "Windows nie podał, który to program, więc poszukaj go w Menedżerze zadań. Przebieg kończy "
            + "się razem z aplikacją i na niego nie czeka, więc urządzenie zostaje teraz zwolnione, "
            + "a tego, co ten program od tej chwili wypisze, już tu nie zobaczysz.",
        [RunMessageKeys.OutputNotRelayed] =
            "Części wyjścia aplikacji nie dało się przekazać, bo zapis się nie powiódł: {0}",
        [RunMessageKeys.InterruptedBeforeDevice] =
            "Zatrzymane. Nic jeszcze nie powstało, więc nie ma czego zwalniać.",
        [RunMessageKeys.InterruptedWhileCreating] =
            "Zatrzymuję w trakcie tworzenia urządzenia. Tworzenie zostanie najpierw dokończone, a "
            + "urządzenie potem zwolnione, bo zatrzymanie w połowie zostawiłoby je podpięte.",
        [RunMessageKeys.InterruptedWhileHolding] =
            "Zatrzymuję. Kończę testowaną aplikację, jeśli działa, i zwalniam urządzenie.",
        [RunMessageKeys.InterruptedWhileReleasing] =
            "Urządzenie jest zwalniane i zwalnianie trwa dalej. Zakończenie tego procesu teraz "
            + "zostawiłoby urządzenie podpięte.",
        [RunMessageKeys.InterruptedAgain] =
            "Już zatrzymuję. Urządzenie zostanie zwolnione, zanim przebieg się zakończy.",
        [RunMessageKeys.ApplicationEndedByInterruption] =
            "Testowana aplikacja została zakończona, bo przebieg zatrzymano. Zakończyła się kodem "
            + "{0}. Zatrzymanie dotarło do niej pierwsze, więc ten kod nic nie mówi o tym, jak "
            + "skończyłaby sama.",
        [RunMessageKeys.ApplicationNotStartedByInterruption] =
            "Testowana aplikacja nie została uruchomiona, bo przebieg zatrzymano tuż przed nią.",
        [RunMessageKeys.ApplicationTreeNotEnded] =
            "Zatrzymanie mogło nie objąć wszystkich programów uruchomionych przez testowaną aplikację, "
            + "więc część z nich może nadal działać. Sprawdź Menedżer zadań i zakończ te, które zostały. "
            + "Odpowiedź Windows: {0}",
        [RunMessageKeys.ApplicationEndedAroundInterruption] =
            "Przebieg zatrzymano w trakcie pracy testowanej aplikacji, a aplikacja zakończyła się, "
            + "zanim to narzędzie zdążyło ją zakończyć. Kod, z jakim skończyła, mógł wynikać "
            + "z zatrzymania, a nie z jej własnej pracy.",
        [RunMessageKeys.ApplyOutsideTimeline] =
            "Scenariusz używa 'apply' poza osią czasu (łącznie {0}). Ta wersja czyta awarie tylko "
            + "z kroków osi czasu, więc te zostały pominięte i liczą się jako zamówione, a niewstrzyknięte.",
        [RunMessageKeys.ApplicationNotStartedArmingFailed] =
            "Aplikacja nie została uruchomiona: awarii, których żąda scenariusz, nie dało się "
            + "uzbroić, więc jej uruchomienie niczego by o niej nie dowiodło. Urządzenie jest zwalniane.",
        [RunMessageKeys.StepsTookEffect] =
            "Na urządzeniu zadziałały awarie, których żąda ten scenariusz: {0} z {1}.",
        [RunMessageKeys.StepThresholdNotReached] =
            "Krok {0} ('{1}'): nie włączył się. Czekał na {2} bajtów, a nośnik przyjął łącznie {3}.",
        [RunMessageKeys.StepSwitchNotCompleted] =
            "Krok {0} ('{1}'): próg {2} bajtów został osiągnięty, ale przełączenie nie skończyło "
            + "się, zanim aplikacja się zakończyła.",
        [RunMessageKeys.StepReplacedBeforeAnyOperation] =
            "Krok {0} ('{1}'): włączył się przy {2} bajtach i został zastąpiony przez następny krok, "
            + "zanim urządzenie obsłużyło choć jedną operację, więc nic na niego nie trafiło.",
        [RunMessageKeys.StepNoEffect] =
            "Krok {0} ('{1}'): włączył się przy {2} bajtach, ale póki trwał, na urządzeniu nie "
            + "pokazało się nic, czego mógłby odmówić, co opóźnić, przekłamać albo wstrzymać.",
        [RunMessageKeys.StepNotArmed] =
            "Krok {0} ('{1}'): urządzenie nigdy go nie dostało, z powodu podanego wyżej.",
        [RunMessageKeys.StepTookEffect] = "Krok {0} ('{1}'): zadziałał - {2}.",
        [RunMessageKeys.StepEffectRefused] = "odmówione operacje: {0}",
        [RunMessageKeys.StepEffectReadOnly] = "system traktuje nośnik jako tylko do odczytu",
        [RunMessageKeys.StepEffectAltered] = "przekłamane bajty: {0}",
        [RunMessageKeys.StepEffectDelayed] = "opóźnione operacje: {0}",
        [RunMessageKeys.StepEffectWithheld] = "bajty niezachowane: {0}, zachowane na żądanie: {1}, żądania zrzutu: {2}",
        [RunMessageKeys.StepEffectFreeSpace] = "zostawione wolne bajty: {0}",
        [RunMessageKeys.StepEffectGone] = "Windows nie pokazuje już dysku urządzenia",
        [RunMessageKeys.StepEffectUnnamed] = "żaden licznik nie mówi, co zrobił",
        [RunMessageKeys.StepEffectWithStrikes] = "{0}, trafienia: {1}, ocenione operacje: {2}",
        [RunMessageKeys.VolumeWasAlreadyFuller] =
            "Wolumin urządzenia miał tylko {0} bajtów wolnych, gdy uzbrajano 'no-space', mniej niż "
            + "{1}, które scenariusz kazał zostawić. Niczego nie zapełniono, bo wolumin był już tak "
            + "pełny, jak chciał scenariusz.",

        [DeviceRefusalKeys.SizeBeyondWhatCanBeBacked] =
            "Wartość {1} podana dla '{0}' jest większa niż jakiekolwiek urządzenie, które to "
            + "narzędzie może postawić za scenariuszem. Urządzenie jest trzymane w pamięci jako jeden "
            + "blok, więc sufitem jest największy blok, na jaki pozwala środowisko uruchomieniowe, "
            + "czyli 2147483591 bajtów. Nic nie powstało.",
        [DeviceRefusalKeys.SizeIsNotWholeSectors] =
            "Wartość {1} podana dla '{0}' nie jest całkowitą liczbą sektorów przy rozmiarze sektora, "
            + "którego żąda ten scenariusz. Urządzenie jest adresowane sektorami, więc reszta po "
            + "prostu by nie istniała, a urządzenie byłoby mniejsze, niż mówi plik. Nic nie zostało "
            + "zaokrąglone i nic nie powstało.",
        [DeviceRefusalKeys.MountPathNotDelivered] =
            "Scenariusz podaje folder do zamontowania urządzenia, a scenariusz nie może go nieść: folder "
            + "to miejsce na Twoim komputerze, wybrane dla Twojej aplikacji. Nic nie zostało utworzone. "
            + "Usuń to pole ze scenariusza i wybierz folder w wierszu pod aplikacją.",
        [DeviceRefusalKeys.FieldIsNotASingleValue] =
            "Pole 'device.{0}' jest zapisane jako lista albo blok, a mieści jedną wartość. Popraw scenariusz.",

        [LaunchMessageKeys.CouldNotStart] =
            "Aplikacji nie dało się uruchomić, więc ten przebieg nie ma nic do powiedzenia o jej "
            + "zachowaniu. Samo polecenie zostało zrozumiane - zawiodło jego wykonanie, więc "
            + "programu nie ma, jest nieosiągalny albo ta maszyna nie umie go uruchomić.",

        [TargetRefusalKeys.UnresolvedIdentity] =
            "Celu nie dało się ustalić, więc nie można dowieść, że należy do tego przebiegu.",
        [TargetRefusalKeys.NotCreatedByThisRun] =
            "Cel nie jest urządzeniem wirtualnym utworzonym przez ten przebieg. Nic mu nie zrobiono.",

        [TimelineRefusalKeys.FaultNotSupported] = "Krok {0}: ta wersja nie umie jeszcze wstrzyknąć '{1}'.",
        [TimelineRefusalKeys.TriggerNotSupported] =
            "Krok {0}: na razie rozumiane są tylko 'start: true' i 'bytesWritten: <liczba>', a ten "
            + "krok czeka na coś innego.",
        [TimelineRefusalKeys.ThresholdIsNotAWholeNumber] =
            "Krok {0}: 'bytesWritten' nie jest całkowitą liczbą bajtów.",
        [TimelineRefusalKeys.ThresholdOutOfRange] =
            "Krok {0}: 'bytesWritten' musi być większe od zera. Urządzenie, które nie przyjęło "
            + "żadnego bajtu, już osiągnęło zero, a to mówi 'start: true' - jedno znaczenie "
            + "potrzebuje jednego zapisu.",
        [TimelineRefusalKeys.TriggerDoesNotAdvance] =
            "Krok {0}: odpala nie później niż krok zapisany przed nim. 'bytesWritten' liczy od "
            + "początku przebiegu, a nie od poprzedniego kroku, więc ten byłby już należny w chwili, "
            + "gdy nadejdzie wcześniejszy, i zastąpiłby go, zanim wcześniejszy w ogóle stałby się "
            + "stanem urządzenia.",
        [TimelineRefusalKeys.StepAfterScheduleEnd] =
            "Krok {0}: stoi po 'write-protect', 'no-space' albo 'abrupt-disconnect', a w tej wersji po "
            + "żadnej z nich nic nie może nastąpić. Pod 'write-protect' nośnik nie przyjmuje bajtów, pod "
            + "'no-space' przyjmuje tylko te systemu plików, a po 'abrupt-disconnect' urządzenia już nie "
            + "ma, więc na liczbie bajtów, na którą czeka ten krok, nie da się polegać. Przenieś ten "
            + "krok przed tę awarię albo go usuń.",
        [TimelineRefusalKeys.FaultNeedsAFileSystem] =
            "Krok {0}: '{1}' zapełnia wolumin urządzenia, a to urządzenie nie będzie go miało. "
            + "Ustaw 'device.fileSystem' na system plików inny niż RAW, na przykład exFAT.",
        [TimelineRefusalKeys.FreeBytesIsNotAWholeNumber] =
            "Krok {0}: 'freeBytes' nie jest całkowitą liczbą bajtów.",
        [TimelineRefusalKeys.FreeBytesOutOfRange] =
            "Krok {0}: 'freeBytes' musi wynosić od 0 do 'sizeBytes' urządzenia. Wolumin nie może "
            + "mieć więcej wolnego miejsca niż urządzenie pod nim.",
        [TimelineRefusalKeys.ModifierNotSupported] =
            "Krok {0}: ta wersja stosuje jeden modyfikator, 'frequency'. Pozostałe zmieniają, "
            + "których operacji dotyka awaria, więc wykonanie kroku bez nich byłoby innym "
            + "eksperymentem pod nazwą zapisaną w pliku.",
        [TimelineRefusalKeys.ModifiersAreNotAMapping] =
            "Krok {0}: 'modifiers' musi być blokiem nazwanych modyfikatorów.",
        [TimelineRefusalKeys.FrequencyNotApplicable] =
            "Krok {0}: częstotliwości nie da się zastosować do '{1}'. Ta wersja rozrzedza awarie, "
            + "o których decyduje dla każdej operacji osobno, a ta jest albo stanem nośnika, albo "
            + "skutkiem dla całego zakresu - ani jedno, ani drugie nie ma operacji do liczenia.",
        [TimelineRefusalKeys.FrequencyIsNotAMapping] =
            "Krok {0}: 'frequency' musi być blokiem, jak w 'frequency: {{ oneIn: 5 }}'.",
        [TimelineRefusalKeys.FrequencyNotSupported] =
            "Krok {0}: ta wersja czyta jedną postać częstotliwości, 'oneIn'.",
        [TimelineRefusalKeys.OneInIsNotAWholeNumber] =
            "Krok {0}: 'oneIn' musi być całkowitą liczbą operacji.",
        [TimelineRefusalKeys.OneInOutOfRange] =
            "Krok {0}: 'oneIn' musi wynosić co najmniej 2. Jeden na jeden to już znaczenie kroku "
            + "bez modyfikatora.",
        [TimelineRefusalKeys.ParametersNotSupported] =
            "Krok {0}: '{1}' nie przyjmuje parametrów, więc blok 'with' zostałby tu po cichu pominięty.",
        [TimelineRefusalKeys.ParametersAreNotAMapping] =
            "Krok {0}: 'with' nie jest mapą nazw parametrów na wartości.",
        [TimelineRefusalKeys.ParameterNotSupported] =
            "Krok {0}: 'with' niesie parametr, którego '{1}' tu nie przyjmuje. Uwzględnienie "
            + "zrozumianych i pominięcie reszty byłoby innym eksperymentem pod tą samą nazwą.",
        [TimelineRefusalKeys.LatencyNeedsDelay] =
            "Krok {0}: '{1}' potrzebuje 'with: {{ delayMs: <liczba> }}'. Wartości domyślnej nie "
            + "ma, bo każde opóźnienie wybrane tutaj oznaczałoby, że to narzędzie decyduje o "
            + "wielkości Twojego eksperymentu.",
        [TimelineRefusalKeys.DelayIsNotAWholeNumber] =
            "Krok {0}: 'delayMs' nie jest całkowitą liczbą milisekund.",
        [TimelineRefusalKeys.DelayOutOfRange] =
            "Krok {0}: 'delayMs' wychodzi poza zakres zmierzony przez to narzędzie, czyli od {2} do "
            + "{3}. Sufit to największe opóźnienie, przy którym dowiedziono, że urządzenie przeżywa, "
            + "a nie największe, jakie zniesie mechanizm.",
        [TimelineRefusalKeys.ClearNotSupported] =
            "Krok {0}: zdejmowanie awarii nie jest zaimplementowane, więc zdjęta awaria zostałaby włączona.",
        [TimelineRefusalKeys.StepAppliesNothing] = "Krok {0}: nie podaje żadnej awarii do zastosowania.",
        [TimelineRefusalKeys.ApplyIsNotASingleValue] =
            "Krok {0}: 'apply' jest zapisane jako lista albo blok. Krok stosuje jedną awarię, "
            + "podaną w tym samym wierszu.",
        [TimelineRefusalKeys.StepIsNotAMapping] =
            "Krok {0}: nie jest mapą, więc nie niesie ani wyzwalacza, ani akcji.",

        [VerdictReasons.NoFeedingFault] = "nie wstrzyknięto żadnej awarii, która zasila tę regułę.",
        [VerdictReasons.ThresholdNotMeasured] =
            "próg, którego potrzebuje, nie został jeszcze zmierzony, więc ocena oznaczałaby wzięcie "
            + "liczby z powietrza. Próg ustawiony za nisko daje fałszywe alarmy, a fałszywe alarmy "
            + "uczą ignorować prawdziwe.",
        [VerdictReasons.NoInterfaceObservation] =
            "ta wersja nie umie obserwować okien testowanej aplikacji, więc nie wie, czy cokolwiek "
            + "zostało pokazane człowiekowi.",
        [VerdictReasons.ApplicationDidNotFinish] =
            "aplikacja została zatrzymana albo skończyła się kodem błędu, więc nie powiedziała, że "
            + "jej praca jest zapisana.",
        [VerdictReasons.ApplicationWroteNothing] =
            "aplikacja nie zostawiła na urządzeniu pliku, któremu ta reguła mogłaby się przyjrzeć. "
            + "Reguła o awarii patrzy tylko na pliki zapisane w czasie jej działania.",
        [VerdictReasons.MonitorMissedEvents] =
            "monitor nie widział wszystkiego, co robiła aplikacja, więc ocena tej reguły opierałaby "
            + "się na niepełnym zapisie. Powód jest w raporcie, pod 'monitor'.",
        [VerdictReasons.CompletedWithoutFlush] =
            "aplikacja skończyła się normalnie, ale nie poprosiła o zrzucenie na urządzenie "
            + "wszystkiego, co zapisała. Wyjęcie urządzenia zaraz po takim zapisie może skasować te "
            + "dane. Niezrzucone pliki: {0}, bajty: {1}, od największego: {2}.",
        [VerdictReasons.EverythingFlushed] =
            "aplikacja zrzuciła na urządzenie wszystko, co zapisała w czasie działania awarii.",
        [VerdictReasons.FlushedWithoutBeingAsked] =
            "aplikacja zostawiła dane, których nie zrzuciła, ale Windows sam zrzucił dane na "
            + "urządzenie, więc mogą być bezpieczne. Żądania zrzutu odebrane przez urządzenie: {0}, "
            + "wysłane przez aplikację: {1}. Tak zwykle jest z NTFS i z dyskiem stałym, który Windows "
            + "właśnie szyfruje. Żeby tę regułę dało się ocenić, użyj w scenariuszu "
            + "'fileSystem: exFAT' albo FAT32 oraz 'removable: true'.",
        [VerdictReasons.ApplicationStillRunning] =
            "program uruchomiony przez aplikację działał jeszcze na końcu przebiegu i mógł dalej "
            + "pracować na swoich plikach.",
        [VerdictReasons.WriterUnknown] =
            "nie wiadomo, który program zapisał te dane. Windows nie podaje tego dla pliku "
            + "zmapowanego w pamięci ani otwartego pod drugą nazwą.",
        [VerdictReasons.MediumNotChecked] =
            "plików na urządzeniu nie sprawdzono po przebiegu albo nie sprawdzono ich do końca. Jeśli "
            + "aplikacja działała na urządzeniu, powód jest w raporcie, pod 'medium'.",
        [VerdictReasons.MediumMatchesWhatWasWritten] =
            "każdy plik, który aplikacja zostawiła na urządzeniu, jest na nim dalej, cały, po wyjęciu "
            + "urządzenia i ponownym włożeniu.",
        [VerdictReasons.MediumDiffersFromWhatWasWritten] =
            "aplikacja skończyła się normalnie, ale pliki, które zapisała, nie przetrwały wyjęcia "
            + "urządzenia i ponownego włożenia, i nic jej o tym nie powiedziało. Pliki, których już "
            + "nie ma: {0}, w innej wersji: {1}, uszkodzone: {2}. Nazwy: {3}.",
        [VerdictReasons.ApplicationWasTold] =
            "pliki, które aplikacja zapisała, nie przetrwały, ale przy każdym z nich dostała błąd, "
            + "więc mogła zareagować. Pliki: {0}. Nazwy: {1}.",
    }));

    /// <summary>Every language the interface carries, keyed by culture name.</summary>
    /// <remarks>
    /// A list rather than a switch, so adding a language is adding a table and never
    /// touching a view. The key sets are compared by a guard rather than by care.
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Languages { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = English,
            ["pl"] = Polish,
        };

    /// <summary>
    /// Renders a key. An unknown key is reported as itself rather than silently
    /// swallowed, because a missing translation must be visible rather than blank.
    /// </summary>
    /// <remarks>
    /// 🔴 IT FORMATS, ALWAYS, AND IT DID NOT UNTIL 2026-09-05. The command line half of
    /// this catalogue had the same hole and the audit named it S-15: a sentence carrying
    /// a placeholder came back with the placeholder still in it, because the rendering
    /// path never called Format. W3 repaired that side and left this one, for the honest
    /// reason that no interface sentence took an argument yet.
    ///
    /// ⚠️ THAT IS EXACTLY THE SHAPE OF A LATENT DEFECT: harmless while nobody uses the
    /// feature, and waiting for the first person who does. The window title became the
    /// first, so the repair travels with it rather than after it.
    ///
    /// A sentence whose braces are not a placeholder throws rather than formatting, and
    /// the raw text is the right answer there - it is what the catalogue says, and a
    /// crash over punctuation would be worse than the literal brace.
    ///
    /// What a sentence repeats came from outside - a path, a name, a message from Windows - so
    /// a character that hides or reorders the text around it is shown as a visible stand in.
    /// </remarks>
    public static string Render(string key, string culture = "en", params object[] arguments)
    {
        IReadOnlyDictionary<string, string> table =
            Languages.TryGetValue(culture, out var found) ? found : English;

        if (!table.TryGetValue(key, out string? text))
        {
            return $"[{key}]";
        }

        try
        {
            // Null provider on purpose. The whole solution builds with invariant
            // globalization, so asking for a culture here would throw - the same reason
            // the language is a plain string rather than a CultureInfo.
            return string.Format(null, text, VerbatimDisplay.InASentence(arguments));
        }
        catch (FormatException)
        {
            return text;
        }
    }

    /// <summary>
    /// The title bar for one screen, naming which screen it is.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY WINDOW USED TO CARRY THE SAME TITLE, and that was not a cosmetic
    /// shortcoming. The screenshot tool prints the captured window's title AS PROOF OF
    /// WHICH WINDOW IT CAUGHT, and a proof that reads the same for all three proves
    /// nothing. Measured on 2026-08-23: a run photographed the gallery while asking for
    /// the preview screen and reported full success - handle, title and size all correct.
    /// The only thing that differed was the window's SIZE, which nobody checks.
    ///
    /// DERIVED FROM THE HEADING RATHER THAN WRITTEN OUT THREE TIMES. Three separate
    /// title keys would be three more sentences able to drift from the screens they name,
    /// and two of them could quietly become identical again - which is the very fault
    /// this repairs. Composed here, a title cannot disagree with the screen it belongs to.
    ///
    /// The separator is part of the catalogue rather than punctuation in the code,
    /// because a translation may want the two halves the other way round.
    /// </remarks>
    public static string WindowTitleFor(string headingKey, string culture) =>
        Render(WindowTitleFormat, culture, Render(headingKey, culture), Render(WindowTitle, culture));
}
