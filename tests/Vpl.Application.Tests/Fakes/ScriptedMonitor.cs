using Vpl.Core.Observation;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A monitor that hands back the evidence it is told and writes into the shared log.</summary>
/// <remarks>
/// "monitor:prepare" when the run lets it get ready, "monitor:start" when a session starts, "monitor:stop" when the evidence is asked for and
/// "monitor:dispose" when the session is closed - so a test can read the monitor's place in the run
/// against the layout, the arming, the application and the release.
/// </remarks>
internal sealed class ScriptedMonitor(EventLog log, MonitorEvidence? evidence = null) : IIoMonitor
{
    private readonly EventLog log = log;
    private readonly MonitorEvidence? evidence = evidence;

    /// <summary>What the run asked the monitor to watch, or null before it asked.</summary>
    public IoMonitorTarget? Target { get; private set; }

    /// <summary>What the run told the monitor when it asked for the evidence, or null before it did.</summary>
    public MonitorConclusion? Conclusion { get; private set; }

    /// <summary>Evidence of a monitor that saw everything and an application that wrote one file.</summary>
    public static MonitorEvidence Complete(ApplicationOnDevice? onDevice = null) =>
        new(MonitorCoverage.Complete, [], 0, 0, default, default, [], [], 0, new OutsideDeviceActivity(0, 0, 0))
        {
            OnDevice = onDevice ?? new ApplicationOnDevice(4096, 512, 1, 0, 1),
        };

    /// <summary>Evidence of a monitor that saw less than everything, with the system's words.</summary>
    public static MonitorEvidence Short(MonitorCoverage coverage, string problem, params MonitorCoverageReason[] reasons) =>
        new(coverage, reasons, 0, 0, null, null, [], [], 0, new OutsideDeviceActivity(0, 0, 0)) { Problem = problem };

    public void Prepare() => log.Add("monitor:prepare");

    public IIoMonitorSession Start(IoMonitorTarget target)
    {
        log.Add("monitor:start");
        Target = target;
        return new Session(this);
    }

    private sealed class Session(ScriptedMonitor owner) : IIoMonitorSession
    {
        public MonitorEvidence Stop(MonitorConclusion conclusion)
        {
            owner.log.Add("monitor:stop");
            owner.Conclusion = conclusion;
            return owner.evidence ?? Complete();
        }

        public void Dispose() => owner.log.Add("monitor:dispose");
    }
}
