using Vpl.Core.Sessions;

namespace Vpl.Gui;

/// <summary>What the manual screen itself says. What the session says is in <see cref="SessionStrings"/>.</summary>
/// <remarks>
/// Written for somebody who has never seen the program: each sentence says what happens on the screen or to their
/// application, and what a number counts. Names of faults and settings stay as a scenario spells them.
/// </remarks>
public static partial class ManualStrings
{
    /// <summary>The title of the screen.</summary>
    public const string Heading = "gui.manual.heading";
    public const string Explanation = "gui.manual.explanation";
    /// <summary>What the switch between the screens is called for a screen reader.</summary>
    public const string ScreenSwitch = "gui.manual.screens";
    public const string ScreenHeldByDevice = "gui.manual.screenHeldByDevice";
    public const string ScreenHeldByRun = "gui.manual.screenHeldByRun";
    public const string DeviceSection = "gui.manual.deviceSection";
    public const string KindLabel = "gui.manual.kind";
    public const string KindUsb = "gui.manual.kindUsb";
    public const string KindUsbNote = "gui.manual.kindUsbNote";
    public const string KindFixed = "gui.manual.kindFixed";
    public const string KindFixedNote = "gui.manual.kindFixedNote";
    public const string KindFromScenario = "gui.manual.kindFromScenario";
    public const string KindFromScenarioNote = "gui.manual.kindFromScenarioNote";
    public const string SizeLabel = "gui.manual.size";
    public const string SizeNote = "gui.manual.sizeNote";
    public const string FileSystemLabel = "gui.manual.fileSystem";
    public const string NameLabel = "gui.manual.name";
    public const string NameNote = "gui.manual.nameNote";
    /// <summary>Arguments: the file system, how many characters it allows.</summary>
    public const string LabelTooLong = "gui.manual.labelTooLong";
    /// <summary>Argument: the characters.</summary>
    public const string LabelHasASign = "gui.manual.labelHasASign";
    public const string CreateNote = "gui.manual.createNote";
    public const string ElevationNeeded = "gui.manual.elevationNeeded";
    public const string StateCreating = "gui.manual.stateCreating";
    public const string StateCreatingNote = "gui.manual.stateCreatingNote";
    public const string StateHealthy = "gui.manual.stateHealthy";
    public const string StateHealthyNote = "gui.manual.stateHealthyNote";
    public const string StateWaitingNote = "gui.manual.stateWaitingNote";
    /// <summary>Argument: the fault with its settings.</summary>
    public const string StateActing = "gui.manual.stateActing";
    public const string StateOut = "gui.manual.stateOut";
    public const string StateOutNote = "gui.manual.stateOutNote";
    public const string StateReleasing = "gui.manual.stateReleasing";
    public const string StateReleasingNote = "gui.manual.stateReleasingNote";
    /// <summary>Argument: the drive letter.</summary>
    public const string DriveIs = "gui.manual.driveIs";
    public const string DriveWithoutLetter = "gui.manual.driveWithoutLetter";
    /// <summary>Arguments: the fault, how much more has to be written.</summary>
    public const string WaitsForBytes = "gui.manual.waitsForBytes";
    public const string ActionRepair = "gui.manual.actionRepair";
    public const string ActionPlugIn = "gui.manual.actionPlugIn";
    public const string ActionCancelWaiting = "gui.manual.actionCancelWaiting";
    public const string ActionRelease = "gui.manual.actionRelease";
    public const string ReleaseQuestion = "gui.manual.releaseQuestion";
    public const string CloseQuestion = "gui.manual.closeQuestion";
    /// <summary>Added to either question.</summary>
    public const string NotSavedYet = "gui.manual.notSavedYet";
    public const string ActionConfirmRelease = "gui.manual.actionConfirmRelease";
    public const string ActionKeepDevice = "gui.manual.actionKeepDevice";
    public const string SessionOver = "gui.manual.sessionOver";
    public const string SessionOverWithTrouble = "gui.manual.sessionOverWithTrouble";
    public const string SessionNeverBegan = "gui.manual.sessionNeverBegan";
    /// <summary>Argument: what the system said.</summary>
    public const string SessionThrew = "gui.manual.sessionThrew";
    public const string FaultSection = "gui.manual.faultSection";
    public const string FaultLabel = "gui.manual.fault";
    public const string StartLabel = "gui.manual.start";
    public const string StartNow = "gui.manual.startNow";
    public const string StartNowNote = "gui.manual.startNowNote";
    public const string StartInSeconds = "gui.manual.startInSeconds";
    public const string StartInSecondsNote = "gui.manual.startInSecondsNote";
    public const string StartAfterBytes = "gui.manual.startAfterBytes";
    public const string StartAfterBytesNote = "gui.manual.startAfterBytesNote";
    /// <summary>Argument: the longest wait.</summary>
    public const string SecondsHint = "gui.manual.secondsHint";
    public const string AmountHint = "gui.manual.amountHint";
    /// <summary>Arguments: the smallest and the largest value.</summary>
    public const string DelayHint = "gui.manual.delayHint";
    public const string FreeBytesHint = "gui.manual.freeBytesHint";
    public const string OneInHint = "gui.manual.oneInHint";
    public const string ActionSwitchOn = "gui.manual.actionSwitchOn";
    public const string OneAtATime = "gui.manual.oneAtATime";
    public const string WhilePulledOut = "gui.manual.whilePulledOut";
    public const string TrafficSection = "gui.manual.trafficSection";
    public const string PaneLabel = "gui.manual.paneLabel";
    public const string PaneTraffic = "gui.manual.paneTraffic";
    public const string PanePrograms = "gui.manual.panePrograms";
    public const string ColumnProgram = "gui.manual.columnProgram";
    public const string ColumnWritten = "gui.manual.columnWritten";
    public const string ColumnRead = "gui.manual.columnRead";
    public const string ColumnErrors = "gui.manual.columnErrors";
    /// <summary>Arguments: a sentence about an error, how many times it happened.</summary>
    public const string ErrorRepeated = "gui.manual.errorRepeated";
    /// <summary>Arguments: the total since the device was ready, the amount in the last second.</summary>
    public const string TrafficWritten = "gui.manual.trafficWritten";
    /// <summary>Arguments: the total since the device was ready, the amount in the last second.</summary>
    public const string TrafficRead = "gui.manual.trafficRead";
    /// <summary>Argument: how much per second the top of the drawing stands for.</summary>
    public const string TrafficScale = "gui.manual.trafficScale";
    /// <summary>Arguments: how many seconds ago, how much was written and read in that second.</summary>
    public const string TrafficAt = "gui.manual.trafficAt";
    public const string TrafficNote = "gui.manual.trafficNote";
    public const string EffectRefused = "gui.manual.effectRefused";
    public const string EffectDelayed = "gui.manual.effectDelayed";
    public const string EffectChanged = "gui.manual.effectChanged";
    public const string EffectHeldBack = "gui.manual.effectHeldBack";
    public const string EffectsNote = "gui.manual.effectsNote";
    public const string JournalSection = "gui.manual.journalSection";
    public const string JournalEmpty = "gui.manual.journalEmpty";
    public const string ActionSave = "gui.manual.actionSave";
    public const string SaveNote = "gui.manual.saveNote";
    public const string ScenarioSaveFilter = "gui.manual.scenarioSaveFilter";
    public const string ScenarioFileName = "gui.manual.scenarioFileName";
    public const string StayOnTop = "gui.manual.stayOnTop";
    public const string GalleryChoices = "gui.manual.galleryChoices";
    public const string GalleryForm = "gui.manual.galleryForm";
    public const string GallerySwitch = "gui.manual.gallerySwitch";
    public const string GalleryCard = "gui.manual.galleryCard";
    public const string GalleryQuestion = "gui.manual.galleryQuestion";
    /// <summary>The sign before the part of a number smaller than one.</summary>
    public const string DecimalSign = "gui.manual.decimalSign";

    /// <summary>What a program sees while the fault is on.</summary>
    /// <param name="fault">The name of the fault.</param>
    public static string EffectOf(string fault) => "gui.manual.effectOf." + fault;

    /// <summary>What to type into the field of a setting.</summary>
    /// <param name="setting">The name of the setting.</param>
    public static string HintOf(string setting) => setting switch
    {
        FaultSettings.DelayMs => DelayHint,
        FaultSettings.FreeBytes => FreeBytesHint,
        FaultSettings.OneIn => OneInHint,
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "A setting without a hint."),
    };

    /// <summary>Adds the English sentences to a table.</summary>
    internal static Dictionary<string, string> InEnglish(Dictionary<string, string> table) => SessionStrings.Added(table, English);

    /// <summary>Adds the Polish sentences to a table.</summary>
    internal static Dictionary<string, string> InPolish(Dictionary<string, string> table) => SessionStrings.Added(table, Polish);
}
