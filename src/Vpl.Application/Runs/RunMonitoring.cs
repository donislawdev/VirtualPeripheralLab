using Vpl.Core.Observation;

namespace Vpl.Application.Runs;

/// <summary>The run's input-output monitor, from its start to the evidence it hands over - ADR-62, architecture 5e.</summary>
/// <remarks>
/// 🔴 CLOSED ON EVERY WAY OUT. A kernel session left running keeps its buffers in memory the system
/// cannot page out until the next run finds it as an orphan (A2, arm R4), so the session is closed by
/// the evidence on the ordinary path, by the scope that holds the device on an exception, and by the
/// last resort when the process ends. Closing twice is allowed: the session ignores the second.
///
/// 🔴 CLOSED BEFORE IT STARTED MEANS NEVER STARTED. The last resort runs on another thread and may
/// close this while the run's thread is about to start the session, and a session started after the
/// process was told to end would be left for the next run to find. The gate makes the two orders the
/// only ones there are.
///
/// A monitor that fails never stops the run. The port never throws, and what went wrong travels in
/// the evidence as a coverage reason.
/// </remarks>
internal sealed class RunMonitoring(IIoMonitor monitor) : IDisposable
{
    private readonly Lock gate = new();
    private IIoMonitorSession? session;
    private bool closed;

    /// <summary>Lets the monitor get ready while the device is being created.</summary>
    public void Prepare() => monitor.Prepare();

    /// <summary>Starts the session, once, unless the monitoring was closed first. A second call keeps the first session.</summary>
    public void Start(IoMonitorTarget target)
    {
        lock (gate)
        {
            if (!closed)
            {
                session ??= monitor.Start(target);
            }
        }
    }

    /// <summary>The evidence, or null when the monitor was never started.</summary>
    /// <remarks>Outside the gate: the stop waits for the session's last delivery, and the last resort must not wait for that.</remarks>
    public MonitorEvidence? Stop(MonitorConclusion conclusion)
    {
        IIoMonitorSession? started;

        lock (gate)
        {
            started = session;
        }

        return started?.Stop(conclusion);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        IIoMonitorSession? started;

        lock (gate)
        {
            closed = true;
            started = session;
        }

        started?.Dispose();
    }
}
