namespace Vpl.Gui;

/// <summary>
/// Reads a scenario off the interface thread for one screen, one read at a time.
/// </summary>
/// <remarks>
/// 🔴 BOTH DEVICE SCREENS READ THE FILE ON THE INTERFACE THREAD UNTIL W18 (R11), in the
/// constructor and on every load. A local file takes milliseconds. A path on a share the
/// machine cannot reach is a network connection, and the threat model quotes a foreign
/// measurement of about 21 seconds for one existence check against an unreachable host
/// (section 5a) - a window frozen that long says nothing about why, and Windows offers to
/// end it.
///
/// ONE READ AT A TIME. A later answer arriving before an earlier one would show the plan of a
/// file the path no longer names, so a second read asked for while one is under way is
/// refused. The screens keep the path field open during a read, because a pause in typing
/// starts one, and <see cref="SettledRead"/> has the read under way read the field again
/// when it ends and finds it changed.
///
/// AN ABANDONED READ ANSWERS NOTHING. A window closed while its file is still being read
/// has no screen left for the answer, and nothing is held yet, so the answer is dropped
/// rather than written into a window that has gone.
///
/// ⚠️ WHAT THIS DOES NOT DO: keep the read off the network. A path on a share is still
/// opened - the threat model's guard for recognising a remote path before opening it does
/// not exist yet (section 11, A2). This moves the wait off the screen and nothing more.
///
/// It touches no WPF type, so it is testable without a desktop.
///
/// GENERIC OVER WHAT A SCREEN WANTS FROM THE FILE since the run screen, which keeps the document
/// itself to run rather than a device plan. Everything above is about the waiting, and the
/// waiting is the same whatever is read.
/// </remarks>
/// <typeparam name="TOutcome">What the screen gets back from one read.</typeparam>
public class ScenarioReading<TOutcome>
    where TOutcome : class
{
    private readonly Func<string?, TOutcome> read;
    private int underWay;
    private volatile bool abandoned;

    /// <summary>Reads through the given function - the screen's model, or a slow file in a test.</summary>
    public ScenarioReading(Func<string?, TOutcome> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        this.read = read;
    }

    /// <summary>Whether a read is under way, so inputs go inert and the status line says so.</summary>
    public bool IsReading => Volatile.Read(ref this.underWay) == 1;

    /// <summary>The sentence for the status line: reading while a read is under way, otherwise the settled one.</summary>
    /// <param name="settledKey">What the last finished read, or the screen itself, has to say.</param>
    public string StatusKey(string settledKey) => this.IsReading ? UiStrings.ReadingScenario : settledKey;

    /// <summary>
    /// Reads the scenario at that path on a pool thread and hands the answer back to the caller's
    /// context - the interface thread, when a window asks.
    /// </summary>
    /// <returns>
    /// The answer, or null when a read was already under way or the screen was abandoned first.
    /// </returns>
    public async Task<TOutcome?> ReadAsync(string? path)
    {
        if (this.abandoned || Interlocked.CompareExchange(ref this.underWay, 1, 0) != 0)
        {
            return null;
        }

        try
        {
            TOutcome outcome = await Task.Run(() => this.read(path)).ConfigureAwait(true);
            return this.abandoned ? null : outcome;
        }
        finally
        {
            Volatile.Write(ref this.underWay, 0);
        }
    }

    /// <summary>Drops whatever a read under way will answer. Called when the screen closes.</summary>
    public void Abandon() => this.abandoned = true;
}

/// <summary>Reads a scenario off the interface thread for the two device screens.</summary>
public sealed class ScenarioReading : ScenarioReading<DeviceScreenOutcome>
{
    /// <summary>Reads through the model both device screens share.</summary>
    public ScenarioReading()
        : base(DeviceScreenModel.Read)
    {
    }

    /// <summary>Reads through the given function - a seam for tests that need a slow file.</summary>
    public ScenarioReading(Func<string?, DeviceScreenOutcome> read)
        : base(read)
    {
    }
}
