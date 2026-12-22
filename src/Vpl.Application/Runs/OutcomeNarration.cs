using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;

namespace Vpl.Application.Runs;

/// <summary>What a finished scenario run says about its faults and its verdicts.</summary>
internal static class OutcomeNarration
{
    /// <summary>Says what a run that went to its end came to.</summary>
    /// <remarks>
    /// 🔴 HOW MANY OF THE REQUESTED FAULTS TOOK EFFECT, AND WHY EACH OTHER ONE DID NOT - ADR-59,
    /// ADR-14. Code 12 says "some step did not work", and the sentence that goes with it has to say
    /// which, or the reader is sent looking through a file that may be fine.
    /// </remarks>
    public static void Say(INarrator narrator, RunReport report)
    {
        if (report.Hold.Created && report.Outcome.FaultsRequested > 0)
        {
            StepsThatTookEffect(narrator, report.Outcome, report.Steps, report.Hold);
        }

        narrator.Say(NarratorLine.Of(ClosingSentence(report.Outcome)));
        Rules(narrator, report.Verdicts);
    }

    /// <summary>The one sentence that says what the scenario's faults came to.</summary>
    /// <remarks>
    /// 🔴 THREE SENTENCES, ONE PER ANSWER. A run whose fault bit somebody's application must not be told
    /// it proved nothing, and neither must a scenario that asks for no fault, where nothing was meant to
    /// be proved.
    ///
    /// 🔴 THE SENTENCE ABOUT A FAULT SPEAKS OF THE DEVICE - B03, W14. The counters behind it hold
    /// formatting, the system's own writes and any other program as well as the application, so the
    /// sentence claims what the evidence carries and no more.
    ///
    /// A step the reader refused still counts as asked for (RequestedFaults), so a scenario whose
    /// every step was refused gets "proved nothing", never the sentence for a scenario that asked
    /// for no fault at all.
    /// </remarks>
    private static string ClosingSentence(RunOutcome outcome)
    {
        if (outcome.FaultsInjected > 0)
        {
            return ApplicationMessageKeys.FaultTookEffectOnTheDevice;
        }

        return outcome.FaultsRequested == 0
            ? ApplicationMessageKeys.ScenarioAsksForNoFault
            : ApplicationMessageKeys.ScenarioProvedNothing;
    }

    /// <summary>Says how many requested faults took effect, and one sentence for every step the device carried.</summary>
    /// <remarks>
    /// Refused steps get no second sentence here - the reader named each of them, with every
    /// reason, before the device existed. A step that took effect is said with what it did, in
    /// the line the result card shows beside it (FaultStepEffect), because a count alone does not
    /// tell a delay of one operation from a delay of a thousand.
    /// </remarks>
    private static void StepsThatTookEffect(
        INarrator narrator, RunOutcome outcome, IReadOnlyList<FaultStepEvidence> steps, DeviceHold hold)
    {
        long mediumBytesWritten = hold.MediumBytesWritten;

        narrator.Say(NarratorLine.Of(
            RunMessageKeys.StepsTookEffect, outcome.FaultsInjected, outcome.FaultsRequested));

        foreach (FaultStepEvidence step in steps)
        {
            string fault = step.FaultName ?? "-";
            string threshold = step.ThresholdBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";
            string firedAt = step.FiredAtBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";

            NarratorLine? line = step.Finding switch
            {
                FaultStepFinding.TookEffect when FaultStepEffect.Of(step, hold) is { } effect => NarratorLine.Of(
                    RunMessageKeys.StepTookEffect, step.Step, fault, effect),
                FaultStepFinding.ThresholdNotReached => NarratorLine.Of(
                    RunMessageKeys.StepThresholdNotReached, step.Step, fault, threshold,
                    mediumBytesWritten.ToString(CultureInfo.InvariantCulture)),
                FaultStepFinding.SwitchNotCompleted => NarratorLine.Of(
                    RunMessageKeys.StepSwitchNotCompleted, step.Step, fault, threshold),
                FaultStepFinding.ReplacedBeforeAnyOperation => NarratorLine.Of(
                    RunMessageKeys.StepReplacedBeforeAnyOperation, step.Step, fault, firedAt),
                FaultStepFinding.NoEffect => NarratorLine.Of(
                    RunMessageKeys.StepNoEffect, step.Step, fault, firedAt),
                FaultStepFinding.NotArmed => NarratorLine.Of(
                    RunMessageKeys.StepNotArmed, step.Step, fault),
                _ => null,
            };

            if (line is { } said)
            {
                narrator.Say(said);
            }
        }
    }

    /// <summary>Says what each rule came to, one line each, with the reason.</summary>
    /// <remarks>
    /// 🔴 ON THE DIAGNOSTIC CHANNEL AND BY NAME. The exit code carries one category and
    /// ADR-14 requires the summary to name the rest, or a run with one broken assertion
    /// and six unjudgeable rules reads as fully examined. The machine report carries the
    /// same finding in a form a pipeline can filter.
    ///
    /// Rules no injected fault feeds are NOT listed. They are the ordinary case on every
    /// run - most of the catalogue has nothing to say about one injected fault - and
    /// saying them would bury the ones that matter. A rule whose fault was injected and that
    /// still had nothing to judge is another matter: the person asked about it, and the reason
    /// is what to change.
    /// </remarks>
    private static void Rules(INarrator narrator, IReadOnlyList<Verdict> verdicts)
    {
        foreach (Verdict verdict in verdicts.Where(each => each.ReasonKey != VerdictReasons.NoFeedingFault))
        {
            narrator.Say(NarratorLine.Of(SentenceFor(verdict.Status), verdict.RuleName, ReasonOf(verdict)));
        }
    }

    /// <summary>The reason of a verdict, filled with what was measured, in the order the evidence lists it.</summary>
    public static NarratorLine ReasonOf(Verdict verdict) =>
        NarratorLine.Of(verdict.ReasonKey, [.. verdict.Evidence.Select(fact => fact.Value)]);

    private static string SentenceFor(VerdictStatus status) => status switch
    {
        VerdictStatus.Failed => ApplicationMessageKeys.RuleBroken,
        VerdictStatus.Passed => ApplicationMessageKeys.RuleKept,
        VerdictStatus.NotApplicable => ApplicationMessageKeys.RuleHadNothingToJudge,
        _ => ApplicationMessageKeys.RuleCouldNotBeJudged,
    };
}
