using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Runs;

/// <summary>What a timeline step that took effect did on the device, as a line both surfaces render.</summary>
/// <remarks>
/// 🔴 ONE PLACE FOR BOTH SURFACES. The command line says it in the sentence about the step and the
/// result card shows it beside the step's number, so the two cannot describe one step two ways.
///
/// The numbers are the step's OWN period (ADR-59), and they are the device's: Windows and every
/// other program count beside the application until the monitor can tell them apart (P7-0, B03).
/// Which number speaks for a fault is the core's answer (FaultProof.EvidenceFor), not a second
/// list kept here. Digits are invariant, never the machine's culture (D24).
/// </remarks>
public static class FaultStepEffect
{
    /// <summary>What the step did, or null when it did not take effect.</summary>
    /// <param name="step">The step, judged on its own period.</param>
    /// <param name="hold">The run's device, for the two faults whose evidence is the medium's state.</param>
    public static NarratorLine? Of(FaultStepEvidence step, DeviceHold hold)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (!step.TookEffect)
        {
            return null;
        }

        FaultCounters counters = step.Counters;

        NarratorLine effect = FaultProof.EvidenceFor(step.Kind) switch
        {
            // write-protect refuses nothing at the device: Windows turns the write away before a
            // command is sent, and the state read back is the evidence (FaultBehaviour).
            ProofEvidence.Refusal when step.Kind == FaultKind.WriteProtect =>
                NarratorLine.Of(RunMessageKeys.StepEffectReadOnly),
            ProofEvidence.Refusal =>
                NarratorLine.Of(RunMessageKeys.StepEffectRefused, Invariant(counters.RefusedOperations)),
            ProofEvidence.Content =>
                NarratorLine.Of(RunMessageKeys.StepEffectAltered, Invariant(counters.AlteredBytes)),
            ProofEvidence.Delay =>
                NarratorLine.Of(RunMessageKeys.StepEffectDelayed, Invariant(counters.DelayedOperations)),
            ProofEvidence.Loss => NarratorLine.Of(
                RunMessageKeys.StepEffectWithheld,
                Invariant(counters.UnflushedBytes),
                Invariant(counters.FlushedBytes),
                Invariant(counters.FlushRequests)),
            ProofEvidence.Space when hold.FaultState.FreeBytes is { } free =>
                NarratorLine.Of(RunMessageKeys.StepEffectFreeSpace, Invariant(free)),
            ProofEvidence.Absence => NarratorLine.Of(RunMessageKeys.StepEffectGone),
            _ => NarratorLine.Of(RunMessageKeys.StepEffectUnnamed),
        };

        // A frequency modifier claims a rate, and the rate is the pair - DeviceHold says why.
        return counters.FrequencyCandidates > 0
            ? NarratorLine.Of(
                RunMessageKeys.StepEffectWithStrikes,
                effect,
                Invariant(counters.FrequencyStrikes),
                Invariant(counters.FrequencyCandidates))
            : effect;
    }

    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);
}
