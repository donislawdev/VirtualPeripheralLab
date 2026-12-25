using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

using Vpl.Core.Verdicts;

namespace Vpl.Cli;

/// <summary>
/// The single place where a translation key becomes text a person reads.
/// </summary>
/// <remarks>
/// User facing text is never a literal anywhere else. The core emits keys and
/// data, and only this class turns them into sentences, so there is exactly one
/// place to look when the wording is wrong and exactly one place to translate.
///
/// The command line is English only, so this file is currently the whole catalogue
/// rather than the English half of one. The full mechanism - translation files with
/// an identical set of keys, and a guard against literals - arrives with the first
/// interface screen, which is where a second language first exists.
///
/// Exit code NAMES are deliberately absent from this catalogue. A name like
/// FAULT_NOT_INJECTED is an identifier other people's pipelines match on, not prose,
/// so it is derived from the enum rather than written here - the same reason fault
/// names stay English in a translated interface.
/// </remarks>
internal static class Messages
{
    // 🔴 THE KEYS A USE CASE SPEAKS ARE NOT DECLARED HERE SINCE A4a. They live in
    // ApplicationMessageKeys beside the use cases that say them, and in the core beside the
    // decisions that produce them (verdict reasons, proof narration, timeline refusals). This
    // file declares only what the command line alone says - the consent screen, usage and
    // help, and what reading a scenario file prints - and holds the English sentence for
    // every key, wherever it is declared.

    /// <summary>The launch profile flag was given with nothing after it.</summary>
    public const string LaunchProfilePathMissing = "error.launch.profilePathMissing";

    /// <summary>The JUnit flag was given with nothing after it.</summary>
    public const string JUnitPathMissing = "error.junit.pathMissing";

    /// <summary>The JUnit path names the scenario or the launch profile, which would be overwritten.</summary>
    public const string JUnitPathIsAnInput = "error.junit.pathIsAnInput";

    /// <summary>The JUnit report could not be written where it was asked for.</summary>
    public const string JUnitNotWritten = "error.junit.notWritten";

    /// <summary>The JUnit report was written, and where.</summary>
    public const string JUnitWritten = "junit.written";

    /// <summary>An option that takes a value was given twice.</summary>
    public const string UsageRepeatedOption = "usage.repeatedOption";

    /// <summary>Header above the parts of the command, each shown in three forms.</summary>
    public const string LaunchCommandHeading = "launch.commandHeading";

    /// <summary>Heading over the program's three forms.</summary>
    public const string LaunchCommandProgram = "launch.commandProgram";

    /// <summary>Heading over one argument. Takes its number and the count.</summary>
    public const string LaunchCommandArgument = "launch.commandArgument";

    /// <summary>Heading over an argument that is empty. Takes its number and the count.</summary>
    public const string LaunchCommandArgumentEmpty = "launch.commandArgumentEmpty";

    /// <summary>Said in place of the arguments when the profile gives none.</summary>
    public const string LaunchCommandNoArguments = "launch.commandNoArguments";

    /// <summary>Heading over the working directory's three forms.</summary>
    public const string LaunchCommandWorkingDirectory = "launch.commandWorkingDirectory";

    /// <summary>Said in place of the working directory when the profile names none.</summary>
    public const string LaunchCommandNoWorkingDirectory = "launch.commandNoWorkingDirectory";

    /// <summary>Heading above the folder the device will be mounted in - ADR-64.</summary>
    public const string LaunchCommandMountPath = "launch.commandMountPath";

    /// <summary>One part of the command as it reads, with control characters made visible.</summary>
    public const string LaunchCommandSource = "launch.commandSource";

    /// <summary>One part of the command with its control characters spelled out.</summary>
    public const string LaunchCommandRevealed = "launch.commandRevealed";

    /// <summary>One part of the command as bytes, for settling arguments.</summary>
    public const string LaunchCommandBytes = "launch.commandBytes";

    /// <summary>The command carries characters that can rewrite what a terminal shows.</summary>
    public const string LaunchCommandLooksHostile = "launch.commandLooksHostile";

    /// <summary>The question a person is asked before their machine runs a program.</summary>
    /// <remarks>
    /// ⚠️ IT REPLACED "this version does not start applications" ON 2026-09-01, and the
    /// old sentence had to go rather than be left as a harmless leftover. It was true for
    /// exactly as long as nothing could be started, and a message that outlives its truth
    /// is worse than a missing one - a person reading it would believe no process was
    /// created while one was.
    /// </remarks>
    public const string LaunchConsentQuestion = "launch.consentQuestion";

    public const string UsageUnknownCommand = "usage.unknownCommand";
    public const string UsageMissingArgument = "usage.missingArgument";
    public const string UsageUnknownOption = "usage.unknownOption";
    public const string UsageTooManyArguments = "usage.tooManyArguments";
    public const string ScenarioFileNotFound = "error.scenario.fileNotFound";
    public const string ScenarioFileUnreadable = "error.scenario.fileUnreadable";
    public const string ScenarioNotParseable = "error.scenario.notParseable";
    public const string ScenarioKeyNotSupported = "error.scenario.keyNotSupported";
    public const string ScenarioHasSeveralDocuments = "error.scenario.severalDocuments";
    public const string ScenarioTooLarge = "error.intake.tooLarge";
    public const string ScenarioTooDeep = "error.intake.tooDeep";
    public const string ScenarioUsesAnchor = "error.intake.usesAnchor";
    public const string ScenarioUsesAlias = "error.intake.usesAlias";
    public const string ScenarioUsesTypeTag = "error.intake.usesTypeTag";
    public const string SchemaMissing = "error.schema.missing";
    public const string SchemaMissingButFormerSpellingPresent = "error.schema.formerSpelling";
    public const string SchemaNotAWholeNumber = "error.schema.notAWholeNumber";
    public const string SchemaNotPositive = "error.schema.notPositive";
    public const string SchemaTooNew = "error.schema.tooNew";
    public const string CommandFieldNotAllowed = "error.scenario.commandFieldNotAllowed";
    public const string UnresolvedIdentity = "error.target.unresolvedIdentity";
    public const string NotCreatedByThisRun = "error.target.notCreatedByThisRun";

    public const string HelpSummary = "help.summary";
    public const string HelpUsageHeading = "help.usage.heading";
    public const string HelpUsageRun = "help.usage.run";
    public const string HelpUsageHelp = "help.usage.help";
    public const string HelpExitCodesHeading = "help.exitCodes.heading";
    public const string HelpUsageDevicePreview = "help.usage.devicePreview";
    public const string HelpUsageDeviceCreate = "help.usage.deviceCreate";
    public const string HelpUsageDeviceHold = "help.usage.deviceHold";

    /// <summary>The scenario handed to a manual session has faults, and they are left to the person.</summary>
    public const string TimelineLeftToThePerson = "session.timelineLeftToThePerson";

    public const string DeviceReportsFalseCapacity = "device.reportsFalseCapacity";

    /// <summary>
    /// The description key for one exit code. Built from the number rather than
    /// from the member name, because the number is the part other people's CI
    /// depends on and the part that must never be renamed.
    /// </summary>
    public static string ExitCodeDescription(ExitCode code) =>
        $"help.exitCode.{(int)code}";

    /// <summary>
    /// The description key for one command, built from the words that invoke it.
    /// </summary>
    /// <remarks>
    /// 🔴 Derived rather than written beside each command, and the reason is measured.
    /// Until 2026-08-22 every catalogue entry carried its key by hand, so two entries
    /// of the same shape could have their keys SWAPPED. Done on purpose that day, the
    /// help then told the reader that "vpl run" shows what a device will be without
    /// creating anything and that "vpl device preview" runs a scenario. All 110 tests
    /// stayed green. Nothing in the product or the suite had anything to compare.
    ///
    /// There is now nothing to swap. This is the same move the exit code table above
    /// makes for the same reason, one contract later.
    ///
    /// It also removes an equivalent mutation. Renaming the constant used to move the
    /// lookup and the table entry together, so the rename had no observable effect and
    /// proved nothing. With the lookup derived, a renamed constant moves one end only
    /// and the unrendered key shows up as its own name in brackets.
    /// </remarks>
    public static string CommandDescription(string[] words)
    {
        ArgumentNullException.ThrowIfNull(words);

        string camel = string.Concat(words.Select((word, index) =>
            index == 0 || word.Length == 0
                ? word
                : char.ToUpperInvariant(word[0]) + word[1..]));

        return $"help.usage.{camel}";
    }

