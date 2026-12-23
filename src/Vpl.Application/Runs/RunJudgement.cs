using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Application.Runs;

/// <summary>Turns what a run recorded into its report: the verdicts, the counts and the code.</summary>
/// <remarks>
/// Everything a scenario asked for is known before the application starts, and everything that happened
/// only after it ended. So one of these is made per run, once the scenario is read, and every way the
/// run can end asks it for the same report.
/// </remarks>
/// <param name="raised">The rules the scenario raised to assertions.</param>
internal sealed class RunJudgement(
    DocumentNode document, ScenarioMeta? meta, IReadOnlyList<TimelineStep> timeline, IReadOnlyList<string> raised)
{
    /// <summary>The report of a run that ended with this hold and this launch.</summary>
    /// <remarks>
    /// Every rule in the catalogue gets a verdict, including the ones with nothing to say. Judging is a
    /// pure function over recorded evidence (architecture 5), and this is the only place the run
    /// touches it.
    /// </remarks>
    public RunReport Report(DeviceHold hold, LaunchStep launch, RunClockAnchor? startedAt)
    {
        // Every step judged, with or without a device. A run that held none still owes the report one
        // entry per step, each saying why nothing could carry it.
        IReadOnlyList<FaultStepEvidence> steps =
            hold.Created ? hold.Steps : FaultStepEvidence.Judge(timeline, evidence: null);

        var input = new VerdictInput
        {
            Steps = steps,
            Launch = launch,
            ApplicationPeriod = hold.ApplicationPeriod,
            EvidenceClosedAt = hold.EvidenceClosedAt,
            Monitor = hold.Files.Monitor,
            Medium = hold.Files.Medium,
        };

        IReadOnlyList<Verdict> verdicts = VerdictJudgement.Judge(input, raised);
        RunOutcome outcome = OutcomeOf(hold.FaultsInjected, verdicts);

        return new RunReport(
            launch.Stop ?? ExitCodePrecedence.Resolve(outcome), outcome, launch, hold, steps, verdicts, meta)
        {
            Clock = startedAt,
        };
    }

    /// <summary>What was asked for and what happened, in numbers.</summary>
    /// <remarks>
    /// 🔴 BOTH FAULT NUMBERS COUNT STEPS - ADR-59. Requested is every timeline step plus every stray
    /// "apply", injected is every step that took effect on its own counters.
    ///
    /// The rules are counted from the verdicts rather than stated, so the numbers and the list cannot
    /// disagree - ADR-39.
    /// </remarks>
    private RunOutcome OutcomeOf(int faultsInjected, IReadOnlyList<Verdict> verdicts) => new()
    {
        FaultsRequested = RequestedFaults.Count(document, timeline),
        FaultsInjected = faultsInjected,
        AssertionsFailed = verdicts.Count(verdict => verdict.BrokeAnAssertion),
        RulesFailed = verdicts.Count(verdict => verdict.Status == VerdictStatus.Failed),
        RulesBlocked = verdicts.Count(verdict => verdict.Status == VerdictStatus.Blocked),
        RulesPassed = verdicts.Count(verdict => verdict.Status == VerdictStatus.Passed),
        RulesNotApplicable = verdicts.Count(verdict => verdict.Status == VerdictStatus.NotApplicable),
    };
}
