using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// When an application is told it called its work finished without asking for it to be kept (ADR-71).
/// </summary>
/// <remarks>
/// 🔴 THE FIRST HARD RULE JUDGED FROM WHAT THE MONITOR SAW, so the first test says when it breaks and every
/// other one takes away one of the things it needs. Each of those must end in something other than
/// "broken", or the tool would accuse an application on evidence it does not have.
/// </remarks>
public sealed class UnflushedCompletionRuleTests
{
    private const long Closed = 1_000;

    [Fact]
    public void DataLeftUnflushedByAnApplicationThatEndedWellBreaksTheRule()
    {
        Verdict verdict = Judge(Run(Left("a.bin", 5), Left("b.bin", 4), Left("c.bin", 3), Left("d.bin", 2)));

        Assert.Equal((VerdictStatus.Failed, VerdictReasons.CompletedWithoutFlush), (verdict.Status, verdict.ReasonKey));
        Assert.Equal(
            [
                new("filesLeftUnflushed", "4"),
                new("bytesLeftUnflushed", "14"),
                new("largestFiles", "a.bin, b.bin, c.bin"),
                new("deviceUnflushedBytes", "4096"),
            ],
            verdict.Evidence);
    }

    [Fact]
    public void AnApplicationThatFlushedEverythingKeepsTheRule()
    {
        Verdict verdict = Judge(Run());

        Assert.Equal((VerdictStatus.Passed, VerdictReasons.EverythingFlushed), (verdict.Status, verdict.ReasonKey));
    }

    /// <summary>An application that says it failed has not told anybody the work is safe, and one that was stopped said nothing.</summary>
    [Fact]
    public void OnlyAnApplicationThatEndedByItselfWithCodeZeroIsJudged()
    {
        LaunchStep[] unfinished =
        [
            LaunchStep.Ran(3),
            LaunchStep.Interrupted(performed: true, 0, ExitCode.Interrupted),
            LaunchStep.StoppedAt(ExitCode.Data),
        ];

        Assert.All(unfinished, launch => Says(
            VerdictStatus.NotApplicable,
            VerdictReasons.ApplicationDidNotFinish,
            Run(Left("a.bin", 5)) with { Launch = launch }));
    }

    [Fact]
    public void AMonitorThatMissedAnythingLeavesTheRuleUnjudged()
    {
        VerdictInput run = Run(Left("a.bin", 5));

        VerdictInput[] unseen =
        [
            run with { Monitor = null },
            run with { Monitor = run.Monitor! with { Coverage = MonitorCoverage.Incomplete } },
            run with { Monitor = run.Monitor! with { Coverage = MonitorCoverage.NotStarted } },
            run with { EvidenceClosedAt = null },
        ];

        Assert.All(unseen, input => Says(VerdictStatus.Blocked, VerdictReasons.MonitorMissedEvents, input));

        // A clean record from a monitor that missed something is no better than a dirty one.
        VerdictInput clean = Run();
        Says(
            VerdictStatus.Blocked,
            VerdictReasons.MonitorMissedEvents,
            clean with { Monitor = clean.Monitor! with { Coverage = MonitorCoverage.Incomplete } });
    }

    [Fact]
    public void AnApplicationThatWroteNothingHasNothingToFlush()
    {
        VerdictInput run = Run();

        Says(
            VerdictStatus.NotApplicable,
            VerdictReasons.ApplicationWroteNothing,
            run with { Monitor = run.Monitor! with { Flushing = FlushEvidence.Nothing } });
    }

    /// <summary>
    /// Measured 2026-12-22: with NTFS the device received one flush more than the application asked for in
    /// every run, and the data came through. Only the difference says so - the device being empty at
    /// the end does not, because the application's own flush empties it too.
    /// </summary>
    [Fact]
    public void AFlushNobodyInTheApplicationAskedForTakesTheAccusationAway()
    {
        VerdictInput received = Run(flushRequests: 2, flushedAt: [500], Left("a.bin", 5));
        Verdict verdict = Judge(received);

        Assert.Equal(
            (VerdictStatus.NotApplicable, VerdictReasons.FlushedWithoutBeingAsked), (verdict.Status, verdict.ReasonKey));
        Assert.Equal([new("deviceFlushRequests", "2"), new("flushesByApplication", "1")], verdict.Evidence);

        Says(
            VerdictStatus.Failed,
            VerdictReasons.CompletedWithoutFlush,
            Run(flushRequests: 1, flushedAt: [500], Left("a.bin", 5)));
    }

