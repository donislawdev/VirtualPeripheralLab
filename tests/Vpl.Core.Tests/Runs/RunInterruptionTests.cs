using Vpl.Core;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// What a request to end the run does in each phase, and which code it leaves - ADR-57.
/// </summary>
/// <remarks>
/// 🔴 THE SURFACE THAT CARRIES THIS OUT CAN ONLY BE REACHED WITH A REAL DEVICE. The command
/// line receives the signal and acts on the answer, and every interesting phase there needs
/// a device created (ADR-33). So the whole decision is asked here, as a table, and the live
/// proof on the test machine covers only that the surface does what it is told.
/// </remarks>
public sealed class RunInterruptionTests
{
    private static RunInterruption InPhase(RunPhase phase)
    {
        var interruption = new RunInterruption();

        foreach (RunPhase step in new[] { RunPhase.CreatingDevice, RunPhase.HoldingDevice, RunPhase.ReleasingDevice })
        {
            if (step > phase)
            {
                break;
            }

            Assert.True(interruption.TryEnter(step));
        }

        Assert.Equal(phase, interruption.Phase);
        return interruption;
    }

    /// <summary>
    /// 🔴 The table: every phase, the first request and the one after it.
    /// </summary>
    /// <remarks>
    /// Before a device nothing can be undone, so the answer is always to end now - even the
    /// second time, because the first is already ending the process. While releasing, every
    /// request gets the same answer, because the one thing a person must hear is that the
    /// release goes on.
    /// </remarks>
    [Theory]
    [InlineData(RunPhase.BeforeDevice, InterruptionResponse.EndNow, InterruptionResponse.EndNow)]
    [InlineData(RunPhase.CreatingDevice, InterruptionResponse.FinishCreatingFirst, InterruptionResponse.AlreadyStopping)]
    [InlineData(RunPhase.HoldingDevice, InterruptionResponse.StopTheRun, InterruptionResponse.AlreadyStopping)]
    [InlineData(RunPhase.ReleasingDevice, InterruptionResponse.KeepReleasing, InterruptionResponse.KeepReleasing)]
    public void EachPhaseAnswersTheFirstRequestAndTheOneAfterIt(
        RunPhase phase, InterruptionResponse first, InterruptionResponse second)
    {
        using RunInterruption interruption = InPhase(phase);

        Assert.Equal(first, interruption.Request(InterruptionSource.Person));
        Assert.Equal(second, interruption.Request(InterruptionSource.Person));

        // A request never moves the run - only the run moves itself.
        Assert.Equal(phase, interruption.Phase);
    }

    [Theory]
    [InlineData(InterruptionSource.Person, ExitCode.Interrupted)]
    [InlineData(InterruptionSource.System, ExitCode.Terminated)]
    public void TheSourceDecidesTheCode(InterruptionSource source, ExitCode expected)
    {
        using var interruption = new RunInterruption();

        Assert.Null(interruption.ExitCode);

        interruption.Request(source);

        Assert.Equal(expected, interruption.ExitCode);
    }

    /// <summary>The first request decides the code. A close after Ctrl+C only shortened the time.</summary>
    [Fact]
    public void TheFirstRequestKeepsItsCode()
    {
        using RunInterruption interruption = InPhase(RunPhase.HoldingDevice);

        interruption.Request(InterruptionSource.Person);
        interruption.Request(InterruptionSource.System);

        Assert.Equal(ExitCode.Interrupted, interruption.ExitCode);
    }

    /// <summary>
    /// 🔴 The phase the first request found stays, while the run moves on to the release.
    /// </summary>
    /// <remarks>
    /// The surface reads it after the release, to say that an application which ended the
    /// ordinary way while the device was held may have ended of the request - measured on the
    /// test machine with the console closed. A later request, or the run entering the release,
    /// must not move it, or the sentence would follow the last thing that happened instead.
    /// </remarks>
    [Fact]
    public void ThePhaseTheFirstRequestFoundIsKept()
    {
        using RunInterruption interruption = InPhase(RunPhase.HoldingDevice);

        Assert.Null(interruption.RequestedDuring);

        interruption.Request(InterruptionSource.System);
        Assert.True(interruption.TryEnter(RunPhase.ReleasingDevice));
        interruption.Request(InterruptionSource.Person);

        Assert.Equal(RunPhase.HoldingDevice, interruption.RequestedDuring);
        Assert.Equal(RunPhase.ReleasingDevice, interruption.Phase);
    }

