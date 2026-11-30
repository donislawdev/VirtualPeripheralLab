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

    /// <summary>
    /// The code a run ends with once it was interrupted from outside - ADR-57.
    /// </summary>
    /// <remarks>
    /// 🔴 AFTER A SAFETY REFUSAL AND A TOOL FAILURE, BEFORE EVERYTHING ELSE. A release that
    /// failed after Ctrl+C left a device on the machine, and 130 would tell the person
    /// there is nothing to repair - so the tool failure keeps its code. Over 12, 10, 11 and
    /// 0 the interruption wins, because a run that did not finish proved nothing, and that
    /// is the strongest "do not draw conclusions" there is.
    ///
    /// A function of its own rather than a sixth field on the outcome, because the run
    /// learns about an interruption on a different path from the one that counts verdicts:
    /// it stops, and the code it stops with is the one this decides.
    /// </remarks>
    public static ExitCode WithInterruption(ExitCode code, ExitCode? interruption)
    {
        if (interruption is not { } interrupted)
        {
            return code;
        }

        return OutranksAnInterruption(code) ? code : interrupted;
    }

    /// <summary>Whether a code stands above an interruption and an unwritten report: a safety refusal or a tool failure.</summary>
    /// <remarks>
    /// Bands rather than members, the way ADR-14 reads them, so a code added inside a band later is
    /// judged with its band. One place for both callers, so the two can never rank differently.
    /// </remarks>
    private static bool OutranksAnInterruption(ExitCode code)
    {
        int value = (int)code;
        bool refusedForSafety = value is >= 20 and <= 29;
        bool toolFailed = value is >= 1 and <= 9;

        return refusedForSafety || toolFailed;
    }

    /// <summary>
    /// The code a run ends with when a report somebody asked for could not be written - ADR-63.
    /// </summary>
    /// <remarks>
    /// IO is a tool failure, so it takes the place ADR-14 gives tool failures: under a safety refusal,
    /// over everything else. A tool failure already there keeps its code, because it is the first thing
    /// that went wrong and the one whose repair comes first. Over 12, 10, 11, 0 and an interruption the
    /// unwritten report wins: a pipeline that asked for a file and did not get one must not go green on
    /// the strength of a run it cannot read.
    /// </remarks>
    public static ExitCode WithReportNotWritten(ExitCode code) =>
        OutranksAnInterruption(code) ? code : ExitCode.Io;
}
