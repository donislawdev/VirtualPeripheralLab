using System.IO;
using System.Linq;
using System.Collections.Generic;
using Vpl.Application.Runs;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Vpl.Gui;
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
        ExitCode code = ExitCode.NotEvaluable) =>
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
            [],
            verdicts ?? [],
            null);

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
        RunReport report = ReportWith([VerdictOf("data-integrity", VerdictStatus.Blocked, VerdictReasons.NoVerifyingRead)]);

        RunResultModel english = RunScreenModel.From(new RunResult(report.Code, report), true, "en");
        RunResultModel polish = RunScreenModel.From(new RunResult(report.Code, report), true, "pl");

        Assert.StartsWith("Nothing read the medium back", english.Verdicts.Single().Reason, System.StringComparison.Ordinal);
        Assert.StartsWith("Nic nie odczytało", polish.Verdicts.Single().Reason, System.StringComparison.Ordinal);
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
            VerdictOf("data-integrity", VerdictStatus.Blocked, VerdictReasons.NoVerifyingRead),
            VerdictOf("ignored-error", VerdictStatus.NotApplicable, VerdictReasons.NoFeedingFault),
        ]);

        RunResultModel model = RunScreenModel.From(new RunResult(report.Code, report), true, "en");

        Assert.NotEmpty(model.Verdicts[0].Reason);
        Assert.Equal(string.Empty, model.Verdicts[1].Reason);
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
}
