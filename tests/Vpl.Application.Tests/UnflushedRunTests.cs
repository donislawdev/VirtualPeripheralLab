using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>A whole run judged by what the input-output monitor saw, driven by fakes.</summary>
[Collection(UseCaseCollection.Name)]
public sealed class UnflushedRunTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();

    public UnflushedRunTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    /// <summary>
    /// 🔴 THE WHOLE WAY FROM THE MONITOR TO THE CODE - ADR-71. What the monitor saw breaks the rule, the log
    /// says so with the numbers, and only a scenario that raised the rule ends with the code for it.
    /// </summary>
    [Theory]
    [InlineData(false, ExitCode.NotEvaluable)]
    [InlineData(true, ExitCode.AssertionFailed)]
    public void DataLeftUnflushedIsSaidAndEndsTheRunOnlyWhenTheScenarioRaisedTheRule(bool raised, ExitCode code)
    {
        executor.CountersAtClose = default(FaultCounters) with { ServedOperations = 10, UnflushedBytes = 4096 };
        var at = new RunInstant(1);
        var monitor = new ScriptedMonitor(log, ScriptedMonitor.Complete() with
        {
            Flushing = new FlushEvidence(at, at, [], [new UnflushedFile("out.bin", 4096, at, at, FileWriter.Ended)]),
        });

        var run = new ScenarioRun(
            narrator, interruption, executor.Factory(), ScriptedLauncher.EndingWith(log, 0),
            new ScriptedConsentPrompt(log, somebodyIsThere: false, answersYes: false),
            new RunInstruments(new SteppingClock(), new ScriptedRunLock(log), monitor));

        RunResult result = run.Execute(
            Scenarios.UnflushedAtStart(raised),
            Scenarios.Meta,
            new RequestedLaunch(new FixedProfileSource(log, FixedProfileSource.Valid()), ConsentGivenInAdvance: true));

        NarratorLine broken = narrator.The(ApplicationMessageKeys.RuleBroken);
        NarratorLine reason = Assert.IsType<NarratorLine>(broken.Arguments[1]);

        Assert.Equal("unflushed-completion", broken.Arguments[0]);
        Assert.Equal((VerdictReasons.CompletedWithoutFlush, "out.bin"), (reason.Key, reason.Arguments[2]));
        Assert.Equal(1, result.Report!.Outcome.RulesFailed);
        Assert.Equal(code, result.Code);
    }
}
