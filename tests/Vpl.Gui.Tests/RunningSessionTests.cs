using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Application.Tests;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>A manual session as the window holds it, with no window and no device.</summary>
[Collection(UseCaseCollection.Name)]
public sealed class RunningSessionTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly EventLog log = new();
    private readonly FakeExecutor executor;
    private readonly RunningSession session = new(SessionDevice.Usual);

    public RunningSessionTests()
    {
        LastResort.Forget();
        executor = new FakeExecutor(log) { MediumBytesNow = 1000 };
    }

    public void Dispose()
    {
        session.Dispose();
        LastResort.Forget();
    }

    [Fact]
    public async Task AFaultAskedForActsAndTheDeviceGoesWhenAsked()
    {
        Task<ExitCode> work = Run();
        await Until(() => session.State is not null);

        Assert.True(session.Ask(SwitchOn(FaultNames.WriteError)));
        await Until(() => !session.IsBusy);
        Assert.Equal(FaultNames.WriteError, session.State!.Acting?.Name);

        session.Release(InterruptionSource.Person);
        Assert.False(session.Ask(new SessionCommand(SessionRequest.MakeHealthy)));

        Assert.Equal(ExitCode.Interrupted, await work.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.True(executor.WasReleased);
    }

    /// <summary>The person changes their mind while the device is being made. It has to go as well.</summary>
    [Fact]
    public async Task ADeviceGivenUpWhileItIsMadeIsTakenAway()
    {
        using var asked = new ManualResetEventSlim();
        executor.DuringCreate = () =>
        {
            asked.Set();
            Assert.True(SpinWait.SpinUntil(() => session.ReleaseAsked, Patience));
        };

        Task<ExitCode> work = Run();
        Assert.True(asked.Wait(Patience, TestContext.Current.CancellationToken));
        session.Release(InterruptionSource.Person);
        session.Release(InterruptionSource.Person);

        Assert.Equal(ExitCode.Interrupted, await work.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.True(executor.WasReleased);
    }

    [Fact]
    public async Task ASessionIsBusyUntilItCarriedOutWhatItWasAsked()
    {
        Task<ExitCode> work = Run();
        await Until(() => session.State is not null);

        Assert.False(session.IsBusy);
        _ = session.Ask(new SessionCommand(SessionRequest.Status));
        Assert.True(session.IsBusy);
        await Until(() => !session.IsBusy);

        session.Release(InterruptionSource.Person);
        _ = await work.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    /// <summary>What went wrong reaches the window, and the session is over all the same.</summary>
    [Fact]
    public async Task ASessionThatThrowsStillLetsGoOfEverything()
    {
        Task<ExitCode> work = session.RunAsync(
            new SilentNarrator(),
            () => throw new InvalidOperationException("nothing makes a device here"),
            new SessionInstruments(
                new ScriptedRunLock(log), TimeProvider.System, new ScriptedStore(), new ScriptedWatcher(log)));

        InvalidOperationException told = await Assert.ThrowsAsync<InvalidOperationException>(
            () => work.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal("nothing makes a device here", told.Message);
        Assert.False(session.Ask(new SessionCommand(SessionRequest.Status)));
    }

    private static SessionCommand SwitchOn(string fault) =>
        new(SessionRequest.SwitchOn, Fault: FaultByHand.Read(fault, [], SessionDevice.Usual).Fault);

    private Task<ExitCode> Run() => session.RunAsync(
        new SilentNarrator(),
        executor.Factory(),
        new SessionInstruments(
            new ScriptedRunLock(log), TimeProvider.System, new ScriptedStore(), new ScriptedWatcher(log)));

    private static async Task Until(Func<bool> happened) =>
        Assert.True(await Task.Run(() => SpinWait.SpinUntil(happened, Patience)), "It did not happen in time.");

    private sealed class SilentNarrator : INarrator
    {
        public void Say(NarratorLine line)
        {
        }

        public void TrySay(NarratorLine line)
        {
        }

        public string Render(NarratorLine line) => string.Empty;
    }
}