    private static readonly Dictionary<string, string> English = SessionMessages.AddedTo(new(StringComparer.Ordinal)
    {
        // 🔴 THE SECOND HALF OF THIS SENTENCE STOPPED BEING TRUE ON 2026-09-05 AND WAS
        // REWRITTEN RATHER THAN LEFT. It said "so no rule could be judged", which was
        // exact while nothing judged anything. Now every rule reports, and most of them
        // report that they had nothing to judge - which is a different statement and a
        // healthier one. Leaving the old wording would have made the tool understate
        // what it now does, in the one sentence a person reads first.
        [ApplicationMessageKeys.ScenarioProvedNothing] =
            "This run proved nothing. No fault reached the device, so no rule had anything "
            + "to judge. Every rule's verdict is in the report.",
        [ApplicationMessageKeys.ScenarioAsksForNoFault] =
            "This scenario asks for no fault, so none was injected. Every rule's verdict is in "
            + "the report.",

        // ⚠️ A WARNING RATHER THAN A REFUSAL. Raising a soft rule is the user's call -
        // D5 puts the consequence axis in their hands - but the catalogue asks the tool
        // to say something, because soft rules treated as hard produce the avalanche
        // acceptance criterion 7 exists to prevent.
        [ApplicationMessageKeys.SoftRuleRaisedToAssertion] =
            "Rule '{0}' is a soft rule and this scenario raised it to a hard assertion. "
            + "Soft rules describe behaviour that is sometimes correct, so expect it to "
            + "fail on applications that are doing nothing wrong.",

        [ApplicationMessageKeys.UnknownRule] =
            "There is no verdict rule called '{0}', and no name in the catalogue is close "
            + "enough to suggest one.",

        [ApplicationMessageKeys.UnknownRuleWithSuggestion] =
            "There is no verdict rule called '{0}'. The nearest one is '{1}'.",

        [ApplicationMessageKeys.AssertionEntryIsNotARuleName] =
            "Entry {0} under 'assertions' is not a rule name. Write each rule as one name "
            + "after a dash, one per line.",

        [ApplicationMessageKeys.RuleCouldNotBeJudged] =
            "Rule '{0}' could not be judged: {1}",

        [ApplicationMessageKeys.RuleBroken] =
            "Rule '{0}' was broken: {1}",

        [ApplicationMessageKeys.RuleKept] =
            "Rule '{0}' was kept: {1}",

        [ApplicationMessageKeys.RuleHadNothingToJudge] =
            "Rule '{0}' had nothing to judge: {1}",

        // The reason keys the core emits. One sentence each rather than one general
        // apology, because they send the reader to different places: a future release,
        // an open question of ours, or a read that never happened.
        [VerdictReasons.NoFeedingFault] =
            "no fault feeding this rule was injected.",

        [VerdictReasons.ThresholdNotMeasured] =
            "the threshold it needs has not been measured yet, so judging it would mean "
            + "picking a number out of the air. A threshold set too low produces false "
            + "alarms, and false alarms teach people to ignore true ones.",

        [VerdictReasons.NoInterfaceObservation] =
            "this version cannot watch the windows of the application under test, so it "
            + "cannot tell whether anything was shown to a person.",

        [VerdictReasons.ApplicationDidNotFinish] =
            "the application was stopped or ended with an error code, so it did not say its "
            + "work was saved.",

        [VerdictReasons.ApplicationWroteNothing] =
            "the application left no file on the device for this rule to look at. A rule about a "
            + "fault looks only at files written while that fault was on.",

        [VerdictReasons.MonitorMissedEvents] =
            "the monitor did not see everything the application did, so judging this rule would "
            + "rest on an incomplete record. The report says why, under 'monitor'.",

        [VerdictReasons.CompletedWithoutFlush] =
            "the application ended normally without asking for everything it wrote to be "
            + "flushed to the device. A device pulled out right after such a save can lose that "
            + "data. Not flushed - files: {0}, bytes: {1}, largest first: {2}.",

        [VerdictReasons.EverythingFlushed] =
            "the application flushed everything it wrote to the device while the fault was on.",

        [VerdictReasons.FlushedWithoutBeingAsked] =
            "the application left data it had not flushed, but Windows flushed the device on "
            + "its own, so the data may be safe. Flushes the device received: {0}, asked for "
            + "by the application: {1}. This is usual with NTFS, and with a fixed device that "
            + "Windows is encrypting. To have this rule judged, use 'fileSystem: exFAT' or FAT32 "
            + "and 'removable: true' in the scenario.",

        [VerdictReasons.ApplicationStillRunning] =
            "a program started by the application was still running when the run ended, and "
            + "it could still have gone on with its files.",

        [VerdictReasons.WriterUnknown] =
            "it is not known which program wrote the data. Windows does not say it for a file "
            + "mapped into memory or opened under a second name.",

        [VerdictReasons.MediumNotChecked] =
            "the files on the device were not checked after the run, or not in full. "
            + "If the application ran on a device, the report says why, under 'medium'.",

        [VerdictReasons.MediumMatchesWhatWasWritten] =
            "every file the application left on the device is still there, whole, after the "
            + "device is unplugged and plugged in again.",

        [VerdictReasons.MediumDiffersFromWhatWasWritten] =
            "the application ended normally, but files it wrote did not survive unplugging the "
            + "device and plugging it in again, and nothing had told the application so. Files "
            + "that are gone: {0}, there in another version: {1}, damaged: {2}. Names: {3}.",

        [VerdictReasons.ApplicationWasTold] =
            "files the application wrote did not survive, but it got an error while working on "
            + "each of them, so it had a chance to react. Files: {0}. Names: {1}.",

        // Why each timeline step could not run. Separate sentences rather than one
        // "unsupported", because they send the reader to different places: a wrong
        // name is a typo, a modifier is a feature that has not arrived, and a trigger
        // is a whole subsystem that does not exist yet.
        [TimelineRefusalKeys.FaultNotSupported] =
            "  step {0}: this version cannot inject '{1}' yet.",
        [TimelineRefusalKeys.TriggerNotSupported] =
            "  step {0}: only 'start: true' and 'bytesWritten: <number>' are understood "
            + "so far, and this step waits for something else.",
        [TimelineRefusalKeys.ThresholdIsNotAWholeNumber] =
            "  step {0}: 'bytesWritten' is not a whole number of bytes.",
        [TimelineRefusalKeys.ThresholdOutOfRange] =
            "  step {0}: 'bytesWritten' has to be greater than zero. A device that has "
            + "accepted no bytes has already reached zero, which is what 'start: true' "
            + "says - and one meaning needs one spelling.",
        [TimelineRefusalKeys.TriggerDoesNotAdvance] =
            "  step {0}: fires no later than a step written before it. 'bytesWritten' counts "
            + "from the beginning of the run, not from the previous step, so this one "
            + "would already be due when the earlier one arrives and would replace it "
            + "without ever having been the device's state.",
        [TimelineRefusalKeys.StepAfterScheduleEnd] =
            "  step {0}: comes after 'write-protect', 'no-space' or 'abrupt-disconnect', and "
            + "nothing can follow any of them in this version. Under 'write-protect' the medium "
            + "accepts no bytes, under 'no-space' only the file system's own, and after "
            + "'abrupt-disconnect' there is no device, so the byte count this step waits for "
            + "cannot be relied on. Put this step before that fault or remove it.",
        [TimelineRefusalKeys.FaultNeedsAFileSystem] =
            "  step {0}: '{1}' fills the device's volume, and this device will have none. "
            + "Set 'device.fileSystem' to a file system other than RAW, for example exFAT.",
        [TimelineRefusalKeys.FreeBytesIsNotAWholeNumber] =
            "  step {0}: 'freeBytes' is not a whole number of bytes.",
        [TimelineRefusalKeys.FreeBytesOutOfRange] =
            "  step {0}: 'freeBytes' must be from 0 up to the device's 'sizeBytes'. A volume "
            + "cannot have more free space than the device behind it.",
        [TimelineRefusalKeys.ModifierNotSupported] =
            "  step {0}: this version applies one modifier, 'frequency'. The others "
            + "change which operations a fault touches, so running the step without "
            + "them would be a different experiment under the name you wrote.",
        [TimelineRefusalKeys.ModifiersAreNotAMapping] =
            "  step {0}: 'modifiers' has to be a block of named modifiers.",
        [TimelineRefusalKeys.FrequencyNotApplicable] =
            "  step {0}: a frequency cannot be applied to '{1}'. This version thins out "
            + "the faults it decides per operation, and that one is either a state the "
            + "medium is in or an effect it applies to a whole range - neither has "
            + "operations to count.",
        [TimelineRefusalKeys.FrequencyIsNotAMapping] =
            "  step {0}: 'frequency' has to be a block, as in 'frequency: {{ oneIn: 5 }}'.",
        [TimelineRefusalKeys.FrequencyNotSupported] =
            "  step {0}: this version reads one shape of frequency, 'oneIn'.",
        [TimelineRefusalKeys.OneInIsNotAWholeNumber] =
            "  step {0}: 'oneIn' has to be a whole number of operations.",
        [TimelineRefusalKeys.OneInOutOfRange] =
            "  step {0}: 'oneIn' has to be at least 2. One in one is what a step without "
            + "the modifier already means, and a fault has to strike something.",
        [TimelineRefusalKeys.ParametersNotSupported] =
            "  step {0}: '{1}' takes no parameters, so a 'with' block here would be "
            + "silently dropped.",
        [TimelineRefusalKeys.ParametersAreNotAMapping] =
            "  step {0}: 'with' is not a mapping of parameter names to values.",
        [TimelineRefusalKeys.ParameterNotSupported] =
            "  step {0}: 'with' carries a parameter '{1}' does not take here. Honouring "
            + "the ones understood and dropping the rest would run a different "
            + "experiment under the same name.",
        [TimelineRefusalKeys.LatencyNeedsDelay] =
            "  step {0}: '{1}' needs 'with: {{ delayMs: <number> }}'. There is no "
            + "default, because any delay chosen here would be this tool deciding how "
            + "large your experiment is.",
        [TimelineRefusalKeys.DelayIsNotAWholeNumber] =
            "  step {0}: 'delayMs' is not a whole number of milliseconds.",
        // 🔴 THE BOUNDS COME IN AS ARGUMENTS, NEVER TYPED INTO THE SENTENCE. A number
        // written here would be a second copy of FaultLimits, and the two would agree
        // right up until somebody raised the constant after one more measurement - at
        // which point the tool would refuse a value while telling the reader it was
        // allowed. Every refusal on this path is rendered with the same argument list,
        // and the ones that do not name a bound simply ignore it.
        [TimelineRefusalKeys.DelayOutOfRange] =
            "  step {0}: 'delayMs' is outside the range this tool has MEASURED, which is "
            + "{2} to {3}. The ceiling is the largest delay proven to keep the device "
            + "alive, not the largest the mechanism can take.",
        [TimelineRefusalKeys.ClearNotSupported] =
            "  step {0}: lifting a fault is not implemented, so a cleared fault would "
            + "stay on.",
        [TimelineRefusalKeys.StepAppliesNothing] =
            "  step {0}: names no fault to apply.",
        [TimelineRefusalKeys.ApplyIsNotASingleValue] =
            "  step {0}: 'apply' is written as a list or a block. A step applies one fault, "
            + "named on the same line.",
        [TimelineRefusalKeys.StepIsNotAMapping] =
            "  step {0}: is not a mapping, so it carries neither a trigger nor an "
            + "action.",
        // 🔴 THE OPENING CLAUSE USED TO SAY "Nothing on the timeline can run as written"
        // AND THAT BECAME A LIE ON 2026-09-07, silently, in a run that reported success.
        // It was true while a refused step meant the whole timeline was out of reach.
        // Delivering the bytesWritten trigger made the signature preset's first step
        // carriable while two others were not, and the sentence went on claiming nothing
        // could run. Found by READING the prose of a run, not by a test - the same way
        // OBS-52 was found, one slice earlier, in the same file.
        //
        // ⚠️ THE REPAIR IS NOT A SECOND SENTENCE BEHIND A CONDITION. A branch reading
        // "all refused" against "some refused" is a two valued split, and this project has
        // now measured twice that such a split keeps answering with the wrong half once a
        // third case appears. The numbers already say which situation it is, so the
        // sentence states the count and claims nothing beyond it.
        [ApplicationMessageKeys.TimelineStepsRefused] =
            "{0} of {1} timeline steps cannot run as written, each for a named reason:",
        // 🔴 NAMES WHERE THE STEP WOULD FIRE, NOT ONLY THAT IT DID NOT. A reader told
        // "cannot be proven here" and nothing else will go looking for a broken fault.
        // Nothing is broken: this command proves faults with a few kilobytes of its own
        // writes, and a threshold in megabytes is simply out of its reach.
        [ApplicationMessageKeys.FaultWaitsForAThresholdThisCommandCannotReach] =
            "'{0}' waits for a byte count this command will never reach - it proves faults "
            + "with a few kilobytes of its own writes. Run it under an application with "
            + "'vpl run --launch-profile', or change the step to 'on: {{ start: true }}'.",
        // Nothing is broken here either: the fault works, and this command simply does
        // not perform enough operations for one in N to be certain to land on any of them.
        [ApplicationMessageKeys.FaultStrikesTooRarelyForThisCommand] =
            "'{0}' is asked to strike one operation in several, and this command performs "
            + "only a handful of its own - so it could spare them all and report a working "
            + "fault as unproven. Run it under an application with "
            + "'vpl run --launch-profile', or drop the 'frequency' modifier.",
        [ApplicationMessageKeys.FaultCannotBeProvenHere] =
            "The fault was not injected: this device has no range that can be written "
            + "twice, so nothing here could show the fault taking effect. A device with "
            + "a file system has none - the volume covers it and raw writes are refused.",
        [ApplicationMessageKeys.FaultNeedsAProvenWritableRange] =
            "The fault was not injected: the write that had to succeed before it did "
            + "not, so this run has no address it knows to be writable. Proving a fault "
            + "means writing once, injecting, and writing again to the same place - "
            + "without the first write, a refusal afterwards would prove nothing, "
            + "because a device that never came up properly refuses writes too. Read "
            + "layoutCleared and layoutClearErrorCode in the report: the reason this run "
            + "stopped is there, and it is not the fault and not the medium.",
        [ApplicationMessageKeys.FaultHasNoWholeSectorToAlter] =
            "The fault was not injected: this device is smaller than one whole sector, "
            + "so there is no sector to alter and no offset a report could name. This is "
            + "a size that cannot carry the proof, not a fault that failed.",
        [ApplicationMessageKeys.LayoutClearFailed] =
            "The layout was not cleared, so nothing on this device could be written "
            + "twice and no fault could be proven. The system delivered error code {0} "
            + "for that write, and the report carries it as layoutClearErrorCode. A zero "
            + "there means the write never reached the system at all, so the reason is "
            + "this tool's own refusal named above rather than anything Windows said.",
        [ProofNarrationKeys.ArmedButNotProvoked] =
            "The fault '{0}' was armed and the device accepted a write anyway. This run "
            + "proved nothing: the injection did not reach the medium.",
        [ProofNarrationKeys.ProvenByRefusal] =
            "The fault '{0}' reached the device. The same write that succeeded before "
            + "the injection was refused after it, with error code {1}.",
        [ProofNarrationKeys.ArmedButNothingWasDelayed] =
            "The fault '{0}' was armed and the device served every operation without "
            + "waiting. This run proved nothing: the injection did not reach the medium.",
        [ProofNarrationKeys.ProvenByDelay] =
            "The fault '{0}' reached the device. It held {5} operations back before "
            + "serving them, and every one of them then succeeded with no error and with "
            + "the bytes intact - being late is the whole of what this fault does. The "
            + "count is reported rather than the time spent, because the same scenario "
            + "has to prove the same thing on a slower machine.",
        // 🔴 THREE SENTENCES FOR ONE SHAPE, where every other shape has two, because
        // this proof has two halves and the second can fail on its own. Borrowing "the
        // injection did not reach the medium" for a device that withheld bytes and then
        // kept them would send a person to the arming code for a flush that did not
        // commit - the mistake OBS-52 was, one shape later.
        [ProofNarrationKeys.ProvenByLoss] =
            "The fault '{0}' reached the device. Every write was acknowledged. This tool "
            + "wrote {4} bytes at offset {3} and flushed them, wrote {4} other bytes over "
            + "them without a flush, and made the device show what a pulled out one would: "
            + "{2} of the later bytes were gone and the flushed ones were back. Over the "
            + "run the device lost {6} bytes and kept {7} bytes on {8} flush requests, and "
            + "it never reported an error - an application that finishes without asking "
            + "for a flush loses what it wrote.",
        [ProofNarrationKeys.ArmedButNothingWithheld] =
            "The fault '{0}' was armed and every write reached the medium anyway. This "
            + "run proved nothing: the injection did not reach the device's write path.",
        [ProofNarrationKeys.ArmedButFlushDidNotCommit] =
            "The fault '{0}' was armed and the device lost {2} of the {4} bytes written "
            + "at offset {3} without a flush, as it should. The bytes written there before "
            + "them and flushed were lost too. That is a device that loses data whatever "
            + "the application does, which is not this fault. This run proved nothing "
            + "about the application.",
        [ProofNarrationKeys.ProvenBySpace] =
            "The fault '{0}' was armed: the device's volume has {9} bytes free, so a write "
            + "that needs more space than that is refused with error 112 (disk full).",
        [ProofNarrationKeys.ArmedButSpaceNotConfirmed] =
            "The fault '{0}' was armed, but the free space on the volume could not be "
            + "confirmed afterwards. This run proved nothing about the application.",
        [ProofNarrationKeys.ProvenByAbsence] =
            "The fault '{0}' was armed: the device was pulled out, and Windows no longer "
            + "shows its disk.",
        [ProofNarrationKeys.ArmedButStillThere] =
            "The fault '{0}' was armed, but Windows went on showing the device's disk. This run "
            + "proved nothing about the application.",
        [LaunchProfilePathMissing] =
            "The option '--launch-profile' needs a path after it, and the next word was "
            + "empty, was another option, or was not there at all. Nothing was read, and the "
            + "run did not quietly carry on as though no profile had been asked for. If "
            + "your path really does begin with two dashes, give it with a directory in "
            + "front of it.",
        [JUnitPathMissing] =
            "The option '--junit' needs a path after it, or '-' to write the JUnit report "
            + "to standard output in place of the JSON report. The next word was empty, was "
            + "another option, or was not there at all. Nothing was run.",
        [JUnitPathIsAnInput] =
            "The JUnit report would be written to {0}, which is a file this run reads. "
            + "Nothing was run, and the file is unchanged. Give the report a path of its own.",
        [JUnitNotWritten] =
            "The JUnit report could not be written to {0}: {1} The run itself finished, and "
            + "its JSON report below says what it proved, but this ends with the code for a "
            + "report that could not be written.",
        [JUnitWritten] =
            "The JUnit report was written to {0}.",
        [UsageRepeatedOption] =
            "The option {0} was given more than once. Nothing was run. Which of the values "
            + "was meant cannot be told from the line, so neither was picked.",
        [UsageUnknownOption] =
            "This command does not know the option {0}. Nothing was run. Options are not "
            + "shared between commands: one that another command accepts is still unknown "
            + "here, and being ignored quietly is how a run ends up doing something other "
            + "than what the line asked for.",
        [UsageTooManyArguments] =
            "This command takes {0} argument and was given more. Nothing was run. The "
            + "extra words were not options it knows either, so rather than picking one "
            + "and ignoring the rest it is refusing the line.",
        [ApplicationMessageKeys.LaunchProfileNotUsable] =
            "The launch profile at {0} could not be read, so nothing about starting an "
            + "application is known. A profile is a local file that belongs to you - it "
            + "never arrives inside a scenario, and this tool never looks for one on its "
            + "own.",
        [ApplicationMessageKeys.LaunchProfileIncomplete] =
            "The launch profile at {0} names no executable, so it could not start "
            + "anything. Arguments and a working directory are optional. The program is "
            + "not.",

        [ApplicationMessageKeys.LaunchProfileFieldOfTheWrongNodeKind] =
            "The launch profile at {0} writes '{1}' in a form this version does not read, so "
            + "nothing was started. executable and workingDirectory are one value each, and "
            + "arguments is one value or a list of single values.",

        // 🔴 THREE FORMS, AND THE THIRD IS NOT DECORATION. A value carrying a hidden
        // character that reverses writing direction scrambles the display of whatever
        // shows it - including the terminal reading this. Then the first two forms can
        // both be wrong at once and only the bytes settle it (rule 14 section 2.8).
        [ApplicationMessageKeys.LaunchProfileProgramNotInFull] =
            "The launch profile at {0} names the program as '{1}', so nothing was started. "
            + "executable has to be the full path to a .exe file, for example "
            + "C:\\Program Files\\App\\app.exe. Anything shorter is looked up by Windows in "
            + "places of its own choosing, never in the working directory, and a batch file "
            + "is read again by cmd.exe, which splits the arguments by rules of its own. To "
            + "run a batch file, name cmd.exe as the program and pass /c and the file as "
            + "arguments, so the screen shows who reads them.",
        [ApplicationMessageKeys.LaunchProfileMountPathNotAFolder] =
            "The launch profile at {0} names mountPath {1}, which is not a full path to a folder on a "
            + "lettered drive. Nothing was created and nothing was started. Write it like C:\\Tests\\AppData, "
            + "not a share, not a drive root and not a path relative to somewhere else.",
        [ApplicationMessageKeys.LaunchProfileWorkingDirectoryNotInFull] =
            "The launch profile at {0} names the working directory as '{1}', which is not a "
            + "full path, so nothing was started. Windows would take it from the directory "
            + "this tool was started from, which changes with every place it is run. Write "
            + "the full path, or leave the field out.",

        [LaunchCommandHeading] =
            "This is what the profile would start. Every part is shown on its own and in "
            + "three forms, because what you see and what would run have to be the same "
            + "thing:",
        [LaunchCommandProgram] =
            "  program",
        [LaunchCommandArgument] =
            "  argument {0} of {1}",
        [LaunchCommandArgumentEmpty] =
            "  argument {0} of {1}, empty - the program receives it as an empty value",
        [LaunchCommandNoArguments] =
            "  no arguments",
        [LaunchCommandWorkingDirectory] =
            "  working directory",
        [LaunchCommandNoWorkingDirectory] =
            "  working directory: not named, so the program starts in the directory this "
            + "tool was started from",
        [LaunchCommandMountPath] =
            "  folder the device will also appear in (created if missing, removed afterwards if this run created it)",
        [LaunchCommandSource] =
            "    as written : {0}",
        [LaunchCommandRevealed] =
            "    revealed   : {0}",
        [LaunchCommandBytes] =
            "    bytes      : {0}",
        [LaunchCommandLooksHostile] =
            "🔴 This command carries characters that can change what a terminal shows "
            + "without changing what runs. Compare the three forms of every part above "
            + "before trusting any of them, and treat the byte form as the one that settles "
            + "it.",
        [LaunchConsentQuestion] =
            "Start it? Answering anything other than yes refuses [y/N] ",
        [ApplicationMessageKeys.ScenarioValueLooksHostile] =
            "⚠ That field or value carries characters that can change what a terminal "
            + "shows without changing what the file says. Spelled out, they read: {0} and "
            + "{1}. The refusal above is the truth about the file - what it looked like may "
            + "not have been.",

        // 🔴 The sentence names the flag AND says where consent may come from, because
        // the obvious repair for somebody hitting this in a pipeline is to look for a
        // setting to put in a file - and a file is the one place this must never read it
        // from, since a downloaded artifact is a file too (D18, ADR-30).
        [ApplicationMessageKeys.LaunchRefusedNobodyToAsk] =
            "Nothing was started. Starting a program needs a person to agree to it, and "
            + "this session has nobody to ask - a redirected channel is what a pipeline "
            + "looks like from in here. Pass --allow-launch in the command to agree in "
            + "advance. Consent is never read from a file, including the profile itself.",
        [ApplicationMessageKeys.LaunchDeclined] =
            "Nothing was started. The answer was not a yes, and anything that is not a "
            + "yes is a no.",
        [ApplicationMessageKeys.DeviceHeldForApplication] =
            "The virtual device {0} exists and stays for exactly as long as the "
            + "application does. It is released when the application ends, however it "
            + "ends.",
        [ApplicationMessageKeys.DeviceHeldUntilPulledOut] =
            "The virtual device {0} exists. The scenario pulls it out while the application "
            + "runs, the way somebody pulls out a USB stick without ejecting it, so errors "
            + "after that moment are what this run is about.",
        [ApplicationMessageKeys.DeviceGoneBeforeApplication] =
            "The virtual device {0} was created and then pulled out, as the scenario asks from "
            + "the start. The application starts without it.",

        // 🔴 Said before the device exists and said, never refused: a program that writes to
        // the disk directly is a real target, and a program that saves files would otherwise
        // carry on somewhere else while the run reads as one that coped with every fault.
        [ApplicationMessageKeys.DeviceWithoutVolume] =
            "The device gets no file system, so it has no drive letter and no folder. A program "
            + "that saves files cannot find it and keeps saving somewhere else, so the run says "
            + "nothing about how it copes with the faults. Such a device suits only a program "
            + "that writes to the disk directly. For one that saves files, add fileSystem: exFAT "
            + "and driveLetter: auto to the scenario's device section.",
        [ApplicationMessageKeys.DeviceWithoutPath] =
            "The device gets a file system but no drive letter and no folder, so a program that "
            + "saves files cannot find it. Add driveLetter: auto to the scenario's device "
            + "section, or name a folder with mountPath in the launch profile.",
        // Said for every scenario, the ones that ask for no fault included, so they speak of
        // what reaches the device rather than of faults reaching it.
        [ApplicationMessageKeys.DeviceFoundAtLetter] =
            "The device is drive {0}:. Only what the application saves there reaches the device.",
        [ApplicationMessageKeys.DeviceFoundInFolder] =
            "The device is mounted in the folder {0}. Only what the application saves there "
            + "reaches the device.",
        [ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder] =
            "The device is drive {0}: and is also mounted in the folder {1}. Only what the "
            + "application saves in one of them reaches the device.",
        [ApplicationMessageKeys.DeviceFoundNowhere] =
            "A drive letter or a folder was asked for, and the device carries neither, so a "
            + "program that saves files cannot find it. The run goes on.",
        [ApplicationMessageKeys.DeviceNeverUsedByApplication] =
            "While the application ran, nothing reached this device - not a single read or "
            + "write. That is not a sign that the device or the scenario failed: the "
            + "application most likely saved its files somewhere else. Check which drive or "
            + "folder it was pointed at.",
        [ApplicationMessageKeys.DeviceUsedWhileApplicationRan] =
            "While the application ran, the device served {0} operations, refused {1} and its "
            + "medium accepted {2} bytes. Windows also reads and writes on the device by itself, "
            + "so these numbers alone do not show that the application used it.",
        [ApplicationMessageKeys.FaultTookEffectOnTheDevice] =
            "A fault took effect on the device: it refused, delayed, altered or withheld "
            + "operations it served, reported the medium read only, or was gone, as a step asked. "
            + "Those operations come from every program that used the device: the application "
            + "under test, the file system and Windows itself.",
        [ApplicationMessageKeys.LaunchStarting] =
            "Starting it now. Everything the application prints appears below, on this "
            + "channel - its own output never reaches the data channel, which carries "
            + "the report a pipeline reads.",

        // 🔴 Whose code this is has to be said out loud every time. A reader who takes it
        // for the tool's own result draws the opposite conclusion from the truth on
        // exactly the runs that matter: an application that fell over under an injected
        // fault may be the finding rather than a problem with this run.
        [ApplicationMessageKeys.LaunchApplicationEnded] =
            "The application ended with code {0}. That is the application's own code, "
            + "not this tool's - it is evidence about the program under test, and what "
            + "this run proved is reported separately below.",
        [LaunchMessageKeys.CouldNotStart] =
            "The application could not be started, so this run has nothing to say about "
            + "how it behaves. The profile itself was understood - what failed was "
            + "carrying it out, so the program is missing, unreachable, or not something "
            + "this machine can run.",
        [RunMessageKeys.ProgramsLeftRunning] =
            "Programs the application started are still running: {0}. The run ends with the "
            + "application and does not wait for them, so the device is released under them now, "
            + "and what they print from here on is not shown. If one of them is the program you "
            + "meant to test, name that program in the launch profile instead.",
        [RunMessageKeys.OutputStillHeld] =
            "The application ended, but something it started is still running and holds its "
            + "output. Windows did not say which program it is, so look for it in Task Manager. "
            + "The run ends with the application and does not wait for it, so the device is "
            + "released under it now, and what it prints from here on is not shown.",
        [RunMessageKeys.OutputNotRelayed] =
            "Some of the application's output could not be passed on, because writing it "
            + "failed: {0}",

        [ApplicationMessageKeys.FaultControlReadDisagrees] =
            "This run proved nothing about the fault '{0}'. The verifying read disagreed "
            + "with what had just been written, BEFORE anything was injected - so what "
            + "failed here is the instrument, not the device. The result is not "
            + "evaluable rather than negative.",
        [ProofNarrationKeys.ArmedButContentUnchanged] =
            "The fault '{0}' was armed and the device returned exactly the bytes that "
            + "were written. This run proved nothing: the injection did not reach the "
            + "medium.",
        [ProofNarrationKeys.ProvenByContent] =
            "The fault '{0}' reached the device. The same {4} bytes read back intact "
            + "before the injection came back with {2} of them different afterwards, at "
            + "offset {3}, and the device reported no error at all. The read bypassed "
            + "the system cache - through it the corruption would have been invisible.",
        [ApplicationMessageKeys.ScenarioAccepted] =
            "Scenario accepted.",
        [UsageUnknownCommand] =
            "Unknown command. Known commands: {0}. Run 'vpl --help' for the full list "
            + "and the exit codes.",
        [UsageMissingArgument] =
            "Missing or empty argument. Usage: {0}",
        [ScenarioFileNotFound] =
            "Scenario file not found: {0}",
        [ScenarioFileUnreadable] =
            "The scenario file is there and could not be read: {0}. Another program may have "
            + "it open, or this account may not be allowed to read it.",
        [ScenarioNotParseable] =
            "Scenario file is not valid YAML at line {1}, column {2}: {0}",
        [ScenarioHasSeveralDocuments] =
            "Scenario file holds more than one YAML document, and the second one starts at "
            + "line {1}, column {2}: {0}. A scenario is one document. Reading the first and "
            + "ignoring the rest would report a success for a file only half used, so it is "
            + "refused instead. Split it into separate files.",
        [ScenarioKeyNotSupported] =
            "Scenario file uses a key that is not a plain name, at line {1}, column {2}: {0}. "
            + "Every key in a scenario is a name. Rewrite the key as one.",

        // The five below all end in the same exit code and say five different things,
        // which is the split the command line rules ask for: a pipeline branches on
        // the group, a person needs to be told which limit they crossed. None of them
        // says the file is wrong - the tool is saying it will not read it.
        [ScenarioTooLarge] =
            "Scenario file is larger than this tool will read: {1} bytes, and the limit is {2}. "
            + "Refused before reading it. Split the scenario or shrink it: {0}",
        [ScenarioTooDeep] =
            "Scenario file nests deeper than this tool will walk, and the limit is {1} levels. "
            + "Refused before building anything from it: {0}",
        [ScenarioUsesAnchor] =
            "Scenario file uses a YAML anchor, which a scenario may not contain. Write the value "
            + "out in full instead: {0}",
        [ScenarioUsesAlias] =
            "Scenario file uses a YAML alias, which a scenario may not contain. An alias lets a "
            + "small file expand without limit, so it is refused before anything is built. Write "
            + "the value out in full instead: {0}",
        [ScenarioUsesTypeTag] =
            "Scenario file uses an explicit YAML type tag, which a scenario may not contain. The "
            + "tool builds only its own types, never the ones a file asks for. Remove the tag: {0}",
        // 🔴 THE VERSION SENTENCES SPLIT INTO FIVE, AND THE SPLIT IS THE POINT. Four of
        // them say "repair the file" and one says "this file is newer than this tool" -
        // the opposite finding, and the only one where nothing is wrong with the file.
        [SchemaMissing] =
            "Scenario file does not say which version of the scenario format it is written "
            + "in. Add '{1}: {2}' as the first line: {0}",

        // Named rather than merely refused, because this project's own shipped examples
        // taught the other spelling until 2026-09-08. A person who copied one of them is
        // looking at a field they believe they wrote.
        [SchemaMissingButFormerSpellingPresent] =
            "Scenario file says '{3}', and the field is called '{1}'. Rename it and keep the "
            + "value, for example '{1}: {2}'. The tool never read this field before, which is "
            + "why the two spellings could disagree for as long as they did: {0}",
        [SchemaNotAWholeNumber] =
            "Scenario file declares '{1}: {3}', which is not a whole number. The version is a "
            + "count, not a name: {0}",
        [SchemaNotPositive] =
            "Scenario file declares '{1}: {3}'. Versions start at 1: {0}",
        [SchemaTooNew] =
            "Scenario file is written in version {3} of the scenario format and this tool "
            + "understands version {2}. Nothing was read from it: a newer version may give an "
            + "existing field a new meaning, so anything shown from it would look right and "
            + "describe something else. Upgrade the tool, or run the file with the version "
            + "that wrote it: {0}",
        [MetaRefusalKeys.SectionMissing] =
            "Scenario file has no 'meta' block. It carries the scenario's name, the real "
            + "problem it reproduces, and the seed - all three required.",
        [MetaRefusalKeys.NameMissing] =
            "  meta: no 'name'. It is how the scenario is referred to everywhere else.",
        [MetaRefusalKeys.NameIsNotASingleValue] =
            "  meta: 'name' is written as a list or a block. It is one line of text.",
        [MetaRefusalKeys.DescriptionMissing] =
            "  meta: no 'description'. It answers 'what real problem does this reproduce', "
            + "which is what makes a scenario worth keeping once its author has moved on.",
        [MetaRefusalKeys.DescriptionIsNotASingleValue] =
            "  meta: 'description' is written as a list or a block. It is one piece of text.",

        // 🔴 ADR-60. A section of the wrong node kind used to be read as absent, which in
        // this format means something - no assertions raises nothing, no timeline asks for
        // no fault - so the file ran as something its author did not write.
        [SectionRefusalKeys.MetaIsNotABlock] =
            "Scenario file has a 'meta' section that is not a block of fields. Write name, "
            + "description and seed under it, one per line.",
        [SectionRefusalKeys.DeviceIsNotABlock] =
            "Scenario file has a 'device' section that is not a block of fields. Write each "
            + "device property under it, one per line.",
        [SectionRefusalKeys.TimelineIsNotAList] =
            "Scenario file has a 'timeline' that is not a list of steps. Write each step as "
            + "an entry starting with a dash, or write [] for a timeline with no steps.",
        [SectionRefusalKeys.AssertionsIsNotAList] =
            "Scenario file has an 'assertions' section that is not a list of rule names. "
            + "Write each rule as an entry starting with a dash, or write [] to raise none.",
        [MetaRefusalKeys.SeedMissing] =
            "  meta: no 'seed'. It is required even with nothing random in the scenario - an "
            + "optional seed means half a library has none, and then reproducibility is "
            + "conditional in a way nobody reading the file can see.",
        [MetaRefusalKeys.SeedIsNotAWholeNumber] =
            "  meta: 'seed' is not a whole number. Every random decision of a run is derived "
            + "from it, so it is a number rather than a name.",
        [CommandFieldNotAllowed] =
            "Field '{0}' is not allowed in a scenario. A scenario describes what to break, "
            + "never how to start a program. Remove the field.",
        [UnresolvedIdentity] =
            "The target could not be resolved, so it cannot be proven to belong to this run.",
        [NotCreatedByThisRun] =
            "The target is not a virtual device created by this run. Point at a device the tool created.",

        [HelpSummary] =
            "vpl - create virtual storage devices, inject controlled faults, and prove how an "
            + "application under test reacted.",
        [HelpUsageHeading] =
            "Usage:",
        [HelpUsageRun] =
            "Run a scenario and report what it proved. --junit also writes the run as a JUnit "
            + "XML test report, and --junit - sends it to standard output in place of the JSON "
            + "report.",
        [HelpUsageHelp] =
            "Show this help.",
        [HelpExitCodesHeading] =
            "Exit codes:",
        [HelpUsageDevicePreview] =
            "Show what the device will be, creating nothing.",
        [HelpUsageDeviceCreate] =
            "Create the device, prove it exists, then release it again.",
        [HelpUsageDeviceHold] =
            "Create a device and keep it, switching faults on and off as you type.",

        [AdapterMessageKeys.ExecutorAlreadyHolds] =
            "This tool is already holding a device, so it did not create another one. Whatever it "
            + "holds has to be released first. Nothing was changed on the machine and the device "
            + "already held is untouched.",
        [AdapterMessageKeys.AdministratorRequired] =
            "Creating a device needs administrator rights, because starting the iSCSI initiator "
            + "service does. Without them Windows reports that the service does not exist, which "
            + "is not true - run the tool elevated.",
        [DeviceRefusalKeys.PropertiesMissingForCreation] =
            "The scenario does not say: {0}. A preview may leave these unspecified, but a device "
            + "has to be one thing or the other the moment it exists, so creating one needs them "
            + "stated. Add them to the scenario.",
        [AdapterMessageKeys.InitiatorServiceUnavailable] =
            "The iSCSI initiator service could not be started, so no device could be attached.",
        [AdapterMessageKeys.PortUnavailable] =
            "Port 3260 on 127.0.0.1 is already in use, so this run could not listen on it. "
            + "An interrupted run may still be holding it.",
        [ApplicationMessageKeys.RunLockHeldByAnotherRun] =
            "Another run of this tool is holding a device on this machine, so this one created "
            + "nothing. Wait until it has finished and released its device, then run again.",
        [ApplicationMessageKeys.RunLockUnavailable] =
            "The tool could not check whether another run is holding a device on this machine, "
            + "so it created nothing. What the system said follows.",
        [AdapterMessageKeys.DeviceNeverAppeared] =
            "The target was created and the initiator logged in, and no disk carrying this run's "
            + "serial number appeared. The device cannot be identified, so nothing was written to it.",
        [AdapterMessageKeys.CreationThrew] =
            "Creating the device ended with an error rather than an answer, so this run took "
            + "down what it had built. Anything still on this machine is named in its own "
            + "message, and the error itself follows.",
        [AdapterMessageKeys.CreationCleanupIncomplete] =
            "Taking the device down after that error did not finish, so the device may still "
            + "be attached to this machine.",
        [AdapterMessageKeys.DeviceNotHeld] =
            "That device is not held by this run.",
        // 🔴 THE REPAIR IS THE MEASURED ONE - OBS-107, 2026-12-08 on the test machine with a release
        // failed on purpose: restarting the iSCSI service left the session where it was, and logging
        // it out by its id removed it. A sentence promising the restart would send people the wrong way.
        [AdapterMessageKeys.DeviceStillAttached] =
            "The device was asked to go away and it is still attached: Windows most likely refused "
            + "to remove it because something still had its volume open. Its iSCSI session stays on "
            + "this machine until it is logged out - restarting the iSCSI service does not remove it. "
            + "The next run logs it out before it creates a device. To do it now, run "
            + "\"iscsicli SessionList\" as administrator, find the session whose target name starts "
            + "with iqn.2026-08.dev.vpl, and run \"iscsicli LogoutTarget\" with that session's id. "
            + "This run left something behind and is saying so rather than "
            + "reporting a clean exit.",
        [AdapterMessageKeys.ReleaseNotConfirmed] =
            "The disk is gone, but Windows did not answer whether its iSCSI session ended too, so "
            + "this run cannot say that the device was released. If a session was left behind, the "
            + "next run ends it before it creates a device.",
        [AdapterMessageKeys.WriteFailed] =
            "Writing to the device failed.",
        // 🔴 THE VERIFYING READ IS NOT THE APPLICATION'S READ, and this sentence has to
        // say so. It goes around the system cache on purpose - measured, ADR-2 - so a
        // person told only "the read failed" would go looking at their own file handles.
        [AdapterMessageKeys.ReadFailed] =
            "The verifying read of the device failed, so this run cannot say whether the "
            + "bytes on the medium are the ones that were written. It reads the device "
            + "directly rather than through the file system, which needs administrator "
            + "rights - the same as creating the device.",
        // The three below are three different repairs and were measured to be reachable
        // with no sentence at all until 2026-09-03. A person hitting any of them saw the
        // key in square brackets.
        [AdapterMessageKeys.FaultNotSupported] =
            "The scenario asks for a fault this version cannot inject yet. Your file is "
            + "not wrong - the tool is behind it. Nothing was injected and this run "
            + "proves nothing about the application.",
        [AdapterMessageKeys.NoDeviceToFault] =
            "A fault was asked for before any device existed to inject it into. Nothing "
            + "was injected. This is the tool getting its own order of work wrong, not "
            + "anything about the scenario.",
        [AdapterMessageKeys.FaultHasNowhereToBite] =
            "This version can inject that fault, and this device is too small to hold the "
            + "range it would touch, so there was nowhere for it to act. Nothing was "
            + "injected. A larger device in the scenario gives it somewhere to bite.",
        [AdapterMessageKeys.WriteBackCacheNotAllocatable] =
            "The scenario asks for unflushed-write-cache, which needs a write cache the "
            + "size of the device, and this machine could not give it that much memory. "
            + "Nothing was injected and this run proves nothing about the application. A "
            + "smaller device in the scenario, or a machine with more free memory, is the "
            + "repair.",
        [AdapterMessageKeys.FlushFailed] =
            "The flush request this run sent to the device failed, so the second half of "
            + "the proof - that a flush brings withheld bytes to the medium - could not be "
            + "taken. The first half stands on its own and is reported as it was measured.",
        [AdapterMessageKeys.MediumCouldNotBeProtected] =
            "Windows would not hold this device as read only, so write-protect is not "
            + "armed and this run proves nothing about the application. The device itself "
            + "now answers that it is protected, which is why the disk may look read only "
            + "while writes still go through.",
        [AdapterMessageKeys.VolumeToFillNotFound] =
            "The volume on this run's device could not be found, so no-space is not armed "
            + "and this run proves nothing about the application.",
        [AdapterMessageKeys.VolumeCouldNotBeFilled] =
            "The volume on this run's device could not be filled, so no-space is not armed "
            + "and this run proves nothing about the application. Either its free space could "
            + "not be read, a file named vpl-no-space.ballast was already in its root, or "
            + "another program kept changing the free space while this tool was taking it.",
        [AdapterMessageKeys.DiskStayedAfterTheDeviceWent] =
            "The device was pulled out, but Windows went on showing its disk. That is not what "
            + "happens to a real device, so abrupt-disconnect was not complete and this run proves "
            + "nothing about the application, which may still have met read and write errors. Run the "
            + "scenario again.",
        [AdapterMessageKeys.EarlierDeviceRemoved] =
            "An earlier run was interrupted and left its device on this machine. It was removed before "
            + "this device was created.",
        [AdapterMessageKeys.LeftoverDeviceFound] =
            "An earlier run was interrupted and left its device on this machine, and this run could "
            + "not confirm that it is gone. This run does not use that device, it creates its own.",
        [AdapterMessageKeys.InitiatorServiceLeftRunning] =
            "The iSCSI initiator service was started for this run and is left running. Stopping "
            + "it again would disconnect any other storage attached through it on this machine, "
            + "so it is left alone and reported instead.",
        [AdapterMessageKeys.MediumLeftProtected] =
            "This run could not take the read only attribute back off its own disk, and that "
            + "outlasts the run. Windows remembers the attribute against a key built from the "
            + "device's vendor and product names, which never change, so EVERY device this tool "
            + "creates from now on will come up read only and no fault will be provable on this "
            + "machine. Clearing it needs the attribute set back to zero for the device instance "
            + "under Enum\\SCSI in the registry, or a disk of ours attached and set writable "
            + "again. Nothing else this run left behind has that reach.",
        [AdapterMessageKeys.TargetEntryRemains] =
            "The target entry stays in the initiator's list until the iSCSI service restarts. "
            + "Removing the portal does not remove it and this tool will not restart a service "
            + "other people on this machine share.",
        [ApplicationMessageKeys.DeviceCreatedAndReleased] =
            "The device was created, proven and released again. This version does not keep it "
            + "attached - a scenario run will.",
        [ApplicationMessageKeys.DeviceReleasedAfterApplication] =
            "The virtual device was released after the application ended.",
        [ApplicationMessageKeys.DeviceReleasedWithoutApplication] =
            "The virtual device was released. The application under test never ran on it.",
        [ApplicationMessageKeys.DeviceReleasedAfterFailure] =
            "The device was released before the run ended.",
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
            "The device was then read again, the way a person would find it after unplugging it "
            + "and plugging it in. Files that are not as they were when the application ended: {0}.",
        [ApplicationMessageKeys.MediumFileLine] = "  {0}",
        [ApplicationMessageKeys.MediumFileMissing] = "{0} is not there any more.",
        [ApplicationMessageKeys.MediumFileOtherVersion] =
            "{0} is there in another version, usually the one from before it was saved.",
        [ApplicationMessageKeys.MediumFileDamaged] =
            "{0} is there, but part of its content is lost, starting at byte {1}.",
        [ApplicationMessageKeys.MediumFileCameBack] =
            "{0} is there again, although it had been deleted or renamed.",
        [ApplicationMessageKeys.MediumWhole] =
            "The device was then read again, the way a person would find it after unplugging it "
            + "and plugging it in. Every file is as it was when the application ended.",
        [ApplicationMessageKeys.MediumPartlyChecked] =
            "Not every file on the device could be checked ({0}), so more of them may be lost.",
        [ApplicationMessageKeys.MediumNoneMissing] =
            "The scenario had pulled the device out, so it was plugged in again to look for the "
            + "application's files. None of them is missing.",
        [ApplicationMessageKeys.MediumContentNotCompared] =
            "What the files hold was not compared ({0}). A file that was being written when the "
            + "device went away can be shorter than it should be, or empty.",
        [ApplicationMessageKeys.MediumNotChecked] =
            "The files on the device were not checked after the application ended ({0}), so this "
            + "run cannot say whether any of them is lost.",
        [ApplicationMessageKeys.MonitorNotStarted] =
            "The monitor that follows the application's own files did not start ({0}), so this run "
            + "cannot say which files on the device the application read or wrote. The device's own "
            + "numbers are unaffected.",

        // ----- interruption and unexpected failure (W11, ADR-57) ---------------
        //
        // 🔴 EACH SENTENCE SAYS WHAT HAPPENS TO THE DEVICE, because that is the one thing a
        // person pressing Ctrl+C needs to know before deciding whether to press it again or
        // close the window. The phase decides which sentence - the core chooses the key.
        [RunMessageKeys.InterruptedBeforeDevice] =
            "Interrupted. Nothing had been created, so there is nothing to release and no "
            + "report was written.",
        [RunMessageKeys.InterruptedWhileCreating] =
            "Interrupted while the device was being created. Creation is finished first and "
            + "the device is then released, because stopping halfway would leave it attached.",
        [RunMessageKeys.InterruptedWhileHolding] =
            "Interrupted. Ending the application under test, if one is running, and releasing "
            + "the device.",
        [RunMessageKeys.InterruptedWhileReleasing] =
            "The device is being released and the release goes on. Closing this window or "
            + "ending this process now would leave the device attached.",
        [RunMessageKeys.InterruptedAgain] =
            "Already stopping. The device is released before this run ends.",
        [RunMessageKeys.ApplicationEndedByInterruption] =
            "The application under test was ended because the run was interrupted. It ended "
            + "with code {0}. The interruption reached it first, so that code says nothing "
            + "about how it would have finished on its own.",
        [RunMessageKeys.ApplicationNotStartedByInterruption] =
            "The application under test was not started, because the run was interrupted "
            + "just before it.",
        [RunMessageKeys.ApplicationTreeNotEnded] =
            "The interruption may not have reached every program the application under test "
            + "started, so some of them may still be running. Check Task Manager and end any "
            + "that are left. Windows said: {0}",
        [RunMessageKeys.ApplicationEndedAroundInterruption] =
            "The run was interrupted while the application under test was running, and the "
            + "application ended before this tool could end it. The code it ended with may "
            + "have come from the interruption rather than from its own work.",
        [RunMessageKeys.ReleaseThrew] =
            "The release stopped with an error partway through, so the device may still be "
            + "attached. The error follows.",
        [RunMessageKeys.ConnectionRebuilt] =
            "While the device existed, a message arrived that this tool could not read. It closed the "
            + "connection between Windows and the device, and Windows had to connect again. The "
            + "application may have waited a few seconds for the device at that moment. That wait came "
            + "from this tool, not from the scenario.",
        [RunMessageKeys.SurpriseRemoval] =
            "Windows would not remove the device while {0} still had it open, so this run pulled "
            + "it out the way a cable is pulled. The device is gone. Windows may log the disk as "
            + "removed by surprise, and that came from this release, not from the application you "
            + "tested.",
        [RunMessageKeys.SurpriseRemovalHolderUnknown] =
            "Windows would not remove the device because some program still had it open, so this "
            + "run pulled it out the way a cable is pulled. The device is gone. Windows may log the "
            + "disk as removed by surprise, and that came from this release, not from the "
            + "application you tested.",
        [RunMessageKeys.UnexpectedFailure] =
            "The tool failed in a way it does not expect. This is a defect in the tool, so the "
            + "run ends with code 1 and no report. Please report it with the text that follows.",

        // ----- steps of the timeline (W14, ADR-59) -----------------------------
        //
        // 🔴 ONE SENTENCE PER STEP THAT DID NOT TAKE EFFECT, NAMING WHAT HAPPENED TO IT. Code 12
        // says some step did not work, and without these the reader would search a file that
        // may be correct for a mistake that is the application's or the machine's.
        [RunMessageKeys.ApplyOutsideTimeline] =
            "The scenario uses 'apply' outside the timeline ({0} in all). This version reads "
            + "faults only from timeline steps, so those were ignored, and they count as asked "
            + "for and not injected.",
        [RunMessageKeys.ApplicationNotStartedArmingFailed] =
            "The application was not started: the faults this scenario asks for could not be "
            + "armed, so running it would prove nothing about the application. The device is "
            + "released.",
        [RunMessageKeys.StepsTookEffect] =
            "{0} of the {1} faults this scenario asks for took effect on the device.",
        [RunMessageKeys.StepThresholdNotReached] =
            "  step {0} ('{1}'): never switched on. It waited for {2} bytes and the medium "
            + "accepted {3} in all.",
        [RunMessageKeys.StepSwitchNotCompleted] =
            "  step {0} ('{1}'): its threshold of {2} bytes was reached, but the switch did not "
            + "complete before the application ended.",
        [RunMessageKeys.StepReplacedBeforeAnyOperation] =
            "  step {0} ('{1}'): switched on at {2} bytes and was replaced by the next step "
            + "before the device served a single operation, so nothing met it.",
        [RunMessageKeys.StepNoEffect] =
            "  step {0} ('{1}'): switched on at {2} bytes, but nothing it could refuse, delay, "
            + "alter or withhold showed on the device while it held.",
        [RunMessageKeys.StepNotArmed] =
            "  step {0} ('{1}'): the device never received it, for the reason given above.",
        [RunMessageKeys.StepTookEffect] =
            "  step {0} ('{1}'): took effect - {2}.",
        [RunMessageKeys.StepEffectRefused] = "refused operations: {0}",
        [RunMessageKeys.StepEffectReadOnly] = "the system holds the medium read only",
        [RunMessageKeys.StepEffectAltered] = "altered bytes: {0}",
        [RunMessageKeys.StepEffectDelayed] = "delayed operations: {0}",
        [RunMessageKeys.StepEffectWithheld] =
            "bytes not kept: {0}, kept on request: {1}, flush requests: {2}",
        [RunMessageKeys.StepEffectFreeSpace] = "free bytes left: {0}",
        [RunMessageKeys.StepEffectGone] = "Windows no longer shows the device's disk",
        [RunMessageKeys.StepEffectUnnamed] = "no counter names what it did",
        [RunMessageKeys.StepEffectWithStrikes] = "{0}, strikes: {1} of {2} judged operations",
        [RunMessageKeys.VolumeWasAlreadyFuller] =
            "The device's volume had only {0} bytes free when 'no-space' was armed, fewer than "
            + "the {1} the scenario asked to leave. Nothing was filled, because the volume was "
            + "already as full as the scenario asked.",
        [ApplicationMessageKeys.DeviceSectionMissing] =
            "The scenario has no 'device' section, so there is no device to preview.",
        [ApplicationMessageKeys.DeviceFieldNotUnderstood] =
            "Field 'device.{0}' is not understood: '{1}'. Correct the scenario. "
            + "Leaving the field out is allowed - the preview then reports it as unspecified.",
        [DeviceReportsFalseCapacity] =
            "This device reports a capacity different from the one it has. Writes past the real "
            + "end will be accepted and lost.",

        ["help.exitCode.0"] =
            "The run succeeded and no assertion failed. Warnings also end here.",
        ["help.exitCode.1"] =
            "A tool failure that cannot be attributed anywhere else.",
        ["help.exitCode.2"] =
            "Bad invocation syntax or an unknown flag.",
        ["help.exitCode.3"] =
            "The scenario is malformed: bad syntax, unknown fault or rule name.",
        ["help.exitCode.4"] =
            "The scenario is well formed but cannot be carried out.",
        ["help.exitCode.5"] =
            "Writing a report failed, or the tool lacks access to its own files.",
        ["help.exitCode.6"] =
            "The file comes from a newer schema version than this binary understands.",
        ["help.exitCode.10"] =
            "A rule raised to an assertion was broken. This is the domain code.",
        ["help.exitCode.11"] =
            "At least one rule could not be judged. The report says why for each of them.",
        ["help.exitCode.12"] =
            "The fault could not be injected, so the run proved nothing.",
        ["help.exitCode.20"] =
            "The chosen target is not a virtual device created by this tool.",
        // Widened to match ADR-30 on 2026-09-03. The old wording named only a repro
        // file, which was the narrower of the two artifacts this code covers - a local
        // launch profile carries a command too, and refusing to start it ends here as
        // well. The meaning of the code never changed, only the wording lagged.
        ["help.exitCode.21"] =
            "Something would start a program, the session is non-interactive and no consent "
            + "was given. A launch profile and a repro file both reach this.",
        ["help.exitCode.22"] =
            "The input was refused before being read: over an explicit limit, or using a construct "
            + "a scenario may not contain.",
        ["help.exitCode.130"] =
            "Interrupted by the user.",
        ["help.exitCode.143"] =
            "Terminated by the operating system.",
        [AdapterMessageKeys.FileSystemNotCreated] =
            "The device was created and the file system was not. The scenario asked for one, "
            + "so the device is not what it describes, and the run ends rather than handing "
            + "back a device that would produce evidence about the wrong thing.",
        // 🔴 Five sentences for five different repairs. A single "the drive letter could
        // not be assigned" would be true of all of them and useful for none: taken,
        // not a letter, not allowed, and nothing to attach it to send a person to four
        // completely different places.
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
            "The drive letter the scenario asked for is already in use on this machine, "
            + "so the device was not created. Nothing was taken from whatever holds it. "
            + "Name a free letter, or ask for 'auto' and let the system choose.",
        [AdapterMessageKeys.DriveLetterNotValid] =
            "The storage layer refused that drive letter outright. The scenario format "
            + "accepts a single letter from A to Z, 'auto' or 'none'.",
        [AdapterMessageKeys.DriveLetterAccessDenied] =
            "This process may not assign drive letters. The tool needs administrator "
            + "rights for that, the same as for creating the device itself.",
        [AdapterMessageKeys.DriveLetterPartitionMissing] =
            "There was no partition to attach a drive letter to. The device was created "
            + "and something went wrong between laying out its partition and mounting it.",
        [AdapterMessageKeys.DriveLetterNotAssigned] =
            "The drive letter could not be assigned and the storage layer did not say "
            + "why. The device was released rather than handed back unreachable.",

        [ApplicationMessageKeys.DriveLetterStatusWas] =
            "The storage layer answered status {0} when asked for the drive letter. That "
            + "number is from the AddAccessPath table and can be looked up: 5 means the "
            + "request itself was malformed, 42002 that the letter is taken, 42007 that "
            + "it is not a letter, and 40001 that this process may not assign one.",

        [ApplicationMessageKeys.DriveLetterRemovalStatusWas] =
            "The storage layer answered status {0} when asked to take the drive letter away. "
            + "That number is from the RemoveAccessPath table, or from the common return codes "
            + "of the storage API one page away, and can be looked up there.",

        [AdapterMessageKeys.DriveLetterNotRemoved] =
            "Windows gave the device a drive letter of its own and it could not be taken away, "
            + "although the scenario asked for none. The device works and the fault evidence "
            + "stands. The report names the letter the device really carries.",

        [DeviceRefusalKeys.SizeBeyondWhatCanBeBacked] =
            "The value {1} given for '{0}' is larger than any device this tool can put "
            + "behind a scenario. A device is held in memory as one block, so the ceiling "
            + "is the largest block the runtime allows, which is 2147483591 bytes. Nothing "
            + "was created. This is refused while reading the file rather than while "
            + "building the device, so no service was started and no session was left to "
            + "clean up.",
        [DeviceRefusalKeys.SizeIsNotWholeSectors] =
            "The value {1} given for '{0}' is not a whole number of sectors for the sector "
            + "size this scenario asks for. A device is addressed in sectors, so the "
            + "remainder would simply not exist, and the device would be smaller than the "
            + "file says it is. Nothing was rounded and nothing was created: a scenario "
            + "that means something other than what it says is worse than one that is "
            + "refused.",
        [DeviceRefusalKeys.MountPathNotDelivered] =
            "The scenario names a folder to mount the device in, and a scenario cannot carry "
            + "one: the folder is a place on your machine, chosen for your application, so it "
            + "belongs in your launch profile as mountPath. Nothing was created. Remove the "
            + "field from the scenario and put the folder in the profile you pass with "
            + "--launch-profile.",
        [DeviceRefusalKeys.FieldIsNotASingleValue] =
            "Field 'device.{0}' is written as a list or a block, and it holds one value. "
            + "Correct the scenario. Leaving the field out is allowed - the preview then "
            + "reports it as unspecified.",

        [AdapterMessageKeys.FileSystemDiffers] =
            "The file system created is not the one the scenario named. FAT12 and FAT16 share "
            + "a single name in the formatting API and the width is chosen by volume size, so "
            + "asking for one can produce the other. The report carries what was really made.",

        [AdapterMessageKeys.LayoutNotAdopted] =
            "The system did not adopt the partition layout written to this device. The device "
            + "works and an injected fault is still valid evidence, because faults go in at "
            + "sector level and never through the partition table. The partitions are simply "
            + "not the ones described. The report carries the layout that was measured.",
        [AdapterMessageKeys.DeviceTooLargeForThisMachine] =
            "The device could not be built because this machine could not spare the memory "
            + "for it. A virtual device is held in memory, so its size is asked of the "
            + "machine rather than of a disk. The scenario is not wrong: a smaller device, "
            + "or the same one on a machine with more free memory, would have been built. "
            + "Nothing was created and nothing was left behind.",
    });

