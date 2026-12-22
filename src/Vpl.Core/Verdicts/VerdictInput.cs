using Vpl.Core.Devices;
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

    /// <summary>What reading the medium back showed.</summary>
    public MediumReading Medium { get; init; } = MediumReading.NotMade;
}

/// <summary>What reading the medium back showed, compared with what was put there.</summary>
/// <param name="Path">How the read travelled, which decides whether it can be believed.</param>
/// <param name="DifferingBytes">How many bytes came back other than they were written.</param>
/// <param name="Offset">Where the compared range starts.</param>
/// <param name="Length">How long it is.</param>
public readonly record struct MediumReading(ReadPath Path, long DifferingBytes, long Offset, long Length)
{
    /// <summary>Nothing read the medium back.</summary>
    /// <remarks>
    /// 🔴 Missing, NOT NotNeeded, and that is what a run has today: it hands the device to somebody
    /// else's application and reads counters afterwards. NotNeeded would claim no read was owed, and
    /// for a rule that judges whatever the medium holds one always is.
    /// </remarks>
    public static MediumReading NotMade { get; } = new(ReadPath.Missing, 0, 0, 0);
}
