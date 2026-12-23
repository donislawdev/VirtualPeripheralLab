using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>
/// The component that listens to the system's file and process events during a run - ioMonitor in
/// the glossary.
/// </summary>
/// <remarks>
/// Defined by the core and carried out by an adapter, like the device executor and the launcher.
/// The adapter steers the kernel session and decodes its events, and everything that decides
/// anything - which processes are the application's, what a file went through, whether the view
/// is whole - is <see cref="MonitorEvidenceBuilder"/>, a pure function a test drives without a
/// system (architecture 5e).
///
/// 🔴 IT NEVER STOPS A RUN. A monitor that cannot start says so in its evidence and the run goes on,
/// because the device's own evidence stands without it (ADR-62).
/// </remarks>
public interface IIoMonitor
{
    /// <summary>Begins, beside the caller, whatever a start would otherwise wait for. Returns at once.</summary>
    /// <remarks>
    /// Asked when the run begins to create its device, which takes seconds. A start that was not
    /// prepared sees the same events and has more to catch up with on a busy machine.
    /// </remarks>
    void Prepare();

    /// <summary>Starts listening. Never throws: a session that could not start answers so when stopped.</summary>
    IIoMonitorSession Start(IoMonitorTarget target);
}

/// <summary>One listening session, from its start to the evidence it hands over.</summary>
/// <remarks>
/// 🔴 DISPOSING STOPS THE KERNEL SESSION ON EVERY WAY OUT - architecture 5e, ADR-57. The ordinary path
/// calls <see cref="Stop"/> after the release and gets the evidence. An exception, an interruption
/// or the last resort only dispose, and a session left behind by a process killed outright is an
/// orphan the next run stops under the run lock.
/// </remarks>
public interface IIoMonitorSession : IDisposable
{
    /// <summary>Stops listening, waits for the last events to arrive and says what was seen.</summary>
    /// <remarks>Asked once. A session already disposed answers with what it had.</remarks>
    MonitorEvidence Stop(MonitorConclusion conclusion);
}

/// <summary>What the monitor is pointed at.</summary>
/// <param name="VolumeDeviceName">
/// The kernel's name of our volume (`\Device\HarddiskVolume7`), or null when the device has none and
/// only the application's tree can be followed.
/// </param>
/// <param name="HostProcessId">
/// The process holding the run. The application is one of its children, picked out at the end.
/// </param>
public sealed record IoMonitorTarget(string? VolumeDeviceName, int HostProcessId);

/// <summary>What the run knows about itself that the monitor needs to say what it saw.</summary>
/// <param name="Launched">The application's own process and the two instants around it, or null when none was started.</param>
/// <param name="EvidenceClosedAt">When the device's evidence closed.</param>
/// <param name="ReleasedAt">When the device was released.</param>
public sealed record MonitorConclusion(LaunchedProcess? Launched, RunInstant EvidenceClosedAt, RunInstant ReleasedAt);

/// <summary>What the session itself knows about how well it listened.</summary>
/// <param name="StartedAt">When it started listening, or null when it never did.</param>
/// <param name="StoppedAt">When it stopped, or null when it never started.</param>
/// <param name="EventsLost">Events lost, from the session's own statistics.</param>
/// <param name="BuffersLost">Buffers lost, from the session's own statistics.</param>
/// <param name="Reasons">What the session found wrong with its own view, in any order.</param>
public sealed record MonitorSessionFacts(
    RunInstant? StartedAt,
    RunInstant? StoppedAt,
    long EventsLost,
    long BuffersLost,
    IReadOnlyCollection<MonitorCoverageReason> Reasons)
{
    /// <summary>What the system said about a session that did not start or did not read, in its own words. Empty when nothing.</summary>
    public string Problem { get; init; } = string.Empty;
}
