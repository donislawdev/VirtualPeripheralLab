using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A run lock that gives the answer it is told and writes into the shared log.</summary>
/// <remarks>
/// "runLock:take" when asked, "runLock:letGo" when a held lock is let go of - so a test can read
/// whether the lock was taken before the executor was asked for and let go of after the release.
/// </remarks>
internal sealed class ScriptedRunLock(EventLog log, RunLockAnswer answer = RunLockAnswer.Taken, string detail = "")
    : IRunLock
{
    public RunLockTaking TryTake()
    {
        log.Add("runLock:take");

        return answer switch
        {
            RunLockAnswer.Taken => RunLockTaking.Taken(new LetGo(log)),
            RunLockAnswer.NotNeeded => RunLockTaking.NotNeeded(),
            RunLockAnswer.HeldByAnotherRun => RunLockTaking.HeldByAnotherRun(),
            _ => RunLockTaking.CouldNotAsk(detail),
        };
    }

    private sealed class LetGo(EventLog log) : IDisposable
    {
        public void Dispose() => log.Add("runLock:letGo");
    }
}
