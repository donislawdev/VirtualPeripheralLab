using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Reading a scenario off the interface thread, without a window - W18, R11.
/// </summary>
/// <remarks>
/// A reader held on a gate stands in for a file on a share that does not answer. Nothing here
/// blocks on a task: the gates are plain events, and every answer is awaited with a limit.
/// </remarks>
public sealed class ScenarioReadingTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static readonly DeviceScreenOutcome Answer = new() { StatusKey = "scenario.status" };

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// 🔴 The call comes back while the file is still being read - the whole of R11.
    /// </summary>
    /// <remarks>
    /// Asked from the test's own thread, which stays busy with the test until the first await,
    /// so the reader cannot have run on it. Asked from a pool thread instead, that thread could
    /// pick the read up from its own queue the moment it returned, and the thread check would
    /// fail for no fault of the code.
    /// </remarks>
    [Fact]
    public async Task TheCallComesBackWhileTheFileIsStillBeingRead()
    {
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        int readerThread = -1;
        var reading = new ScenarioReading(_ =>
        {
            readerThread = Environment.CurrentManagedThreadId;
            started.Set();
            gate.Wait(Patience, Cancel);
            return Answer;
        });

        int askingThread = Environment.CurrentManagedThreadId;
        Task<DeviceScreenOutcome?> pending = reading.ReadAsync("slow.yaml");

        Assert.True(started.Wait(Patience, Cancel));
        Assert.False(pending.IsCompleted);
        Assert.NotEqual(askingThread, readerThread);
        Assert.True(reading.IsReading);

        gate.Set();

        Assert.Same(Answer, await pending.WaitAsync(Patience, Cancel));
        Assert.False(reading.IsReading);
    }

    /// <summary>
    /// 🔴 A later answer must never overtake an earlier one, so a second read is refused.
    /// </summary>
    [Fact]
    public async Task ASecondReadWhileOneIsUnderWayIsRefusedWithoutReading()
    {
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        int reads = 0;
        var reading = new ScenarioReading(_ =>
        {
            Interlocked.Increment(ref reads);
            started.Set();
            gate.Wait(Patience, Cancel);
            return Answer;
        });

        Task<DeviceScreenOutcome?> first = reading.ReadAsync("first.yaml");
        Assert.True(started.Wait(Patience, Cancel));

        Task<DeviceScreenOutcome?> second = reading.ReadAsync("second.yaml");

        Assert.True(second.IsCompleted);
        Assert.Null(await second);
        Assert.Equal(1, Volatile.Read(ref reads));

        gate.Set();
        Assert.Same(Answer, await first.WaitAsync(Patience, Cancel));
    }

    [Fact]
    public async Task AReadThatEndedLetsTheNextOneThrough()
    {
        int reads = 0;
        var reading = new ScenarioReading(_ =>
        {
            Interlocked.Increment(ref reads);
            return Answer;
        });

        Assert.Same(Answer, await reading.ReadAsync("one.yaml").WaitAsync(Patience, Cancel));
        Assert.Same(Answer, await reading.ReadAsync("two.yaml").WaitAsync(Patience, Cancel));
        Assert.Equal(2, reads);
    }

    /// <summary>A window closed while its file is read gets no answer to write into.</summary>
    [Fact]
    public async Task AnAbandonedScreenGetsNoAnswer()
    {
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var reading = new ScenarioReading(_ =>
        {
            started.Set();
            gate.Wait(Patience, Cancel);
            return Answer;
        });

        Task<DeviceScreenOutcome?> pending = reading.ReadAsync("slow.yaml");
        Assert.True(started.Wait(Patience, Cancel));

        reading.Abandon();
        gate.Set();

        Assert.Null(await pending.WaitAsync(Patience, Cancel));
        Assert.False(reading.IsReading);
    }

    [Fact]
    public async Task AnAbandonedScreenStartsNoRead()
    {
        int reads = 0;
        var reading = new ScenarioReading(_ =>
        {
            Interlocked.Increment(ref reads);
            return Answer;
        });

        reading.Abandon();

        Assert.Null(await reading.ReadAsync("any.yaml").WaitAsync(Patience, Cancel));
        Assert.Equal(0, reads);
    }

    /// <summary>The status line says the read is under way, and the settled sentence otherwise.</summary>
    [Fact]
    public async Task TheStatusLineSaysAReadIsUnderWayOnlyWhileItIs()
    {
        using var started = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var reading = new ScenarioReading(_ =>
        {
            started.Set();
            gate.Wait(Patience, Cancel);
            return Answer;
        });

        Assert.Equal("settled", reading.StatusKey("settled"));

        Task<DeviceScreenOutcome?> pending = reading.ReadAsync("slow.yaml");
        Assert.True(started.Wait(Patience, Cancel));
        Assert.Equal(UiStrings.ReadingScenario, reading.StatusKey("settled"));

        gate.Set();
        await pending.WaitAsync(Patience, Cancel);
        Assert.Equal("settled", reading.StatusKey("settled"));
    }

    /// <summary>Without a seam the screen model answers, exactly as both screens used to call it.</summary>
    [Fact]
    public async Task TheDefaultReaderIsTheScreenModel()
    {
        var reading = new ScenarioReading();

        DeviceScreenOutcome? outcome = await reading.ReadAsync("   ").WaitAsync(Patience, Cancel);

        Assert.Equal(UiStrings.NothingLoadedYet, outcome?.StatusKey);
    }
}
