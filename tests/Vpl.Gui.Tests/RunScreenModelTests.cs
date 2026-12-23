using System.IO;
using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// What the run screen shows about a scenario it read and a run it finished, worked out without a window.
/// </summary>
public sealed class RunScreenModelTests
{
    private static string LibraryScenario =>
        Path.Combine(ViewScan.RepositoryRoot(), "scenarios", "dying-pendrive.yaml");

    private static string En(string key, params object[] arguments) => UiStrings.Render(key, "en", arguments);

    private static Verdict VerdictOf(string rule, VerdictStatus status, string reasonKey = "") =>
        new() { RuleName = rule, Status = status, ReasonKey = reasonKey };

    private static RunReport ReportWith(
        IReadOnlyList<Verdict>? verdicts = null,
        LaunchStep? launch = null,
        DeviceHold? hold = null,
        ExitCode code = ExitCode.NotEvaluable,
        IReadOnlyList<FaultStepEvidence>? steps = null) =>
        new(
            code,
            new RunOutcome
            {
                FaultsRequested = 3,
                FaultsInjected = 2,
                AssertionsFailed = 0,
                RulesFailed = 0,
                RulesBlocked = 0,
                RulesPassed = 0,
                RulesNotApplicable = 0,
            },
            launch ?? LaunchStep.Ran(0),
            hold ?? DeviceHold.None,
            steps ?? [],
            verdicts ?? [],
            null);

    private static FaultStepEvidence Step(int number, string fault, FaultKind kind, FaultCounters counters, FaultStepFinding finding) =>
        new(number, fault, kind, 1048576, finding == FaultStepFinding.TookEffect ? 1064960 : null, counters, finding);

    private static FaultCounters Counters(
        long served = 0, long refused = 0, long delayed = 0, long unflushed = 0, long candidates = 0, long strikes = 0) =>
        new(served, refused, 0, delayed, unflushed, 0, 0, candidates, strikes);

    // ----- reading the scenario -----------------------------------------------

    [Fact]
    public void AnEmptyRowIsNothingLoadedRatherThanAFailure()
    {
        RunScenarioOutcome outcome = RunScreenModel.ReadScenario("  ");

        Assert.Equal(UiStrings.NothingLoadedYet, outcome.StatusKey);
        Assert.False(outcome.CanRun);
    }

    [Fact]
    public void AMissingFileIsNamedAsMissing()
    {
        string absent = Path.Combine(Path.GetTempPath(), "vpl-no-such-run-scenario-7c2e1.yaml");

        RunScenarioOutcome outcome = RunScreenModel.ReadScenario(absent);

        Assert.Equal(UiStrings.ScenarioNotFound, outcome.StatusKey);
        Assert.False(outcome.CanRun);
    }

    [Fact]
    public void TheLibraryScenarioCanRunAndKeepsThePathItCameFrom()
    {
        RunScenarioOutcome outcome = RunScreenModel.ReadScenario(LibraryScenario);

        Assert.True(outcome.CanRun, $"The library scenario could not run: {outcome.StatusKey}");
        Assert.Equal(UiStrings.RunScenarioReady, outcome.StatusKey);
        Assert.Equal(LibraryScenario, outcome.Path);

        // The seed goes into the run, so the meta block has to come along with the document.
        Assert.NotNull(outcome.Meta);

        // The device section comes along too, for the summary's question about the device.
        Assert.Equal(VolumeReach.ByPath, outcome.Device?.VolumeReach);
    }

    /// <summary>
    /// A device section the run would refuse is not refused here - the run says why, in its order -
    /// and leaves the summary nothing to warn about.
    /// </summary>
    [Fact]
    public void ARefusedDeviceSectionStillRunsAndCarriesNoDevice()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-gui-run-bad-device-" + System.Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, "scenarioSchema: 1\nmeta:\n  name: n\n  description: d\n  seed: 1\ndevice:\n  sizeBytes: many\n");

