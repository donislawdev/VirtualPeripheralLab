using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// One release for the device a run holds, however many callers ask for it.
/// </summary>
/// <remarks>
/// 🔴 EVERY TEST HERE IS ABOUT A TEARDOWN HAPPENING TWICE OR HALF. Since W11 three callers
/// can ask: the ordinary path, a `finally` after an exception, and the last resort after a
/// failure on another thread. The release behind them talks to the iSCSI initiator, and a
/// second logout of a session that is gone comes back as a refusal a person reads as news.
/// None of this needs a device: the release is a function the test hands in.
/// </remarks>
public sealed class SingleReleaseTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    [Fact]
    public void NothingIsReleasedUntilSomebodyAsks()
    {
        int calls = 0;
        var release = new SingleRelease(() =>
        {
            calls++;
            return ReleaseOutcome.Success();
        });

        Assert.False(release.HasReleased);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void EveryCallerGetsTheOutcomeOfTheOneRelease()
    {
        int calls = 0;
        var release = new SingleRelease(() =>
        {
            calls++;
            return ReleaseOutcome.Success(["residue.one"]);
        });

        ReleaseOutcome first = release.Release();
        ReleaseOutcome second = release.Release();
        ReleaseOutcome third = release.Release();

        Assert.Equal(1, calls);
        Assert.Same(first, second);
        Assert.Same(first, third);
        Assert.True(release.HasReleased);
    }

    /// <summary>
    /// 🔴 A caller arriving during the release waits for it rather than returning early.
    /// </summary>
    /// <remarks>
    /// The case is a failure on another thread in the middle of the ordinary release. Its
    /// handler ends the process the moment it returns, so a caller that came back early
    /// would cut the teardown in half - the phantom disk this type exists to prevent.
    /// </remarks>
    [Fact]
    public async Task ACallerArrivingDuringTheReleaseWaitsForItsOutcome()
    {
        using var entered = new ManualResetEventSlim(false);
        using var mayFinish = new ManualResetEventSlim(false);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        int calls = 0;

        var release = new SingleRelease(() =>
        {
            Interlocked.Increment(ref calls);
            entered.Set();
            mayFinish.Wait(TimeSpan.FromSeconds(30), cancel);
            return ReleaseOutcome.Success();
        });

        Task<ReleaseOutcome> ordinary = Task.Run(release.Release, cancel);
        Assert.True(entered.Wait(Patience, cancel), "The ordinary release never started.");

        Task<ReleaseOutcome> lastResort = Task.Run(release.Release, TestContext.Current.CancellationToken);
        Task first = await Task.WhenAny(
            lastResort, Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));

        Assert.True(
            first != lastResort,
            "The second caller came back while the release was still running.");

        mayFinish.Set();

        ReleaseOutcome fromOrdinary = await ordinary;
        ReleaseOutcome fromLastResort = await lastResort;

        Assert.Same(fromOrdinary, fromLastResort);
        Assert.Equal(1, calls);
    }

    /// <summary>
    /// 🔴 A release that threw is a failure with its own words, and it is not tried again.
    /// </summary>
    [Fact]
    public void AReleaseThatThrowsBecomesAFailureAndIsNotTriedAgain()
    {
        int calls = 0;
        var release = new SingleRelease(() =>
        {
            calls++;
            throw new InvalidOperationException("the initiator went away");
        });

        ReleaseOutcome outcome = release.Release();
        ReleaseOutcome again = release.Release();

        Assert.False(outcome.Succeeded);
        Assert.Equal(ExitCode.Runtime, outcome.ExitCode);
        Assert.Equal(RunMessageKeys.ReleaseThrew, outcome.MessageKey);
        Assert.Contains(RunMessageKeys.ReleaseThrew, outcome.ResidueMessageKeys);
        Assert.Contains("the initiator went away", release.FailureDetail, StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), release.FailureDetail, StringComparison.Ordinal);

        Assert.Same(outcome, again);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void AReleaseThatWorkedLeavesNoFailureDetail()
    {
        var release = new SingleRelease(() => ReleaseOutcome.Success());

        release.Release();

        Assert.Empty(release.FailureDetail);
    }
}
