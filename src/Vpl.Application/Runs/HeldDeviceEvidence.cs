using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Runs;

/// <summary>What a held device showed by the moment its evidence closed.</summary>
/// <param name="Steps">Every timeline step, judged on the counters of its own period - ADR-59.</param>
/// <param name="Period">What the device did while the application ran, or null when none ran - ADR-66.</param>
internal sealed record HeldDeviceEvidence(
    ClosedEvidence Closed,
    RunInstant ClosedAt,
    IReadOnlyList<FaultStepEvidence> Steps,
    ApplicationPeriod? Period,
    char? DriveLetter,
    string? MountPath)
{
    /// <summary>The step last in force, so the report names the fault the device was behaving as.</summary>
    /// <remarks>
    /// Null when nothing fired, which is not the same as no fault having been asked for - the number
    /// of scheduled switches says which of those it was.
    /// </remarks>
    private FaultStepEvidence? LastFired => Steps.LastOrDefault(step => step.FiredAtBytes is not null);

    /// <summary>How many switches happened.</summary>
    /// <remarks>
    /// 🔴 ARMED MEANS A SWITCH ACTUALLY HAPPENED, NOT THAT ONE WAS ACCEPTED. Reporting acceptance under
    /// this name would say the device was made faulty whenever the scenario asked, including on every
    /// run whose thresholds the application never reached.
    /// </remarks>
    private int Fired => Closed.FiredAtBytes.Count(at => at >= 0);

    /// <summary>The hold as the report carries it, before anything is known about the release.</summary>
    /// <remarks>
    /// 🔴 WHICH EVIDENCE COUNTS DEPENDS ON THE FAULT, and the core answered it per step:
    /// silent-corruption refuses nothing by definition, so a run watching refusals would report the
    /// most thorough corruption imaginable as a fault that never fired.
    ///
    /// The counters here are the whole run's. Each step carries its own period's.
    /// </remarks>
    public DeviceHold ToHold(DeviceId device, IReadOnlyList<TimelineStep> timeline, FaultSchedule schedule)
    {
        FaultCounters counters = Closed.Counters;

        return new DeviceHold(
            Requested: true,
            device.Value,
            Created: true,
            LastFired?.FaultName,
            FaultArmed: Fired > 0,
            LastFired?.TookEffect ?? false,
            counters.RefusedOperations,
            counters.ServedOperations,
            counters.AlteredBytes,
            Closed.MediumReportedProtected,
            counters.DelayedOperations,
            counters.FrequencyCandidates,
            counters.FrequencyStrikes,
            counters.UnflushedBytes,
            counters.FlushedBytes,
            counters.FlushRequests,
            Closed.MediumBytesWritten,
            ScheduledSwitches: schedule.Entries.Count,
            FiredSwitches: Fired,
            FiredAtBytes: Closed.FiredAtBytes,
            Steps,
            DriveLetter,
            Released: false,

            // ⚠️ ASKED, NOT FIRED. A scenario naming a fault the device never reached still ASKED for
            // one, and a verdict engine told otherwise would judge the run as though the file had been
            // empty.
            ProofOf(anyFaultRequested: timeline.Any(step => step.IsCarriable)))
        {
            MountPath = MountPath,
            FaultFreeBytes = Closed.FaultFreeBytes,
            ApplicationPeriod = Period,
            EvidenceClosedAt = ClosedAt,
        };
    }

    /// <summary>What this run can show about the fault, in the shape judging reads.</summary>
    /// <remarks>
    /// 🔴 THE ROUTE IS Missing, AND THAT IS THE HONEST ANSWER RATHER THAN A PLACEHOLDER. A run arms a
    /// fault, hands the device to somebody else's application and reads counters afterwards - it never
    /// reads the medium back. data-integrity therefore reports blocked with "no verifying read", which
    /// is exactly what happened. NotNeeded would claim no read was owed, and for a rule that judges
    /// whatever the medium holds one always is.
    ///
    /// ⚠️ THE LAST STEP'S OWN PERIOD, NOT THE WHOLE RUN. A step of the same kind as an earlier one would
    /// otherwise inherit its refusals (ADR-59).
    /// </remarks>
    private FaultProof ProofOf(bool anyFaultRequested)
    {
        FaultStepEvidence? last = LastFired;
        FaultCounters period = last?.Counters ?? default;

        return new FaultProof(
            last?.FaultName,
            anyFaultRequested,
            Armed: Fired > 0,
            last?.TookEffect ?? false,
            period.RefusedOperations,
            DeliveredErrorCode: 0,
            ReadPath.Missing,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 0,

            // The shape of the evidence follows from the fault, because this path never chose an
            // instrument of its own.
            last is { } shape ? FaultProof.EvidenceFor(shape.Kind) : ProofEvidence.None,
            period.DelayedOperations,
            period.UnflushedBytes,
            period.FlushedBytes,
            period.FlushRequests);
    }
}