        try
        {
            RunScenarioOutcome outcome = RunScreenModel.ReadScenario(path);

            Assert.True(outcome.CanRun);
            Assert.Null(outcome.Device);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// A version newer than this tool means the file is right and the tool is old - the opposite
    /// repair to a broken version line, so the two get different sentences (ADR-52).
    /// </summary>
    [Fact]
    public void ANewerFormatVersionIsNotCalledABrokenFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-gui-run-too-new-" + System.Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, "scenarioSchema: 999\nmeta:\n  name: n\n  description: d\n  seed: 1\n");

        try
        {
            Assert.Equal(UiStrings.ScenarioSchemaTooNew, RunScreenModel.ReadScenario(path).StatusKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AMissingMetaBlockHasASentenceOfItsOwn()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-gui-run-no-meta-" + System.Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, "scenarioSchema: 1\ndevice:\n  removable: true\n");

        try
        {
            Assert.Equal(UiStrings.ScenarioMetaRefused, RunScreenModel.ReadScenario(path).StatusKey);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ----- the result card ------------------------------------------------------

    [Fact]
    public void ARunWithNoReportShowsItsCodeAndOffersNothingToSave()
    {
        RunResultModel model = RunScreenModel.From(new RunResult(ExitCode.Config, null), launchRequested: true, "en");

        Assert.Equal(En(UiStrings.RunScenarioWrongHeadline), model.Headline);
        Assert.Equal([new RunFactRow(En(UiStrings.FactExitCode), "3")], model.Facts);
        Assert.Empty(model.Verdicts);
        Assert.False(model.CanSave);
    }

    /// <summary>🔴 What needs doing comes first: failed, then blocked, then passed, then not applicable.</summary>
    [Fact]
    public void VerdictsAreListedFailedFirstAndKeepTheCatalogueOrderWithinAStatus()
    {
        RunReport report = ReportWith(
        [
            VerdictOf("a-passed", VerdictStatus.Passed),
            VerdictOf("b-not-applicable", VerdictStatus.NotApplicable),
            VerdictOf("c-blocked", VerdictStatus.Blocked),
            VerdictOf("d-failed", VerdictStatus.Failed),
            VerdictOf("e-passed", VerdictStatus.Passed),
            VerdictOf("f-blocked", VerdictStatus.Blocked),
        ]);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), launchRequested: true, "en");

        Assert.Equal(
            ["d-failed", "c-blocked", "f-blocked", "a-passed", "e-passed", "b-not-applicable"],
            model.Verdicts.Select(row => row.RuleName));
        Assert.True(model.CanSave);
    }

    [Fact]
    public void AReasonWrittenForTheLogStandsAsASentenceOnTheCard()
    {
        RunReport report = ReportWith([VerdictOf("data-integrity", VerdictStatus.Blocked, VerdictReasons.MediumNotChecked)]);

        RunResultModel english = RunScreenModel.From(new RunResult(report.Code, report), true, "en");
        RunResultModel polish = RunScreenModel.From(new RunResult(report.Code, report), true, "pl");

        Assert.StartsWith("The files on the device were not checked", english.Verdicts.Single().Reason, System.StringComparison.Ordinal);
        Assert.StartsWith("Plików na urządzeniu nie sprawdzono", polish.Verdicts.Single().Reason, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A rule with nothing to judge says so by its status - its reason, the same for every such
    /// rule, would bury the lines that matter (measured on the test guest, 2026-11-25).
    /// </summary>
    [Fact]
    public void ARuleWithNothingToJudgeCarriesNoReasonOnTheCard()
    {
        RunReport report = ReportWith(
        [
            VerdictOf("data-integrity", VerdictStatus.Blocked, VerdictReasons.MediumNotChecked),
            VerdictOf("ignored-error", VerdictStatus.NotApplicable, VerdictReasons.NoFeedingFault),
        ]);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.NotEmpty(model.Verdicts[0].Reason);
        Assert.Equal(string.Empty, model.Verdicts[1].Reason);
    }

    /// <summary>
    /// A rule whose fault was injected and that still had nothing to judge does say why, because the
    /// reason is what to change - and a reason with numbers shows them, never a placeholder.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void AReasonOnTheCardIsFilledWithWhatWasMeasured(string culture)
    {
        RunReport report = ReportWith(
        [
            VerdictOf("unflushed-completion", VerdictStatus.Failed, VerdictReasons.CompletedWithoutFlush) with
            {
                Evidence = [new("filesLeftUnflushed", "2"), new("bytesLeftUnflushed", "8192"), new("largestFiles", "a.db, b.db")],
            },
            VerdictOf("ignored-error", VerdictStatus.NotApplicable, VerdictReasons.FlushedWithoutBeingAsked) with
            {
                Evidence = [new("deviceFlushRequests", "3"), new("flushesByApplication", "1")],
            },
        ]);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, culture);

        Assert.Contains("8192", model.Verdicts[0].Reason, StringComparison.Ordinal);
        Assert.Contains("a.db, b.db", model.Verdicts[0].Reason, StringComparison.Ordinal);
        Assert.Contains("3", model.Verdicts[1].Reason, StringComparison.Ordinal);
        Assert.All(model.Verdicts, row => Assert.DoesNotContain("{", row.Reason, StringComparison.Ordinal));
    }

    [Fact]
    public void TheFactsNameTheFaultsTheApplicationAndTheDevice()
    {
        DeviceHold hold = DeviceHold.None with { Created = true, DeviceId = "VPL0001", DriveLetter = 'E', Released = true };
        RunReport report = ReportWith(launch: LaunchStep.Ran(7), hold: hold);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.Equal(
        [
            new RunFactRow(En(UiStrings.FactExitCode), "11"),
            new RunFactRow(En(UiStrings.FactFaults), En(UiStrings.FactFaultsValue, 3, 2)),
            new RunFactRow(En(UiStrings.FactApplication), En(UiStrings.FactApplicationExited, 7)),
            new RunFactRow(En(UiStrings.FactDevice), En(UiStrings.FactDeviceValue, "VPL0001", 'E')),
        ],
        model.Facts);
    }

    /// <summary>
    /// What each step did and what the device did while the application ran stand where a person
    /// reads them: under the fault count and under the application.
    /// </summary>
    [Fact]
    public void TheCardSaysWhatEachStepDidAndWhatReachedTheDeviceWhileTheApplicationRan()
    {
        DeviceHold hold = DeviceHold.None with
        {
            Created = true,
            DeviceId = "VPL0001",
            DriveLetter = 'E',
            Released = true,
            ApplicationPeriod = new ApplicationPeriod(Counters(served: 7), 11776),
        };
        FaultStepEvidence[] steps =
        [
            Step(1, "latency", FaultKind.Latency, Counters(served: 6, delayed: 6), FaultStepFinding.TookEffect),
            Step(2, "write-error", FaultKind.WriteError, default, FaultStepFinding.ThresholdNotReached),
        ];
        RunReport report = ReportWith(launch: LaunchStep.Ran(0), hold: hold, steps: steps);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.Equal(
        [
            En(UiStrings.FactExitCode),
            En(UiStrings.FactFaults),
            En(UiStrings.FactFaultEffects),
            En(UiStrings.FactApplication),
            En(UiStrings.FactApplicationPeriod),
            En(UiStrings.FactDevice),
        ],
        model.Facts.Select(fact => fact.Field));

        Assert.Equal(
            En(UiStrings.FactFaultEffectLine, 1, "latency", En(RunMessageKeys.StepEffectDelayed, "6"))
            + Environment.NewLine
            + En(UiStrings.FactFaultEffectLine, 2, "write-error", En(UiStrings.FactFaultEffectNone)),
            model.Facts[2].Value);
        Assert.Equal(En(UiStrings.FactApplicationPeriodValue, "7", "0", "11776"), model.Facts[4].Value);
    }

    /// <summary>
    /// The application's period has three answers, and none of them is a zero standing in for another:
    /// no application, nothing reached the device, and numbers said with what they cannot show.
    /// </summary>
    [Fact]
    public void TheApplicationsPeriodIsNothingOnlyWhenNothingReachedTheDevice()
    {
        Assert.Null(RunFacts.ApplicationPeriod(null, "en"));
        Assert.Equal(
            En(UiStrings.FactApplicationPeriodNothing),
            RunFacts.ApplicationPeriod(new ApplicationPeriod(default, 0), "en"));

        // A refusal is a use - an application whose every write was turned away was there.
        Assert.Equal(
            En(UiStrings.FactApplicationPeriodValue, "0", "5", "0"),
            RunFacts.ApplicationPeriod(new ApplicationPeriod(Counters(refused: 5), 0), "en"));
    }

    private static MonitorEvidence Watched(
        MonitorCoverage coverage, ApplicationOnDevice onDevice, params MonitorCoverageReason[] reasons) =>
        new(coverage, reasons, 0, 0, null, null, [], [], 0, new OutsideDeviceActivity(0, 0, 0)) { OnDevice = onDevice };

    /// <summary>
    /// 🔴 ADR-62: the row about the application's own files has four answers, and none of them is a
    /// zero standing in for another - numbers, nothing, the least that happened, and unknown.
    /// </summary>
    [Fact]
    public void TheApplicationsFilesRowNeverSaysZeroesForSomethingItDidNotSee()
    {
        var wrote = new ApplicationOnDevice(4096, 512, 2, 1, 2);

        Assert.Null(RunFacts.ApplicationFiles(null, LaunchStep.Ran(0), "en"));
        Assert.Null(RunFacts.ApplicationFiles(Watched(MonitorCoverage.Complete, wrote), LaunchStep.NotRequested, "en"));

        Assert.Equal(
            En(UiStrings.FactApplicationFilesValue, "4096", "2", "512", "1"),
            RunFacts.ApplicationFiles(Watched(MonitorCoverage.Complete, wrote), LaunchStep.Ran(0), "en"));
        Assert.Equal(
            En(UiStrings.FactApplicationFilesNothing),
            RunFacts.ApplicationFiles(Watched(MonitorCoverage.Complete, ApplicationOnDevice.Nothing), LaunchStep.Ran(0), "en"));
        Assert.Equal(
            En(UiStrings.FactApplicationFilesIncomplete, En(UiStrings.FactApplicationFilesValue, "4096", "2", "512", "1"), "eventsLost"),
            RunFacts.ApplicationFiles(
                Watched(MonitorCoverage.Incomplete, wrote, MonitorCoverageReason.EventsLost), LaunchStep.Ran(0), "en"));

        // A file opened and nothing counted is numbers, never "nothing" - a file mapped into memory.
        Assert.Equal(
            En(UiStrings.FactApplicationFilesValue, "0", "0", "0", "0"),
            RunFacts.ApplicationFiles(
                Watched(MonitorCoverage.Complete, new ApplicationOnDevice(0, 0, 0, 0, 1)), LaunchStep.Ran(0), "en"));

        // Zeroes from a monitor that never saw the application are not "nothing".
        Assert.Equal(
            En(UiStrings.FactApplicationFilesUnknown, "rootNotSeen"),
            RunFacts.ApplicationFiles(
                Watched(MonitorCoverage.Incomplete, ApplicationOnDevice.Nothing, MonitorCoverageReason.RootNotSeen),
                LaunchStep.Ran(0),
                "en"));
        Assert.Equal(
            En(UiStrings.FactApplicationFilesUnknown, "accessDenied"),
            RunFacts.ApplicationFiles(
                Watched(MonitorCoverage.NotStarted, ApplicationOnDevice.Nothing, MonitorCoverageReason.AccessDenied),
                LaunchStep.Ran(0),
                "en"));
    }

    /// <summary>
    /// ADR-75: the row about the files after reconnecting has five answers - none at all when no application
    /// ran on the device, whole, changed with the names, part of them unchecked, and not checked.
    /// </summary>
    [Fact]
    public void TheRowAboutTheFilesAfterReconnectingNeverSaysWholeForSomethingItDidNotCheck()
    {
        var gone = new MediumFile("report.docx", MediumFileState.Missing, null, true, false);
        var damaged = new MediumFile("data.db", MediumFileState.Damaged, 65536, true, false);

        string changed = string.Join(
            Environment.NewLine,
            En(UiStrings.FactMediumChanged, "2"),
            En(ApplicationMessageKeys.MediumFileMissing, "report.docx"),
            En(ApplicationMessageKeys.MediumFileDamaged, "data.db", "65536"));

        Assert.Null(RunFacts.Medium(null, "en"));
        Assert.Equal(
            En(UiStrings.FactMediumWhole), RunFacts.Medium(new MediumEvidence(MediumCheck.NotNeeded, [], 0, []), "en"));
        Assert.Equal(
            En(UiStrings.FactMediumWhole), RunFacts.Medium(new MediumEvidence(MediumCheck.Complete, [], 512, []), "en"));
        Assert.Equal(
            changed, RunFacts.Medium(new MediumEvidence(MediumCheck.Complete, [], 512, [gone, damaged]), "en"));
        Assert.Equal(
            changed + Environment.NewLine + En(UiStrings.FactMediumPartly, "tooManyFiles"),
            RunFacts.Medium(
                new MediumEvidence(MediumCheck.Incomplete, [MediumCheckReason.TooManyFiles], 512, [gone, damaged]), "en"));

        // Nothing found by a check that did not see everything is not "every file".
        Assert.Equal(
            En(UiStrings.FactMediumPartly, "tooManyFiles"),
            RunFacts.Medium(new MediumEvidence(MediumCheck.Incomplete, [MediumCheckReason.TooManyFiles], 512, []), "en"));
        Assert.Equal(
            En(UiStrings.FactMediumNotChecked, "volumeDidNotComeBack"),
            RunFacts.Medium(
                new MediumEvidence(MediumCheck.NotMade, [MediumCheckReason.VolumeDidNotComeBack], 512, []), "en"));
    }

    /// <summary>After the device was pulled out the card says which files are gone, and that nobody read the others - ADR-76.</summary>
    [Fact]
    public void TheRowAboutTheFilesOfAPulledOutDeviceDoesNotCallThemWhole()
    {
        var gone = new MediumFile("report.docx", MediumFileState.Missing, null, true, false);
        string notCompared = En(UiStrings.FactMediumContentNotCompared, "pulledOut");

        Assert.Equal(
            string.Join(
                Environment.NewLine,
                En(UiStrings.FactMediumChanged, "1"),
                En(ApplicationMessageKeys.MediumFileMissing, "report.docx"),
                notCompared),
            RunFacts.Medium(new MediumEvidence(MediumCheck.Incomplete, [MediumCheckReason.PulledOut], 0, [gone]), "en"));
        Assert.Equal(
            En(UiStrings.FactMediumNoneMissing) + Environment.NewLine + notCompared,
            RunFacts.Medium(new MediumEvidence(MediumCheck.Incomplete, [MediumCheckReason.PulledOut], 0, []), "en"));
    }

    /// <summary>The card names a handful of files and gives the whole count - the report lists the rest.</summary>
    [Fact]
    public void ManyLostFilesDoNotBuryTheCard()
    {
        MediumFile[] files =
        [
            .. Enumerable.Range(0, 40).Select(index => new MediumFile($"file{index:D2}.txt", MediumFileState.Missing, null, true, false)),
        ];

        string fact = RunFacts.Medium(new MediumEvidence(MediumCheck.Complete, [], 512, files), "pl")!;

        Assert.Contains("40", fact, StringComparison.Ordinal);
        Assert.Contains("file04.txt", fact, StringComparison.Ordinal);
        Assert.DoesNotContain("file05.txt", fact, StringComparison.Ordinal);
        Assert.DoesNotContain("{", fact, StringComparison.Ordinal);
    }

    /// <summary>The monitor's row reads in Polish without a placeholder left in it.</summary>
    [Fact]
    public void TheApplicationsFilesRowIsAWholeSentenceInPolish()
    {
        string files = RunFacts.ApplicationFiles(
            Watched(MonitorCoverage.Incomplete, new ApplicationOnDevice(4096, 512, 2, 1, 2), MonitorCoverageReason.EventsLost),
            LaunchStep.Ran(0),
            "pl")!;

        Assert.DoesNotContain("{", files, StringComparison.Ordinal);
        Assert.Contains("4096", files, StringComparison.Ordinal);
        Assert.Contains("eventsLost", files, StringComparison.Ordinal);
        Assert.NotEqual(
            En(UiStrings.FactApplicationFilesIncomplete, En(UiStrings.FactApplicationFilesValue, "4096", "2", "512", "1"), "eventsLost"),
            files);
    }

    /// <summary>
    /// The line a step that took effect gets is the evidence its fault leaves: write-protect is the
    /// medium's state, a frequency modifier adds its pair. No device, no lines.
    /// </summary>
    [Fact]
    public void EachStepIsDescribedByTheEvidenceItsFaultLeaves()
    {
        DeviceHold hold = DeviceHold.None with { Created = true };
        FaultStepEvidence[] steps =
        [
            Step(1, "write-error", FaultKind.WriteError, Counters(served: 61, refused: 12, candidates: 61, strikes: 12), FaultStepFinding.TookEffect),
            Step(2, "write-protect", FaultKind.WriteProtect, default, FaultStepFinding.TookEffect),
            Step(3, "unflushed-write-cache", FaultKind.UnflushedWriteCache, Counters(unflushed: 7168), FaultStepFinding.TookEffect),
        ];

        string[] lines = RunFacts.FaultEffects(steps, hold, "en")!.Split(Environment.NewLine);

        Assert.Equal(
        [
            En(UiStrings.FactFaultEffectLine, 1, "write-error",
                En(RunMessageKeys.StepEffectWithStrikes, En(RunMessageKeys.StepEffectRefused, "12"), "12", "61")),
            En(UiStrings.FactFaultEffectLine, 2, "write-protect", En(RunMessageKeys.StepEffectReadOnly)),
            En(UiStrings.FactFaultEffectLine, 3, "unflushed-write-cache", En(RunMessageKeys.StepEffectWithheld, "7168", "0", "0")),
        ],
        lines);

        Assert.Null(RunFacts.FaultEffects(steps, DeviceHold.None, "en"));
    }

    /// <summary>Both new values read in Polish without a placeholder left in them.</summary>
    [Fact]
    public void TheNewValuesAreWholeSentencesInPolish()
    {
        DeviceHold hold = DeviceHold.None with { Created = true };
        FaultStepEvidence[] steps =
        [
            Step(1, "latency", FaultKind.Latency, Counters(delayed: 6), FaultStepFinding.TookEffect),
            Step(2, "write-error", FaultKind.WriteError, default, FaultStepFinding.NoEffect),
        ];

        string effects = RunFacts.FaultEffects(steps, hold, "pl")!;
        string period = RunFacts.ApplicationPeriod(new ApplicationPeriod(Counters(served: 7), 11776), "pl")!;

        foreach (string value in new[] { effects, period })
        {
            Assert.DoesNotContain("{", value, StringComparison.Ordinal);
            Assert.NotEqual(En(UiStrings.FactApplicationPeriodValue, "7", "0", "11776"), value);
        }

        Assert.Contains("6", effects, StringComparison.Ordinal);
        Assert.Contains("11776", period, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The one thing a run can leave on the machine is said on the card, not only in the log.
    /// </summary>
    [Fact]
    public void ADeviceThatWasNotFullyReleasedSaysSoOnTheCard()
    {
        DeviceHold hold = DeviceHold.None with { Created = true, DeviceId = "VPL0002", DriveLetter = 'F', Released = false };
        RunReport report = ReportWith(hold: hold, code: ExitCode.Runtime);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.Contains(new RunFactRow(En(UiStrings.FactDevice), En(UiStrings.FactDeviceNotReleased, "VPL0002")), model.Facts);
    }

    [Fact]
    public void ADeviceWithoutALetterIsNotGivenAnEmptyOne()
    {
        DeviceHold hold = DeviceHold.None with { Created = true, DeviceId = "VPL0003", DriveLetter = null, Released = true };
        RunReport report = ReportWith(hold: hold);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.Contains(new RunFactRow(En(UiStrings.FactDevice), En(UiStrings.FactDeviceNoLetter, "VPL0003")), model.Facts);
    }

    /// <summary>The code an application ended with after Stop was given to it by the stop, not by its own work.</summary>
    [Fact]
    public void AnApplicationEndedByStopIsNotOfferedTheCodeTheStopGaveIt()
    {
        RunReport report = ReportWith(
            launch: LaunchStep.Interrupted(performed: true, applicationExitCode: -1, ExitCode.Interrupted),
            code: ExitCode.Interrupted);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.Contains(new RunFactRow(En(UiStrings.FactApplication), En(UiStrings.FactApplicationStopped)), model.Facts);
        Assert.Equal(En(UiStrings.RunInterruptedHeadline), model.Headline);
    }

    /// <summary>
    /// 🔴 A BROKEN RULE IS NOT "NOTHING IS KNOWN ABOUT YOUR APPLICATION". Code 11 wins over a warning, so
    /// without a headline of its own the finding would stand under a sentence that denies it.
    /// </summary>
    [Theory]
    [InlineData(VerdictStatus.Failed, UiStrings.RunRuleBrokenHeadline, UiStrings.RunRuleBrokenExplanation)]
    [InlineData(VerdictStatus.Passed, UiStrings.RunNotEvaluableHeadline, UiStrings.RunNotEvaluableExplanation)]
    public void ABrokenRuleGetsTheHeadlineEvenWhenOthersCouldNotBeJudged(VerdictStatus status, string headline, string explanation)
    {
        RunReport report = ReportWith(
        [
            VerdictOf("partial-file-left", VerdictStatus.Blocked, VerdictReasons.ThresholdNotMeasured),
            VerdictOf("unflushed-completion", status, VerdictReasons.EverythingFlushed),
        ]);

        RunResultModel model = RunScreenModel.From(new RunResult(ExitCode.NotEvaluable, report), true, "en");

        Assert.Equal(En(headline), model.Headline);
        Assert.Equal(En(explanation), model.Explanation);
        Assert.Equal(VerdictStatus.Blocked, model.Tone);
    }

    /// <summary>
    /// On this screen 21 means the person said no in the consent window - their decision, which the
    /// safety refusal's headline would describe as the tool's.
    /// </summary>
    [Fact]
    public void ADeclinedStartIsNotCalledASafetyRefusal()
    {
        (string headline, _) = RunScreenModel.HeadlineKeysOf(ExitCode.LaunchRefused, launchRequested: true);
        (string safety, _) = RunScreenModel.HeadlineKeysOf(ExitCode.UnsafeTarget, launchRequested: true);

        Assert.Equal(UiStrings.RunDeclinedHeadline, headline);
        Assert.Equal(UiStrings.RunRefusedHeadline, safety);
    }

    [Fact]
    public void ARunWithoutAnApplicationReadsAsReadOnlyWhateverItCouldNotJudge()
    {
        RunReport report = ReportWith(launch: LaunchStep.NotRequested, code: ExitCode.NotEvaluable);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), launchRequested: false, "en");

        Assert.Equal(En(UiStrings.RunReadOnlyHeadline), model.Headline);
        Assert.Contains(new RunFactRow(En(UiStrings.FactApplication), En(UiStrings.FactApplicationNotRequested)), model.Facts);
    }

    // ----- the activity badge and the Stop button -----------------------------

    /// <summary>
    /// Green only while the application works on the device, amber getting there and getting
    /// out, "stopping" once somebody asked, nothing between runs.
    /// </summary>
    /// <remarks>
    /// Every phase with and without a stop, so a mapping that turned green on Run, or that let a
    /// phase win over a stop, fails a row.
    /// </remarks>
    [Theory]
    [InlineData(false, true, false, RunPhase.HoldingDevice, RunActivity.None)]
    [InlineData(true, true, false, RunPhase.BeforeDevice, RunActivity.Starting)]
    [InlineData(true, true, false, RunPhase.CreatingDevice, RunActivity.Starting)]
    [InlineData(true, true, false, RunPhase.HoldingDevice, RunActivity.Working)]
    [InlineData(true, true, false, RunPhase.ReleasingDevice, RunActivity.Finishing)]
    [InlineData(true, true, true, RunPhase.CreatingDevice, RunActivity.Stopping)]
    [InlineData(true, true, true, RunPhase.HoldingDevice, RunActivity.Stopping)]
    [InlineData(true, true, true, RunPhase.ReleasingDevice, RunActivity.Stopping)]
    [InlineData(true, false, false, RunPhase.BeforeDevice, RunActivity.Working)]
    public void TheBadgeSaysWhichPartOfTheRunIsUnderWay(
        bool running, bool withApplication, bool stopRequested, RunPhase phase, RunActivity expected)
    {
        Assert.Equal(expected, RunScreenModel.ActivityOf(running, withApplication, stopRequested, phase));
    }

    /// <summary>
    /// Stop is offered while there is an application to end - and not while the device is being
    /// released, which the owner found offered after the application had ended (2026-12-01).
    /// </summary>
    [Theory]
    [InlineData(true, true, false, RunPhase.BeforeDevice, true)]
    [InlineData(true, true, false, RunPhase.CreatingDevice, true)]
    [InlineData(true, true, false, RunPhase.HoldingDevice, true)]
    [InlineData(true, true, false, RunPhase.ReleasingDevice, false)]
    [InlineData(true, true, true, RunPhase.HoldingDevice, false)]
    [InlineData(true, false, false, RunPhase.HoldingDevice, false)]
    [InlineData(false, true, false, RunPhase.HoldingDevice, false)]
    public void StopIsOfferedOnlyWhileThereIsSomethingToStop(
        bool running, bool withApplication, bool stopRequested, RunPhase phase, bool expected)
    {
        Assert.Equal(expected, RunScreenModel.OffersStop(running, withApplication, stopRequested, phase));
    }

    /// <summary>Every state the badge can show has a word in both languages, and no two share one.</summary>
    [Fact]
    public void EveryActivityHasItsOwnWordInEveryLanguage()
    {
        string[] keys = [UiStrings.ActivityStarting, UiStrings.ActivityWorking, UiStrings.ActivityStopping, UiStrings.ActivityFinishing];

        foreach (string language in new[] { "en", "pl" })
        {
            string[] words = [.. keys.Select(key => UiStrings.Render(key, language))];

            Assert.DoesNotContain(words, word => string.IsNullOrWhiteSpace(word) || keys.Contains(word));
            Assert.Equal(words.Length, words.Distinct().Count());
        }
    }
}
