using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>
/// A run looks at what is still on the device once it is plugged in again: when it looks, what it says and
/// what the code becomes - ADR-75.
/// </summary>
[Collection(UseCaseCollection.Name)]
public sealed class MediumRunTests : IDisposable
{
    private const string Checked = "executor:check";

    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();

    public MediumRunTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    /// <summary>Evidence of a monitor that saw everything, and of an application that wrote these files.</summary>
    private static MonitorEvidence Wrote(params string[] paths) => ScriptedMonitor.Complete() with
    {
        ApplicationFiles = [.. paths.Select(path => new ApplicationFile(path, FileWriter.Ended, WasTold: false))],
    };

    /// <summary>Sectors of 512 bytes that do not hold what was sent, from their first byte.</summary>
    private static MediumDivergence Sectors(int first, int count) =>
        new(512, [.. Enumerable.Range(first, count).Select(sector => new DivergentSector(sector, 0))], Complete: true);

    /// <summary>A device that lost the only file it held between the two looks.</summary>
    private static ReconnectReading Lost(string path) => new(
        Needed: true,
        Sectors(100, 8),
        new FileMap([new MappedFile(path, 4096, [new SectorRun(100, 8)])], Damaged: false, []),
        new FileMap([], Damaged: false, []),
        []);

    private RunResult Execute(DocumentNode scenario, MonitorEvidence seen, ScriptedLauncher? launcher = null) =>
        new ScenarioRun(
            narrator, interruption, executor.Factory(), launcher ?? ScriptedLauncher.EndingWith(log, 0),
            new ScriptedConsentPrompt(log, somebodyIsThere: false, answersYes: false),
            new RunInstruments(new SteppingClock(), new ScriptedRunLock(log), new ScriptedMonitor(log, seen)))
        .Execute(
            scenario,
            Scenarios.Meta,
            new RequestedLaunch(new FixedProfileSource(log, FixedProfileSource.Valid()), ConsentGivenInAdvance: true));

    private static DocumentNode Raised(DocumentNode scenario) => new DocumentMap(
        [.. ((DocumentMap)scenario).Fields, new DocumentField("assertions", DocumentSequence.Of(new DocumentScalar("data-integrity")))]);

    /// <summary>
    /// 🔴 The faults are off and the device is still there: only between the two can Windows write out what it
    /// holds and the files be read again. The monitor still listens, because it says whose files they are.
    /// </summary>
    [Fact]
    public void TheFilesAreLookedAtAfterTheFaultsAreOffAndBeforeTheDeviceGoes()
    {
        _ = Execute(Scenarios.WriteErrorAtStart(), Wrote("report.docx"));

        log.RequireInOrder("app:end", "executor:close", Checked, "executor:release", "monitor:stop");
    }

    [Fact]
    public void AHealthyDeviceThatKeptEveryFileEndsTheRunWithZero()
    {
        RunResult result = Execute(Scenarios.NoFault(), Wrote("report.docx"));

        Assert.Equal(ExitCode.Ok, result.Code);
        Assert.Equal(MediumCheck.NotNeeded, result.Report!.Hold.Files.Medium!.Check);
        Assert.Equal(
            (VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten),
            VerdictOn("data-integrity", result));

        // Nothing was looked for, so nothing is said about looking.
        Assert.False(narrator.Said(ApplicationMessageKeys.MediumWhole));
    }

    [Theory]
    [InlineData(false, ExitCode.NotEvaluable)]
    [InlineData(true, ExitCode.AssertionFailed)]
    public void ALostFileIsNamedAndEndsTheRunOnlyWhenTheScenarioRaisedTheRule(bool raised, ExitCode code)
    {
        executor.CheckWith = _ => Lost("report.docx");
        executor.CountersAtClose = default(FaultCounters) with { ServedOperations = 10, UnflushedBytes = 4096 };
        DocumentNode scenario = Scenarios.UnflushedAtStart(raised: false);

        RunResult result = Execute(raised ? Raised(scenario) : scenario, Wrote("report.docx"));

        Assert.Equal((VerdictStatus.Failed, VerdictReasons.MediumDiffersFromWhatWasWritten), VerdictOn("data-integrity", result));
        Assert.Equal(code, result.Code);

        Assert.Equal("1", narrator.The(ApplicationMessageKeys.MediumFilesChanged).Arguments[0]);
        NarratorLine about = Assert.IsType<NarratorLine>(narrator.The(ApplicationMessageKeys.MediumFileLine).Arguments[0]);
        Assert.Equal((ApplicationMessageKeys.MediumFileMissing, "report.docx"), (about.Key, about.Arguments[0]));
        log.RequireInOrder(
            "say:" + ApplicationMessageKeys.DeviceReleasedAfterApplication, "say:" + ApplicationMessageKeys.MediumFilesChanged);
    }

