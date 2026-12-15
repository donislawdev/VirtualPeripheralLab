using System.Diagnostics;

namespace Vpl.Adapters.Iscsi;

/// <summary>What asking for the iSCSI initiator service came to.</summary>
internal enum InitiatorServiceStart
{
    /// <summary>It was running before this run asked, so this run changed nothing.</summary>
    AlreadyRunning,

    /// <summary>It was not running, this run started it, and it is running now.</summary>
    StartedByThisRun,

    /// <summary>It was still not running when the wait ran out.</summary>
    NotRunning,
}

/// <summary>
/// Starts the iSCSI initiator service only when it is not running, and says which it was.
/// </summary>
/// <remarks>
/// 🔴 THE ANSWER SAYS WHO STARTED IT, AND A RUN THAT FOUND IT RUNNING OWNS NOTHING.
/// The teardown tells the person "The iSCSI initiator service was started for this run
/// and is left running", a sentence about their own computer. It is true only when this
/// run started the service, so the service is asked about first and a run that found it
/// running claims nothing (OBS-125). Asking first also spares the start request on that
/// path, which is the usual one after the first run on a machine.
///
/// 🔴 THE WAIT IS THE POINT AND IT WAS MEASURED THE HARD WAY. Starting a service returns
/// as soon as the request is accepted, not when the service is ready. The first live run
/// of this adapter started the service, immediately asked the initiator to add a portal,
/// and got nothing - the service was still coming up. The symptom was maximally
/// misleading: the service ended up RUNNING, so every check afterwards looked healthy,
/// and the only trace was zero portals.
///
/// Pure in the same sense as <see cref="InitiatorSessionList"/>: the machine is behind
/// the delegates, so both answers can be tested without a service. The state is read in
/// English on every machine - sc.exe prints "STATE : 4  RUNNING" on a Polish Windows 11
/// too, measured 2026-09-03 beside the session list that IS translated.
/// </remarks>
internal static class InitiatorService
{
    /// <summary>How long to wait between two questions while the service comes up.</summary>
    internal static readonly TimeSpan PollStep = TimeSpan.FromMilliseconds(250);

    /// <summary>Asks, starts only when needed, and waits for the service to be running.</summary>
    /// <param name="query">The state of the service, as the exit code and output of a query.</param>
    /// <param name="start">Asks Windows to start the service.</param>
    /// <param name="timeout">How long the service may take to come up after it was asked.</param>
    /// <param name="pause">Waits between two questions.</param>
    internal static InitiatorServiceStart Start(
        Func<(int ExitCode, string Output)> query,
        Action start,
        TimeSpan timeout,
        Action<TimeSpan> pause)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(pause);

        if (IsRunning(query()))
        {
            return InitiatorServiceStart.AlreadyRunning;
        }

        start();

        // 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK. Time of day jumps - a machine
        // syncing at boot is the ordinary case, and QA machines are rebooted often - and
        // a jump backwards stretches this wait far past its limit while a jump forwards
        // ends it early. Neither failure looks like a clock problem: one reads as a
        // hang, the other as a device that never appeared.
        Stopwatch elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < timeout)
        {
            if (IsRunning(query()))
            {
                return InitiatorServiceStart.StartedByThisRun;
            }

            pause(PollStep);
        }

        return InitiatorServiceStart.NotRunning;
    }

    /// <summary>Whether one answer of the query says the service is running.</summary>
    internal static bool IsRunning((int ExitCode, string Output) answer) =>
        answer.ExitCode == 0
        && answer.Output is not null
        && answer.Output.Contains("RUNNING", StringComparison.Ordinal);
}
