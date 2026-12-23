using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Application.Tests.Fakes;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>What a run says about programs the application left running - ADR-72.</summary>
/// <remarks>
/// The sentence comes after the application's end and before the release, because the release is what
/// takes the device from them.
/// </remarks>
[Collection(UseCaseCollection.Name)]
public sealed class ProgramsLeftRunningRunTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();

    public ProgramsLeftRunningRunTests()
    {
        this.narrator = new RecordingNarrator(this.log);
        this.executor = new FakeExecutor(this.log);
    }

    public void Dispose()
    {
        this.interruption.Dispose();
        LastResort.Forget();
    }

    [Theory]
    [InlineData(1, "worker1 (PID 101)")]
    [InlineData(5, "worker1 (PID 101), worker2 (PID 102), worker3 (PID 103), worker4 (PID 104), worker5 (PID 105)")]
    [InlineData(7, "worker1 (PID 101), worker2 (PID 102), worker3 (PID 103), worker4 (PID 104), worker5 (PID 105), ... (+2)")]
    public void TheProgramsAreNamedAfterTheApplicationsEndAndBeforeTheRelease(int programs, string listed)
    {
        this.RunLeaving(new LeftBehind([.. Enumerable.Range(1, programs).Select(Worker)], OutputStillHeld: true));

        this.log.RequireInOrder(
            "say:" + ApplicationMessageKeys.LaunchApplicationEnded,
            "say:" + RunMessageKeys.ProgramsLeftRunning,
            "executor:release");
        Assert.Equal(listed, this.narrator.The(RunMessageKeys.ProgramsLeftRunning).Arguments[0]);
        Assert.False(this.narrator.Said(RunMessageKeys.OutputStillHeld), "One finding was said twice.");
    }

    [Fact]
    public void AProgramWindowsWillNotNameIsGivenByItsNumber()
    {
        this.RunLeaving(new LeftBehind([new ProgramLeftRunning(string.Empty, 7)], OutputStillHeld: false));

        Assert.Equal("(PID 7)", this.narrator.The(RunMessageKeys.ProgramsLeftRunning).Arguments[0]);
    }

    [Fact]
    public void AnOutputHeldByNobodyKnowsWhatIsSaidBeforeTheRelease()
    {
        this.RunLeaving(new LeftBehind([], OutputStillHeld: true));

        this.log.RequireInOrder("say:" + RunMessageKeys.OutputStillHeld, "executor:release");
        Assert.False(this.narrator.Said(RunMessageKeys.ProgramsLeftRunning));
    }

    [Fact]
    public void AnApplicationThatLeftNothingBehindGetsNeitherSentence()
    {
        this.RunLeaving(new LeftBehind([], OutputStillHeld: false));

        Assert.True(this.narrator.Said(ApplicationMessageKeys.LaunchApplicationEnded));
        Assert.False(this.narrator.Said(RunMessageKeys.ProgramsLeftRunning));
        Assert.False(this.narrator.Said(RunMessageKeys.OutputStillHeld));
    }

    private static ProgramLeftRunning Worker(int number) => new("worker" + number, 100 + number);

    private void RunLeaving(LeftBehind left)
    {
        var launcher = new ScriptedLauncher(this.log, _ => LaunchOutcome.Ran(0) with
        {
            LeftRunning = left.Programs,
            OutputStillHeld = left.OutputStillHeld,
        });

        var run = new ScenarioRun(
            this.narrator, this.interruption, this.executor.Factory(), launcher,
            new ScriptedConsentPrompt(this.log, somebodyIsThere: false, answersYes: false),
            new RunInstruments(
                new SteppingClock(), new ScriptedRunLock(this.log), new ScriptedMonitor(this.log, ScriptedMonitor.Complete())));

        run.Execute(
            Scenarios.WriteErrorAtStart(),
            Scenarios.Meta,
            new RequestedLaunch(new FixedProfileSource(this.log, FixedProfileSource.Valid()), ConsentGivenInAdvance: true));
    }

    private sealed record LeftBehind(IReadOnlyList<ProgramLeftRunning> Programs, bool OutputStillHeld);
}
