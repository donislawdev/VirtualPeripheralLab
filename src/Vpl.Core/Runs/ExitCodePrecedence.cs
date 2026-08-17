namespace Vpl.Core.Runs;

/// <summary>
/// Collapses everything a run has to say into the single value continuous
/// integration reads.
/// </summary>
/// <remarks>
/// The exit code table says what each code means. It does not say which one holds
/// when several apply at once, and a run routinely satisfies more than one - a
/// fault that never reached the device, rules that could not be judged, an
/// assertion that broke. For somebody else's pipeline that gap is the difference
/// between red and green, so it is contract rather than implementation detail.
///
/// The rule: the winner is the code that says most strongly "do not draw
/// conclusions from this run".
///
/// This lives in one testable place rather than as a branch at the program exit.
/// A branch at the exit point quietly gives every new failure mode the generic
/// code, which is the failure this arrangement exists to avoid.
/// </remarks>
public static class ExitCodePrecedence
{
    public static ExitCode Resolve(RunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        // 1. A safety refusal. Nothing else matters once the tool declined to touch
        //    something, because the rest of the run did not happen.
        if (outcome.SecurityRefusal is { } refusal)
        {
            return refusal;
        }

        // 2. The tool broke, as opposed to the application under test. Reporting a
        //    verdict about somebody else's application would be a claim we cannot
        //    support.
        if (outcome.ToolFailure is { } failure)
        {
            return failure;
        }

        // 3. A requested fault never reached the device, so everything downstream is
        //    without content. A run that looks green here would be the worst shape of
        //    all: it proved nothing while appearing to prove everything.
        if (outcome.AnyFaultMissing)
        {
            return ExitCode.FaultNotInjected;
        }

        // 4. A raised rule broke. Continuous integration has to turn red on a proven
        //    failure, which is the whole point of raising a rule to an assertion.
        if (outcome.AssertionsFailed > 0)
        {
            return ExitCode.AssertionFailed;
        }

        // 5. Something could not be judged. Weaker than a proven failure, and it calls
        //    for a different repair - the environment rather than the application.
        if (outcome.RulesBlocked > 0)
        {
            return ExitCode.NotEvaluable;
        }

        // 6. Warnings also end here. A first contact with the tool must not turn every
        //    pipeline red, or the team switches the tool off instead of reading it.
        return ExitCode.Ok;
    }
}
