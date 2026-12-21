using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A run lock that gives the answers it is told and writes into the shared log.</summary>
/// <remarks>
/// "runLock:take" when taken, "runLock:letGo" when a held lock is let go of, "runLock:ask" when
/// asked - so a test can read whether the lock was asked about before the command was shown, taken
/// before the executor was asked for and let go of after the release.
/// </remarks>
/// <param name="answer">What a taking answers.</param>
/// <param name="detail">The system's words for CouldNotAsk.</param>
/// <param name="askAnswer">What a question answers, when it differs from a taking - another run got in between.</param>
internal sealed class ScriptedRunLock(
    EventLog log, RunLockAnswer answer = RunLockAnswer.Taken, string detail = "", RunLockAnswer? askAnswer = null)
    : IRunLock
{
    public RunLockTaking TryTake()
    {
        log.Add("runLock:take");
#pragma warning disable CA2000 // the answer carries it to the run under test, which lets it go
        return Answer(answer, new LetGo(log));
#pragma warning restore CA2000
    }

    public RunLockTaking Ask()
    {
        log.Add("runLock:ask");
#pragma warning disable CA2000 // it holds nothing to let go of
        return Answer(askAnswer ?? answer, new NothingToLetGo());
#pragma warning restore CA2000
    }

    private RunLockTaking Answer(RunLockAnswer given, IDisposable hold) => given switch
    {
        RunLockAnswer.Taken => RunLockTaking.Taken(hold),
        RunLockAnswer.NotNeeded => RunLockTaking.NotNeeded(),
        RunLockAnswer.HeldByAnotherRun => RunLockTaking.HeldByAnotherRun(),
        _ => RunLockTaking.CouldNotAsk(detail),
    };

    private sealed class LetGo(EventLog log) : IDisposable
    {
        public void Dispose() => log.Add("runLock:letGo");
    }

    private sealed class NothingToLetGo : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
