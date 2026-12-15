using Xunit;

[assembly: AssemblyFixture(typeof(Vpl.Adapters.Iscsi.Tests.ThreadPoolHeadroom))]

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Gives this test process enough thread pool threads that tests holding threads on purpose
/// cannot starve the timers other tests measure with.
/// </summary>
/// <remarks>
/// 🔴 THIS ASSEMBLY BLOCKS POOL THREADS BY DESIGN. A switch held halfway through its arming, a
/// write held back by latency, a real child process keeping a pipe open - each parks a pool
/// thread for up to seconds, and the tests run side by side. The pool starts with one thread per
/// processor and adds more slowly, so on a small machine a 200 ms watch or a 100 ms delay can
/// wait for a thread until one of the held ones lets go.
///
/// Measured on a hosted 4-processor CI runner on 2026-12-14, twice: a switchboard test took
/// 4.0 and 4.2 seconds - its four-second patience running out - and the latency test 1.1 to 1.2
/// seconds - its one-second hold ending. Each stall ended exactly when a held thread came back,
/// which is what starvation looks like and a paused machine does not. Neither reproduced on the
/// owner's machine, which is several times faster.
///
/// The product does not need this: it runs one scenario at a time and its own waits are on
/// threads it owns. Only a test process running many held threads at once does.
/// </remarks>
public sealed class ThreadPoolHeadroom
{
    /// <summary>
    /// Pool threads ready without waiting for the pool to add them.
    /// </summary>
    /// <remarks>
    /// Well above what this assembly holds at once - a handful of tests in parallel, each holding
    /// two or three threads - and cheap, because a thread is created only when work arrives.
    /// </remarks>
    public const int Threads = 64;

    public ThreadPoolHeadroom()
    {
        ThreadPool.GetMinThreads(out int workers, out int completionPorts);

        if (!ThreadPool.SetMinThreads(Math.Max(workers, Threads), Math.Max(completionPorts, Threads)))
        {
            throw new InvalidOperationException(
                $"The thread pool refused a minimum of {Threads} threads, which the timing tests in this assembly rely on.");
        }
    }
}

/// <summary>The headroom is in place before any test runs.</summary>
public sealed class ThreadPoolHeadroomTests
{
    /// <summary>
    /// Fails when the assembly attribute that creates the fixture is removed - the timing tests
    /// would then pass on a fast machine and fail only on a small one.
    /// </summary>
    [Fact]
    public void ThePoolHasTheHeadroomTheTimingTestsNeed()
    {
        ThreadPool.GetMinThreads(out int workers, out int completionPorts);

        Assert.True(workers >= ThreadPoolHeadroom.Threads, $"Minimum worker threads is {workers}.");
        Assert.True(completionPorts >= ThreadPoolHeadroom.Threads, $"Minimum completion port threads is {completionPorts}.");
    }
}
