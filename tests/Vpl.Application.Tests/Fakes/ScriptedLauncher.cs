using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A launcher that plays a scripted application instead of starting a process.</summary>
/// <remarks>
/// The script runs where the application would - between the device being armed and the
/// evidence closing - so a test can make it end, fail, throw or be interrupted there.
/// </remarks>
internal sealed class ScriptedLauncher(EventLog log, Func<CancellationToken, LaunchOutcome> application) : IApplicationLauncher
{
    public LaunchOutcome StartAndWait(LaunchProfile profile, CancellationToken stop)
    {
        log.Add("app:start");
        LaunchOutcome outcome = application(stop);
        log.Add("app:end");
        return outcome;
    }

    public static ScriptedLauncher EndingWith(EventLog log, int code) =>
        new(log, _ => LaunchOutcome.Ran(code));
}