    /// <summary>
    /// The device counts a flush only while it withholds writes, so the application's flushes from outside
    /// that time must not make up for one Windows sent inside it.
    /// </summary>
    [Fact]
    public void AFlushAskedForBeforeTheFaultDoesNotHideOneNobodyAskedFor() =>
        Says(
            VerdictStatus.NotApplicable,
            VerdictReasons.FlushedWithoutBeingAsked,
            Run(flushRequests: 1, flushedAt: [50], Left("a.bin", 5)));

    /// <summary>What the device counted before the application started is not weighed against it.</summary>
    [Fact]
    public void AFlushBeforeTheApplicationStartedIsNotCountedAsWindowsOwn()
    {
        VerdictInput run = Run(flushRequests: 1, flushedAt: [], Left("a.bin", 5));

        Says(
            VerdictStatus.Failed,
            VerdictReasons.CompletedWithoutFlush,
            run with { ApplicationPeriod = new ApplicationPeriod(default, 0) });
    }

    [Fact]
    public void WhoLeftTheDataDecidesBetweenBrokenAndUnknown()
    {
        Says(VerdictStatus.Blocked, VerdictReasons.ApplicationStillRunning,
            Run(Left("a.bin", 5, UnflushedWriter.StillRunning), Left("m.db", 9, UnflushedWriter.Unknown)));

        Says(VerdictStatus.Blocked, VerdictReasons.WriterUnknown, Run(Left("m.db", 9, UnflushedWriter.Unknown)));

        // One file left by a program that had ended is enough, and only what is certain is counted.
        Verdict verdict = Judge(Run(Left("m.db", 9, UnflushedWriter.Unknown), Left("a.bin", 5)));

        Assert.Equal(VerdictStatus.Failed, verdict.Status);
        Assert.Contains(new VerdictEvidence("bytesLeftUnflushed", "5"), verdict.Evidence);
    }

    /// <summary>
    /// 🔴 ONLY WHILE THE DEVICE WITHHELD WRITES. What the application left before the fault reached a medium that
    /// kept it, and what it wrote after another step had taken over met another fault.
    /// </summary>
    [Fact]
    public void OnlyDataWrittenWhileTheFaultWasInForceCounts()
    {
        FaultStepEvidence[] steps =
        [
            RecordedRun.Step(1, FaultNames.Latency, FaultStepFinding.TookEffect),
            RecordedRun.Step(3, FaultNames.UnflushedWriteCache, FaultStepFinding.TookEffect, unflushedBytes: 4096),
            RecordedRun.Step(5, FaultNames.Latency, FaultStepFinding.TookEffect),
        ];

        VerdictInput before = Run(Left("a.bin", 5, from: 150, to: 250)) with { Steps = steps };
        VerdictInput after = Run(Left("a.bin", 5, from: 600, to: 700)) with { Steps = steps };
        VerdictInput across = Run(Left("a.bin", 5, from: 250, to: 350)) with { Steps = steps };

        Assert.Equal(VerdictStatus.Passed, Judge(before).Status);
        Assert.Equal(VerdictStatus.Passed, Judge(after).Status);
        Assert.Equal(VerdictStatus.Failed, Judge(across).Status);
    }

    private static Verdict Judge(VerdictInput input) =>
        VerdictJudgement.Judge(input, []).Single(verdict => verdict.RuleName == VerdictRules.UnflushedCompletion);

    private static void Says(VerdictStatus status, string reason, VerdictInput input)
    {
        Verdict verdict = Judge(input);
        Assert.Equal((status, reason), (verdict.Status, verdict.ReasonKey));
    }

    private static UnflushedFile Left(
        string path, long bytes, UnflushedWriter writer = UnflushedWriter.Ended, long from = 300, long to = 400) =>
        new(path, bytes, new RunInstant(from), new RunInstant(to), writer);

    private static VerdictInput Run(params UnflushedFile[] left) => Run(flushRequests: 0, flushedAt: [], left);

    /// <summary>A whole run of the fault from its first moment, with the application writing all along.</summary>
    private static VerdictInput Run(long flushRequests, long[] flushedAt, params UnflushedFile[] left)
    {
        FaultStepEvidence step = RecordedRun.Step(
            1, FaultNames.UnflushedWriteCache, FaultStepFinding.TookEffect, unflushedBytes: 4096, flushRequests);

        return new VerdictInput
        {
            Steps = [step],
            Launch = LaunchStep.Ran(0),
            ApplicationPeriod = new ApplicationPeriod(step.Counters, 0),
            EvidenceClosedAt = new RunInstant(Closed),
            Monitor = new MonitorEvidence(
                MonitorCoverage.Complete, [], 0, 0, new RunInstant(1), new RunInstant(2_000), [], [], 0,
                new OutsideDeviceActivity(0, 0, 0))
            {
                Flushing = new FlushEvidence(
                    new RunInstant(120), new RunInstant(900), [.. flushedAt.Select(at => new RunInstant(at))], left),
            },
        };
    }
}
