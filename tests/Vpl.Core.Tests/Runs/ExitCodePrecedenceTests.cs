using Vpl.Core;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Protects the order in which one run collapses into one number.
/// </summary>
/// <remarks>
/// The order is contract. Somebody else's pipeline turns red or green on it, so a
/// change here is a change to what the tool promises rather than a refactor.
///
/// The tests are written as pairs wherever two categories compete, because the
/// interesting failures are not "wrong code" but "right code for the wrong
/// reason" - a run where two things were true and the weaker one won.
/// </remarks>
public sealed class ExitCodePrecedenceTests
{
    private static RunOutcome Outcome(
        int requested = 1,
        int injected = 1,
        int assertionsFailed = 0,
        int blocked = 0,
        int passed = 0,
        ExitCode? security = null,
        ExitCode? tool = null) =>
        new()
        {
            FaultsRequested = requested,
            FaultsInjected = injected,
            AssertionsFailed = assertionsFailed,

            // A broken assertion is a broken rule, so the wider count can never be
            // the smaller one. Written as the maximum rather than as a parameter,
            // because no assertion here turns on the difference.
            RulesFailed = assertionsFailed,
            RulesBlocked = blocked,
            RulesPassed = passed,

            // Not a parameter, because no assertion here turns on it: the exit code
            // is decided by faults missing, assertions broken and rules blocked, and
            // a rule with nothing to judge is none of those. Stated so the record
            // stays complete rather than defaulted somewhere out of sight.
            RulesNotApplicable = 0,
            SecurityRefusal = security,
            ToolFailure = tool,
        };

    [Fact]
    public void EverythingWentWell_IsOk()
    {
        Assert.Equal(ExitCode.Ok, ExitCodePrecedence.Resolve(Outcome(passed: 9)));
    }

    [Fact]
    public void SecurityRefusal_BeatsEverythingElseAtOnce()
    {
        RunOutcome outcome = Outcome(
            requested: 3, injected: 0, assertionsFailed: 2, blocked: 5,
            security: ExitCode.UnsafeTarget, tool: ExitCode.Runtime);

        Assert.Equal(ExitCode.UnsafeTarget, ExitCodePrecedence.Resolve(outcome));
    }

    [Fact]
    public void ToolFailure_BeatsAnythingSaidAboutTheApplication()
    {
        // Reporting a verdict about somebody else's application while our own tool is
        // broken would be a claim we cannot support.
        RunOutcome outcome = Outcome(
            requested: 3, injected: 0, assertionsFailed: 2, blocked: 5,
            tool: ExitCode.Runtime);

        Assert.Equal(ExitCode.Runtime, ExitCodePrecedence.Resolve(outcome));
    }

    [Fact]
    public void MissingFault_BeatsBrokenAssertion()
    {
        // If the fault never reached the device, a broken assertion says nothing about
        // the application - it says something about our run.
        RunOutcome outcome = Outcome(requested: 2, injected: 1, assertionsFailed: 4);

        Assert.Equal(ExitCode.FaultNotInjected, ExitCodePrecedence.Resolve(outcome));
    }

    [Fact]
    public void MissingFault_BeatsBlockedRules()
    {
        RunOutcome outcome = Outcome(requested: 2, injected: 0, blocked: 7);

        Assert.Equal(ExitCode.FaultNotInjected, ExitCodePrecedence.Resolve(outcome));
    }

    [Fact]
    public void BrokenAssertion_BeatsBlockedRules()
    {
        // The chosen direction, and the one with a price. Continuous integration has to
        // turn red on a proven failure rather than on missing coverage.
        RunOutcome outcome = Outcome(assertionsFailed: 1, blocked: 5);

        Assert.Equal(ExitCode.AssertionFailed, ExitCodePrecedence.Resolve(outcome));
    }

    [Fact]
    public void BlockedRules_AloneEndTheRunAsNotEvaluable()
    {
        Assert.Equal(ExitCode.NotEvaluable, ExitCodePrecedence.Resolve(Outcome(blocked: 1)));
    }

    /// <summary>
    /// The price of putting a broken assertion above blocked rules, asserted rather
    /// than left as a comment.
    /// </summary>
    [Fact]
    public void RunThatLooksFullyJudged_StillReportsWhatWentUnexamined()
    {
        RunOutcome outcome = Outcome(assertionsFailed: 1, blocked: 5);

        // The single bit says "an assertion broke" and hides that five rules were never
        // judged. The outcome has to keep saying so, or the summary cannot name it and
        // the reader gets a true sentence with a false picture of scope.
        Assert.Equal(ExitCode.AssertionFailed, ExitCodePrecedence.Resolve(outcome));
        Assert.True(outcome.AnythingUnexamined);
        Assert.Equal(5, outcome.RulesBlocked);
    }

    [Fact]
    public void WalkingSkeleton_ProvesNothingAndSaysSo()
    {
        // The shape the first working command has to produce: a scenario asked for a
        // fault, nothing was built to inject it, so no rule could be judged either.
        RunOutcome outcome = Outcome(requested: 1, injected: 0, blocked: 9);

        Assert.Equal(ExitCode.FaultNotInjected, ExitCodePrecedence.Resolve(outcome));
        Assert.Equal(12, (int)ExitCodePrecedence.Resolve(outcome));
        Assert.True(outcome.AnyFaultMissing);
    }

