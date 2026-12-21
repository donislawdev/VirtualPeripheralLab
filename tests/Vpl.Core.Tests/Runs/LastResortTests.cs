using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// The release a holder leaves behind for a failure it will not survive.
/// </summary>
/// <remarks>
/// 🔴 EVERY ASSERTION HERE IS ABOUT A REAL DISK STAYING ATTACHED. The create screen
/// releases what it holds while it is still on screen, which covers every ordinary way
/// of leaving. It cannot cover a failure nothing catches, where the process ends and the
/// close never happens - and that is the case this type exists for.
///
/// ⚠️ THE REGISTRATION IS PROCESS WIDE, so every test that touches it lives in THIS class
/// and nowhere else. Tests within a class run one after another. Classes do not. A second
/// class reaching for the same registration would pass alone and fail at random beside
/// this one, which is the worst failure a suite can have.
/// </remarks>
public sealed class LastResortTests
{
    public LastResortTests() => LastResort.Forget();

    [Fact]
    public void WithNothingHeldThereIsNothingToRelease()
    {
        Assert.False(LastResort.IsHoldingSomething);
        Assert.Empty(LastResort.Release());
    }

    [Fact]
    public void TheRegisteredReleaseRunsAndItsSentencesComeBack()
    {
        var ran = false;

        LastResort.Register(() =>
        {
            ran = true;
            return ["released", "one thing left over"];
        });

        Assert.True(LastResort.IsHoldingSomething);

        IReadOnlyList<string> said = LastResort.Release();

        // 🔴 ASSERTED ON THE ACTION HAVING RUN, not only on what came back. A release
        // that returned the right sentences without letting go of anything would satisfy
        // every assertion about the text and leave the device attached.
        Assert.True(ran, "The registered release never ran, so nothing was let go of.");
        Assert.Equal(2, said.Count);
        Assert.Equal("released", said[0]);
    }

