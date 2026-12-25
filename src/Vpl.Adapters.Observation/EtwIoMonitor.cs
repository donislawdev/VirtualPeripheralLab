using System.Runtime.Versioning;
using Vpl.Core.Observation;

namespace Vpl.Adapters.Observation;

/// <summary>
/// Listens to Windows through a real-time kernel trace session of its own: the ioMonitor of a run and the
/// deviceUse of a manual session, both in the glossary.
/// </summary>
/// <remarks>
/// 🔴 BUILT ON THE SYSTEM'S OWN CALLS, AS PROBE A2 MEASURED THEM - ADR-62 conditions 1 to 3. A session
/// with Microsoft-Windows-Kernel-File, read live with StartTrace, EnableTraceEx2, OpenTrace and
/// ProcessTrace, held every floor of the file session of M1 in six arms, and named every loss through
/// the session's statistics. Processes come from the System Process Provider in the same session
/// (<see cref="KernelEvents.SystemProcess"/> says why).
///
/// 🔴 ONE SESSION NAME PER MACHINE, UNDER THE RUN LOCK - ADR-67 point 4. A session with this name found
/// at start can only be an orphan of a run that was killed, because a living run holds the lock, so
/// it is stopped and started again (A2, arm R4). A manual session holds the same lock and uses the same name.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class EtwIoMonitor : IIoMonitor, IDeviceWatcher
{
    /// <summary>The session's name. Fixed, so that the next run finds an orphan.</summary>
    public const string SessionName = "VirtualPeripheralLab-IoMonitor";

    /// <summary>
    /// What a program that was running before the watch began is called. The kernel names only the ones that start
    /// later, and this part of the product may not ask about processes itself. Unset, such a program has no name.
    /// </summary>
    public Func<int, string?> NameOf { get; init; } = static _ => null;

    /// <summary>How long a start waits for a preparation that is still going on.</summary>
    private static readonly TimeSpan PreparationPatience = TimeSpan.FromSeconds(5);

    private readonly string name;
    private Task? preparation;

    /// <summary>The monitor every surface uses.</summary>
    public EtwIoMonitor()
        : this(SessionName)
    {
    }

    /// <summary>A monitor under another session name, for a probe that must not meet a real run.</summary>
    public EtwIoMonitor(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        this.name = name;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 🔴 THE FIRST QUESTION ABOUT A KIND OF EVENT TAKES THE SYSTEM UP TO A SECOND AND A HALF, and the
    /// answer is quick from then on. Asked by the decoder on the first process event, it left the queue
    /// unread while the session was at its busiest: 221 010 events waiting out of 262 144, and 26 000 to
    /// 451 000 dropped in four of eighteen runs on a machine that was building something else. Asked
    /// beforehand, the most that waited was 65 007 (2026-12-23, tools/sondy/a2-odbiorca/straty-monitora).
    /// </remarks>
    public void Prepare() => preparation ??= Task.Run(KernelSession.LearnTheKinds);

    /// <inheritdoc/>
    public IIoMonitorSession Start(IoMonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        WaitForThePreparation();
        return EtwIoMonitorSession.Begin(name, target);
    }

    /// <inheritdoc/>
    public IDeviceWatch Watch(string? volumeDeviceName)
    {
        WaitForThePreparation();
        return new EtwDeviceWatch(name, volumeDeviceName, NameOf);
    }

    private void WaitForThePreparation()
    {
        if (preparation is not null)
        {
            // WaitAny, because it does not throw what the preparation threw. Nothing is lost with it: the
            // decoder asks the same question again and reports what comes of it.
            _ = Task.WaitAny([preparation], PreparationPatience);
        }
    }
}

/// <summary>The kernel session of one run, from its start to the evidence it hands over.</summary>
[SupportedOSPlatform("windows")]
internal sealed class EtwIoMonitorSession : IIoMonitorSession
{
    private readonly Lock gate = new();
    private readonly MonitorEvidenceBuilder builder;
    private readonly KernelSession kernel;
    private MonitorEvidence? concluded;

    private EtwIoMonitorSession(string name, IoMonitorTarget target)
    {
        builder = new MonitorEvidenceBuilder(target.HostProcessId);
        kernel = KernelSession.Begin(name, new KernelFileJoin(target.VolumeDeviceName, builder));
    }

    /// <summary>Starts a session. Never throws: what went wrong is kept for the evidence.</summary>
    public static EtwIoMonitorSession Begin(string name, IoMonitorTarget target) => new(name, target);

    /// <inheritdoc/>
    public MonitorEvidence Stop(MonitorConclusion conclusion)
    {
        ArgumentNullException.ThrowIfNull(conclusion);

        lock (gate)
        {
            return concluded ??= builder.Conclude(kernel.Finish(), conclusion);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Stops the kernel session without the wait for the last events - the way out of an exception,
    /// an interruption or the last resort, where the evidence is not going to be read.
    /// </remarks>
    public void Dispose()
    {
        // The last resort may come here from another thread, while the application still runs.
        lock (gate)
        {
            kernel.Abandon();
        }
    }
}