    [Fact]
    public void HighestNumberDoesNotWin()
    {
        // The rejected mechanical rule would have let an interruption beat a safety
        // refusal. This test is the tombstone for it.
        RunOutcome outcome = Outcome(security: ExitCode.UnsafeTarget, tool: ExitCode.Interrupted);

        Assert.Equal(ExitCode.UnsafeTarget, ExitCodePrecedence.Resolve(outcome));
        Assert.True((int)ExitCode.Interrupted > (int)ExitCode.UnsafeTarget);
    }

    /// <summary>
    /// 🔴 ADR-57: an interruption sits after a safety refusal and a tool failure, and
    /// before everything else.
    /// </summary>
    /// <remarks>
    /// Every code the run can stop with, against both interruptions. The two halves that
    /// matter are the ends: a release that failed after Ctrl+C keeps 1, because the device
    /// stayed behind and 130 would say there is nothing to repair - and a run that would
    /// have ended 0, 10, 11 or 12 ends interrupted, because it did not finish.
    /// </remarks>
    [Theory]
    [InlineData(ExitCode.Ok, ExitCode.Interrupted, ExitCode.Interrupted)]
    [InlineData(ExitCode.AssertionFailed, ExitCode.Interrupted, ExitCode.Interrupted)]
    [InlineData(ExitCode.NotEvaluable, ExitCode.Interrupted, ExitCode.Interrupted)]
    [InlineData(ExitCode.FaultNotInjected, ExitCode.Interrupted, ExitCode.Interrupted)]
    [InlineData(ExitCode.Runtime, ExitCode.Interrupted, ExitCode.Runtime)]
    [InlineData(ExitCode.Data, ExitCode.Interrupted, ExitCode.Data)]
    [InlineData(ExitCode.UnsafeTarget, ExitCode.Interrupted, ExitCode.UnsafeTarget)]
    [InlineData(ExitCode.Ok, ExitCode.Terminated, ExitCode.Terminated)]
    [InlineData(ExitCode.FaultNotInjected, ExitCode.Terminated, ExitCode.Terminated)]
    [InlineData(ExitCode.Runtime, ExitCode.Terminated, ExitCode.Runtime)]
    public void AnInterruptionWinsOverEverythingButASafetyRefusalAndAToolFailure(
        ExitCode stop, ExitCode interruption, ExitCode expected)
    {
        Assert.Equal(expected, ExitCodePrecedence.WithInterruption(stop, interruption));
    }

    /// <summary>No interruption leaves the code exactly as it was.</summary>
    [Theory]
    [InlineData(ExitCode.Ok)]
    [InlineData(ExitCode.FaultNotInjected)]
    [InlineData(ExitCode.Runtime)]
    public void WithoutAnInterruptionTheCodeIsUntouched(ExitCode stop)
    {
        Assert.Equal(stop, ExitCodePrecedence.WithInterruption(stop, interruption: null));
    }

    /// <summary>
    /// A report somebody asked for and did not get is a tool failure (ADR-63): under a safety refusal
    /// and an earlier tool failure, over every verdict and over an interruption.
    /// </summary>
    [Theory]
    [InlineData(ExitCode.Ok, ExitCode.Io)]
    [InlineData(ExitCode.AssertionFailed, ExitCode.Io)]
    [InlineData(ExitCode.NotEvaluable, ExitCode.Io)]
    [InlineData(ExitCode.FaultNotInjected, ExitCode.Io)]
    [InlineData(ExitCode.Interrupted, ExitCode.Io)]
    [InlineData(ExitCode.Terminated, ExitCode.Io)]
    [InlineData(ExitCode.Runtime, ExitCode.Runtime)]
    [InlineData(ExitCode.Config, ExitCode.Config)]
    [InlineData(ExitCode.UnsafeTarget, ExitCode.UnsafeTarget)]
    [InlineData(ExitCode.InputRefused, ExitCode.InputRefused)]
    public void AnUnwrittenReportIsAToolFailure(ExitCode run, ExitCode expected)
    {
        Assert.Equal(expected, ExitCodePrecedence.WithReportNotWritten(run));
    }

    /// <summary>The names pipelines match on, spelled once for the help table and the JUnit report.</summary>
    [Theory]
    [InlineData(ExitCode.Ok, "OK")]
    [InlineData(ExitCode.Io, "IO")]
    [InlineData(ExitCode.SchemaTooNew, "SCHEMA_TOO_NEW")]
    [InlineData(ExitCode.NotEvaluable, "NOT_EVALUABLE")]
    [InlineData(ExitCode.FaultNotInjected, "FAULT_NOT_INJECTED")]
    public void TheContractNameIsUpperCaseWithUnderscores(ExitCode code, string name)
    {
        Assert.Equal(name, ExitCodeNames.Contract(code));
    }
}