    /// <summary>
    /// 🔴 A RELEASE THAT THROWS IS REPORTED, NEVER RETHROWN. This is the whole contract.
    /// </summary>
    /// <remarks>
    /// It runs while a failure is already being handled. An exception escaping from here
    /// would replace a report about one problem with a crash about another, and the
    /// device would still be attached.
    /// </remarks>
    [Fact]
    public void AReleaseThatThrowsComesBackAsASentenceRatherThanAsAnException()
    {
        LastResort.Register(() => throw new InvalidOperationException("the initiator refused"));

        IReadOnlyList<string> said = LastResort.Release();

        // The system's own words travel back. "It failed" and "it failed because the
        // initiator refused" are two different repairs.
        Assert.Single(said);
        Assert.Contains("initiator refused", said[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// A registration withdrawn does not run, because holding nothing is the normal state.
    /// </summary>
    /// <remarks>
    /// A registration left standing after the device is gone would run on the next
    /// failure and report a release nobody needed - a false statement about the machine,
    /// in the one place a person is least able to check it.
    /// </remarks>
    [Fact]
    public void AWithdrawnReleaseDoesNotRun()
    {
        var ran = false;
        LastResort.Register(() => { ran = true; return []; });

        LastResort.Forget();

        Assert.False(LastResort.IsHoldingSomething);
        Assert.Empty(LastResort.Release());
        Assert.False(ran, "A release that had been withdrawn ran anyway.");
    }

    /// <summary>
    /// 🔴 RELEASING TWICE RUNS THE ACTION ONCE. The second call has nothing to let go of.
    /// </summary>
    /// <remarks>
    /// Both handlers can fire for one failure - the dispatcher sees it and the runtime
    /// sees it on the way out. A release that ran twice would ask the initiator to log
    /// out of a session that is already gone and report the second refusal as though it
    /// were news.
    /// </remarks>
    [Fact]
    public void ReleasingTwiceRunsTheRegisteredActionOnlyOnce()
    {
        var times = 0;
        LastResort.Register(() => { times++; return ["released"]; });

        LastResort.Release();
        IReadOnlyList<string> second = LastResort.Release();

        Assert.Equal(1, times);
        Assert.Empty(second);
    }

    [Fact]
    public void RegisteringNothingIsRefusedRatherThanStored()
    {
        Assert.Throws<ArgumentNullException>(() => LastResort.Register(null!));
    }

    /// <summary>
    /// 🔴 OBS-108: A RELEASE ASKED FOR WHILE A DEVICE IS BEING CREATED WAITS FOR THE CREATION, tells
    /// the holder to go no further, and runs the release registered when creation answered.
    /// </summary>
    /// <remarks>
    /// Before OBS-108 this release found nothing registered, returned at once, and the process
    /// ended with whatever the storage layer had built still attached.
    /// </remarks>
    [Fact]
    public void AReleaseDuringACreationWaitsForItStopsWhatFollowsAndRunsWhatItRegistered()
    {
        var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var stopAsked = new ManualResetEventSlim();
        using var inScope = new ManualResetEventSlim();

        var creator = new Thread(() =>
        {
            using (LastResort.CreationUnderWay(() => { order.Enqueue("stop"); stopAsked.Set(); }))
            {
                inScope.Set();

                // The storage layer answers only after the release has started waiting. No
                // assertion on this thread: one failing here would end the test host, not the test.
                _ = stopAsked.Wait(TimeSpan.FromSeconds(10));
                order.Enqueue("created");
                LastResort.Register(() => { order.Enqueue("released"); return ["released"]; });
            }
        });

        creator.Start();
        Assert.True(inScope.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        IReadOnlyList<string> said = LastResort.Release(TimeSpan.FromSeconds(10));
        creator.Join();

        Assert.Equal(["stop", "created", "released"], order.ToArray());
        Assert.Equal(["released"], said);
        Assert.False(LastResort.IsHoldingSomething, "The release taken by the wait was left registered to run again.");
    }

    /// <summary>A creation that ends without a device lets the waiting release go with nothing to do.</summary>
    [Fact]
    public void ACreationThatEndsWithoutADeviceEndsTheWaitWithNothingToRelease()
    {
        using var inScope = new ManualResetEventSlim();
        using var stopAsked = new ManualResetEventSlim();

        var creator = new Thread(() =>
        {
            using (LastResort.CreationUnderWay(stopAsked.Set))
            {
                inScope.Set();
                _ = stopAsked.Wait(TimeSpan.FromSeconds(10));
            }
        });

        creator.Start();
        Assert.True(inScope.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        long started = Environment.TickCount64;
        IReadOnlyList<string> said = LastResort.Release(TimeSpan.FromSeconds(30));
        long waited = Environment.TickCount64 - started;
        creator.Join();

        Assert.Empty(said);
        Assert.True(waited < 10_000, $"The release waited {waited} ms for a creation that had already ended.");
    }

    /// <summary>
    /// 🔴 THE CREATING THREAD ITSELF NEVER WAITS. A failure nothing caught on that thread reports
    /// from it, and the creation it would wait for is the one that just failed.
    /// </summary>
    [Fact]
    public void TheCreatingThreadDoesNotWaitForItself()
    {
        using IDisposable underWay = LastResort.CreationUnderWay();

        long started = Environment.TickCount64;
        IReadOnlyList<string> said = LastResort.Release(TimeSpan.FromSeconds(30));

        Assert.Empty(said);
        Assert.True(Environment.TickCount64 - started < 10_000, "The creating thread waited for its own creation.");
    }

    /// <summary>A creation that never answers is waited for no longer than the patience given.</summary>
    [Fact]
    public void TheWaitForACreationIsBounded()
    {
        using var inScope = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();

        var creator = new Thread(() =>
        {
            using (LastResort.CreationUnderWay())
            {
                inScope.Set();
                _ = done.Wait(TimeSpan.FromSeconds(30));
            }
        });

        creator.Start();
        Assert.True(inScope.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        long started = Environment.TickCount64;
        IReadOnlyList<string> said = LastResort.Release(TimeSpan.FromMilliseconds(300));
        long waited = Environment.TickCount64 - started;

        done.Set();
        creator.Join();

        Assert.Empty(said);
        Assert.InRange(waited, 250, 10_000);
    }
}
