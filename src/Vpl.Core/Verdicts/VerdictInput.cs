using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Core.Verdicts;

/// <summary>Everything the rules are judged on, from the whole of one run - verdictInput in the glossary.</summary>
/// <remarks>
/// 🔴 EVERY STEP, NOT THE LAST ONE. Until 2026-12-22 the rules saw only the step in force when the run
/// ended, so a timeline of three faults was judged as though it had one, and the rules the other
/// two feed said there was nothing to judge (OBS-104).
///
/// Data and nothing else, so every verdict can be checked against recorded evidence without a device
/// (architecture 5).
/// </remarks>
public sealed record VerdictInput
{
    /// <summary>Every timeline step, judged on its own period.</summary>
    public required IReadOnlyList<FaultStepEvidence> Steps { get; init; }

    /// <summary>What became of the application.</summary>
    public required LaunchStep Launch { get; init; }

    /// <summary>What the device did while the application ran, or null when none ran.</summary>
    public ApplicationPeriod? ApplicationPeriod { get; init; }

    /// <summary>When the device's evidence closed, or null when it never did.</summary>
    public RunInstant? EvidenceClosedAt { get; init; }

    /// <summary>What the input-output monitor saw, or null when it was never started.</summary>
    public MonitorEvidence? Monitor { get; init; }

    /// <summary>What the device still held once it was plugged in again, or null when no application ran on a device.</summary>
    public MediumEvidence? Medium { get; init; }
}