    /// <summary>
    /// 🔴 Once a request arrived, the run may not start creating or holding - only releasing.
    /// </summary>
    /// <remarks>
    /// This closes the window between a handler deciding there is nothing to undo and the
    /// run starting to create something the handler no longer waits for.
    /// </remarks>
    [Fact]
    public void AfterARequestOnlyTheReleaseMayBeEntered()
    {
        using var interruption = new RunInterruption();

        interruption.Request(InterruptionSource.Person);

        Assert.False(interruption.TryEnter(RunPhase.CreatingDevice));
        Assert.False(interruption.TryEnter(RunPhase.HoldingDevice));
        Assert.Equal(RunPhase.BeforeDevice, interruption.Phase);

        Assert.True(interruption.TryEnter(RunPhase.ReleasingDevice));
        Assert.Equal(RunPhase.ReleasingDevice, interruption.Phase);
    }

    /// <summary>The launcher's token is cancelled by the first request, in any phase, and not before.</summary>
    [Theory]
    [InlineData(RunPhase.BeforeDevice)]
    [InlineData(RunPhase.CreatingDevice)]
    [InlineData(RunPhase.HoldingDevice)]
    [InlineData(RunPhase.ReleasingDevice)]
    public void TheFirstRequestCancelsTheStopToken(RunPhase phase)
    {
        using RunInterruption interruption = InPhase(phase);

        Assert.False(interruption.StopRequested.IsCancellationRequested);

        interruption.Request(InterruptionSource.System);

        Assert.True(interruption.StopRequested.IsCancellationRequested);
    }

    /// <summary>
    /// 🔴 The sentence is said before anything is stopped - OBS-111.
    /// </summary>
    /// <remarks>
    /// Cancelling ends the application's tree, and the run then says so. A sentence said after
    /// the cancel could follow the run's - measured on the test machine. The announcement sees the
    /// token still whole, in every phase, and the token is cancelled once it returns.
    /// </remarks>
    [Theory]
    [InlineData(RunPhase.BeforeDevice)]
    [InlineData(RunPhase.CreatingDevice)]
    [InlineData(RunPhase.HoldingDevice)]
    [InlineData(RunPhase.ReleasingDevice)]
    public void TheSentenceIsSaidBeforeTheStop(RunPhase phase)
    {
        using RunInterruption interruption = InPhase(phase);
        bool? stoppedWhenSaid = null;
        InterruptionResponse? said = null;

        InterruptionResponse response = interruption.Request(
            InterruptionSource.Person,
            decided =>
            {
                said = decided;
                stoppedWhenSaid = interruption.StopRequested.IsCancellationRequested;
            });

        Assert.Equal(response, said);
        Assert.False(stoppedWhenSaid);
        Assert.True(interruption.StopRequested.IsCancellationRequested);
    }

    /// <summary>A later request is announced too - its sentence is the one that says the run is already stopping.</summary>
    [Fact]
    public void ALaterRequestIsAnnouncedToo()
    {
        using RunInterruption interruption = InPhase(RunPhase.HoldingDevice);
        interruption.Request(InterruptionSource.Person);
        InterruptionResponse? said = null;

        interruption.Request(InterruptionSource.Person, decided => said = decided);

        Assert.Equal(InterruptionResponse.AlreadyStopping, said);
    }

    /// <summary>
    /// 🔴 A sentence that fails does not keep the application running - the stop happens anyway,
    /// and the failure still reaches the caller.
    /// </summary>
    [Fact]
    public void AFailingAnnouncementStillStopsTheRun()
    {
        using RunInterruption interruption = InPhase(RunPhase.HoldingDevice);

        Assert.Throws<InvalidOperationException>(() => interruption.Request(
            InterruptionSource.Person,
            _ => throw new InvalidOperationException("planted")));

        Assert.True(interruption.StopRequested.IsCancellationRequested);
        Assert.Equal(ExitCode.Interrupted, interruption.ExitCode);
    }

    /// <summary>Every response has its own sentence - a person must hear what happens to the device.</summary>
    [Fact]
    public void EveryResponseHasASentenceOfItsOwn()
    {
        string[] keys =
        [
            .. Enum.GetValues<InterruptionResponse>().Select(RunInterruption.MessageKeyFor),
        ];

        Assert.Equal(Enum.GetValues<InterruptionResponse>().Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(keys, key => Assert.StartsWith("run.interrupted.", key, StringComparison.Ordinal));
    }
}