    /// <summary>
    /// Renders a key. An unknown key is reported as itself rather than silently
    /// swallowed, because a missing translation must be visible rather than blank.
    /// </summary>
    /// <summary>The sentence behind a key, with its placeholders filled in.</summary>
    /// <remarks>
    /// 🔴 FORMATTING IS NOT SKIPPED WHEN THERE ARE NO ARGUMENTS, and the shortcut that
    /// used to skip it was a quiet way to be wrong. A caller that forgot an argument got
    /// the sentence with "{0}" still in it, printed to a person as if that were the
    /// message. Going through the formatter every time means a caller that passes too
    /// many arguments is harmless - extras are ignored - and one that passes too few is
    /// caught below rather than silently displayed.
    ///
    /// ⚠️ A MISMATCH FALLS BACK TO THE RAW SENTENCE RATHER THAN ENDING THE RUN. The
    /// message layer is reached on failure paths, including the ones that clean a device
    /// up, and a renderer that throws would abandon the work still to be done for the
    /// sake of a sentence. The reader then sees the placeholder, which is the same thing
    /// the old shortcut showed - but now only when something really is inconsistent.
    ///
    /// What a sentence repeats is a path from a command line, a name from somebody's file or a
    /// message from Windows, and the sentence goes to a terminal, so all of it is made safe here.
    ///
    /// An unknown key comes back in brackets on purpose, so a missing sentence shows
    /// itself instead of coming back blank. That behaviour is not a guard, and the one
    /// that measures it is MessageCatalogueTests.
    /// </remarks>
    public static string Render(string key, params object[] arguments)
    {
        if (!English.TryGetValue(key, out string? text))
        {
            return $"[{key}]";
        }

        try
        {
            return string.Format(null, text, VerbatimDisplay.InASentence(arguments));
        }
        catch (FormatException)
        {
            return text;
        }
    }
}
