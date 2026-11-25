using Vpl.Core;
using Vpl.Core.Verdicts;

namespace Vpl.Gui;

/// <summary>One fact about a finished run: what it is, and its value, both ready to show.</summary>
/// <remarks>
/// A record of its own rather than the device plan's row, although both have a field and a
/// value and one template draws both. The plan's row is a glossary term, and borrowing it for
/// facts that are not part of any device plan would teach the type a second meaning.
/// </remarks>
public sealed record RunFactRow(string Field, string Value);

/// <summary>One rule's verdict as the run screen lists it.</summary>
/// <param name="Status">What the rule came out as.</param>
/// <param name="RuleName">The rule's catalogue name, never translated.</param>
/// <param name="Reason">Why, already in the screen's language. Empty when there is nothing to add.</param>
public sealed record VerdictRow(VerdictStatus Status, string RuleName, string Reason);

/// <summary>Everything the result card shows, already in the screen's language.</summary>
/// <param name="Tone">Which verdict colour and mark the headline wears - see <see cref="RunScreenModel.ToneOf"/>.</param>
public sealed record RunResultModel(
    VerdictStatus Tone,
    string Headline,
    string Explanation,
    IReadOnlyList<RunFactRow> Facts,
    IReadOnlyList<VerdictRow> Verdicts);

/// <summary>
/// What the run screen shows, worked out without a window - the interface rule that a screen
/// holds state and hands the thinking to a type that can be called without the toolkit.
/// </summary>
public static class RunScreenModel
{
    /// <summary>
    /// The verdict colour and mark the whole run's headline wears.
    /// </summary>
    /// <remarks>
    /// 🔴 RED ONLY FOR A FAILURE THAT WAS PROVEN, and that is the point of the mapping. Exit code
    /// 10 is the one that says the application under test broke a rule raised to an assertion -
    /// the one a person must go and fix in their own program. Every other code that is not 0
    /// says "draw no conclusion from this run": the tool failed, the file was wrong, a fault did
    /// not take, the run was stopped. Painting those red would tell somebody their application
    /// failed when nobody found out whether it did, so they wear the blocked amber and its "!".
    /// Green is 0 alone. Grey never appears here: a run always says something.
    ///
    /// The order of precedence between codes (verdict catalogue section 8) is decided where the
    /// code is chosen. This only reads the code that won.
    /// </remarks>
    public static VerdictStatus ToneOf(ExitCode code) => code switch
    {
        ExitCode.Ok => VerdictStatus.Passed,
        ExitCode.AssertionFailed => VerdictStatus.Failed,
        _ => VerdictStatus.Blocked,
    };

    /// <summary>
    /// The headline and the sentence under it for a finished run.
    /// </summary>
    /// <remarks>
    /// A run with no application is its own case whatever code it ended with, because that run
    /// was never going to inject anything: it read the scenario and said what it could prove.
    /// Telling such a person that "a fault was not injected" would be true and would read as a
    /// failure of something they never asked for. Only a code that says the reading itself went
    /// wrong (the file, the tool, a refusal) keeps its own headline.
    /// </remarks>
    public static (string Headline, string Explanation) HeadlineKeysOf(ExitCode code, bool launchRequested) => code switch
    {
        ExitCode.Ok when !launchRequested => (UiStrings.RunReadOnlyHeadline, UiStrings.RunReadOnlyExplanation),
        ExitCode.NotEvaluable or ExitCode.FaultNotInjected when !launchRequested
            => (UiStrings.RunReadOnlyHeadline, UiStrings.RunReadOnlyExplanation),
        ExitCode.Ok => (UiStrings.RunOkHeadline, UiStrings.RunOkExplanation),
        ExitCode.AssertionFailed => (UiStrings.RunAssertionFailedHeadline, UiStrings.RunAssertionFailedExplanation),
        ExitCode.NotEvaluable => (UiStrings.RunNotEvaluableHeadline, UiStrings.RunNotEvaluableExplanation),
        ExitCode.FaultNotInjected => (UiStrings.RunFaultNotInjectedHeadline, UiStrings.RunFaultNotInjectedExplanation),
        ExitCode.Interrupted => (UiStrings.RunInterruptedHeadline, UiStrings.RunInterruptedExplanation),
        ExitCode.Terminated => (UiStrings.RunTerminatedHeadline, UiStrings.RunTerminatedExplanation),
        ExitCode.UnsafeTarget or ExitCode.LaunchRefused or ExitCode.InputRefused
            => (UiStrings.RunRefusedHeadline, UiStrings.RunRefusedExplanation),
        ExitCode.Config or ExitCode.SchemaTooNew => (UiStrings.RunScenarioWrongHeadline, UiStrings.RunScenarioWrongExplanation),
        ExitCode.Data => (UiStrings.RunNotPossibleHeadline, UiStrings.RunNotPossibleExplanation),
        _ => (UiStrings.RunToolFailedHeadline, UiStrings.RunToolFailedExplanation),
    };
}