    /// <summary>The report lists every file and the log names the first few, because a folder can hold thousands.</summary>
    [Fact]
    public void TheLogNamesOnlyTheFirstFiles()
    {
        MappedFile[] files = [.. Enumerable.Range(0, 40).Select(index => new MappedFile($"f{index:D2}.txt", 4096, [new SectorRun(100 + index, 1)]))];
        executor.CheckWith = _ => new ReconnectReading(
            Needed: true, Sectors(100, 40), new FileMap(files, false, []), new FileMap([], false, []), []);

        RunResult result = Execute(Scenarios.WriteErrorAtStart(), Wrote([.. files.Select(file => file.Path)]));

        Assert.Equal(40, result.Report!.Hold.Files.Medium!.Files.Count);
        Assert.Equal(MediumNarration.FilesNamed, narrator.Lines.Count(line => line.Key == ApplicationMessageKeys.MediumFileLine));
        Assert.Equal("40", narrator.The(ApplicationMessageKeys.MediumFilesChanged).Arguments[0]);
    }

    /// <summary>A check that could not be made is said with its reason, and the rule is not judged on it.</summary>
    [Fact]
    public void ACheckThatCouldNotBeMadeIsSaidAndJudgesNothing()
    {
        executor.CheckWith = _ => ReconnectReading.NotMade(
            MediumCheckReason.VolumeDidNotComeBack, Sectors(100, 8));

        RunResult result = Execute(Scenarios.NoFault(), Wrote("report.docx"));

        Assert.Equal("volumeDidNotComeBack", narrator.The(ApplicationMessageKeys.MediumNotChecked).Arguments[0]);
        Assert.False(narrator.Said(ApplicationMessageKeys.MediumWhole));
        Assert.Equal((VerdictStatus.Blocked, VerdictReasons.MediumNotChecked), VerdictOn("data-integrity", result));
        Assert.Equal(ExitCode.NotEvaluable, result.Code);
    }

    /// <summary>
    /// A device the scenario pulled out: a file that is gone and nobody told the application about breaks the
    /// rule. With every file there the rule is not judged, because nobody compared what they hold - ADR-76.
    /// </summary>
    [Theory]
    [InlineData("report.docx", VerdictStatus.Blocked, VerdictReasons.MediumNotChecked, ApplicationMessageKeys.MediumNoneMissing)]
    [InlineData("other.docx", VerdictStatus.Failed, VerdictReasons.MediumDiffersFromWhatWasWritten, ApplicationMessageKeys.MediumFilesChanged)]
    public void AfterThePullTheRunSaysWhichFilesAreGoneAndThatTheRestWasNotCompared(
        string found, VerdictStatus status, string reason, string sentence)
    {
        executor.CheckWith = _ => ReconnectReading.AfterThePull(
            Sectors(0, 0), new FileMap([new MappedFile(found, 4096, [new SectorRun(100, 8)])], Damaged: false, []));

        RunResult result = Execute(Scenarios.WriteErrorAtStart(), Wrote("report.docx"));

        Assert.Equal((status, reason), VerdictOn("data-integrity", result));
        Assert.True(narrator.Said(sentence));
        Assert.Equal("pulledOut", narrator.The(ApplicationMessageKeys.MediumContentNotCompared).Arguments[0]);
        Assert.False(narrator.Said(ApplicationMessageKeys.MediumWhole));
        Assert.False(narrator.Said(ApplicationMessageKeys.MediumPartlyChecked));
        log.RequireInOrder("say:" + sentence, "say:" + ApplicationMessageKeys.MediumContentNotCompared);
    }

    /// <summary>
    /// ADR-57: somebody who stops the run is not made to wait for the check, so it is handed the request, and
    /// the run still ends with the code of a stopped run.
    /// </summary>
    [Fact]
    public void AStoppedRunHandsTheRequestToTheCheck()
    {
        bool? asked = null;
        executor.CheckWith = stop =>
        {
            asked = stop.IsCancellationRequested;
            return ReconnectReading.NotMade(MediumCheckReason.RunInterrupted, Sectors(0, 0));
        };
        var launcher = new ScriptedLauncher(log, _ =>
        {
            interruption.Request(InterruptionSource.System);
            return LaunchOutcome.Interrupted(started: true, applicationExitCode: 1);
        });

        RunResult result = Execute(Scenarios.WriteErrorAtStart(), Wrote("report.docx"), launcher);

        Assert.True(asked);
        Assert.Equal(ExitCode.Terminated, result.Code);
        log.RequireInOrder(Checked, "executor:release");
    }

    /// <summary>No application, no files of its own: nothing is dismounted for a run that proved nothing.</summary>
    [Fact]
    public void WithoutAnApplicationNothingIsLookedAt()
    {
        var launcher = new ScriptedLauncher(log, _ => LaunchOutcome.CouldNotStart("error.launch.couldNotStart", "Not found."));

        RunResult result = Execute(Scenarios.WriteErrorAtStart(), Wrote(), launcher);

        Assert.False(log.Saw(Checked));
        Assert.Null(result.Report!.Hold.Files.Medium);
        Assert.Equal((VerdictStatus.Blocked, VerdictReasons.MediumNotChecked), VerdictOn("data-integrity", result));
    }

    private static (VerdictStatus Status, string Reason) VerdictOn(string rule, RunResult result)
    {
        Verdict verdict = result.Report!.Verdicts.Single(candidate => candidate.RuleName == rule);
        return (verdict.Status, verdict.ReasonKey);
    }
}
