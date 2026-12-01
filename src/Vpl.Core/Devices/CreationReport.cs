using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Core.Devices;

/// <summary>
/// Everything the machine report of `vpl device create` says, as data.
/// </summary>
/// <remarks>
/// The twin of RunReport for the command that creates a device, proves a fault reaches it and
/// releases it. A model in the core since A4a, for the reason RunReport gives. Every number in
/// here was read BEFORE the release - the use case that fills it says why at each line.
/// </remarks>
public sealed record CreationReport(
    CreateOutcome Created,
    WriteOutcome Cleared,
    ReleaseOutcome Released,
    long HighestSectorWritten,
    string? CreatedFileSystem,
    char? AssignedDriveLetter,
    ObservedLayout Observed,
    bool? LayoutAdopted,
    FaultProof Proof,

    /// <summary>Whether the system reports the medium read only.</summary>
    /// <remarks>
    /// Carried beside the proof rather than folded into it, and the choice is deliberate.
    /// FaultProof is read by the verdict engine, and widening a type the rules consume in
    /// order to print one line would hand them a field nothing asks them to judge. This is
    /// evidence the REPORT carries, so the report is what receives it.
    /// </remarks>
    bool MediumReportedProtected,

    /// <summary>Operations the device served.</summary>
    /// <remarks>
    /// Travels WITH the field above on purpose: the two are only readable together.
    /// Protection with no operations served says the medium was never asked, and protection
    /// with operations served says it was asked and held.
    /// </remarks>
    long ServedOperations,

    /// <summary>The evidence for the one fault that leaves every other counter alone.</summary>
    long DelayedOperations,

    /// <summary>What a bytesWritten trigger counts (ADR-47), on both reports since ADR-43.</summary>
    long MediumBytesWritten,

    /// <summary>Where each switch landed - ADR-51, on both reports in one breath.</summary>
    IReadOnlyList<long> FiredAtBytes,

    /// <summary>The seed - ADR-52. A report that cannot name it describes a run nobody can repeat.</summary>
    ScenarioMeta? Meta)
{
    /// <summary>The free space the system reported once no-space was armed, or null when it never was.</summary>
    /// <remarks>
    /// ADR-65 point 7 puts the field on BOTH reports, for the reason ADR-43 put the served
    /// count on both: the report where the proof happens must carry the number the proof
    /// rests on. Carried beside the proof rather than inside it, for the reason
    /// MediumReportedProtected above gives. Not positional, so a report built without the
    /// fault does not have to name its absence.
    /// </remarks>
    public long? FaultFreeBytes { get; init; }
}
