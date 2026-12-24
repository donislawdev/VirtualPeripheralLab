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

    // What the system said about a fault that is a state.
    //
    // Carried beside the proof rather than folded into it, and the choice is deliberate.
    // FaultProof is read by the verdict engine, and widening a type the rules consume in
    // order to print one line would hand them a field nothing asks them to judge. This is
    // evidence the REPORT carries, so the report is what receives it.
    FaultStateReading FaultState,

    // Operations the device served.
    //
    // Travels WITH the field above on purpose: the two are only readable together.
    // Protection with no operations served says the medium was never asked, and protection
    // with operations served says it was asked and held.
    long ServedOperations,

    // The evidence for the one fault that leaves every other counter alone.
    long DelayedOperations,

    // What a bytesWritten trigger counts (ADR-47), on both reports since ADR-43.
    long MediumBytesWritten,

    // Where each switch landed - ADR-51, on both reports in one breath.
    IReadOnlyList<long> FiredAtBytes,

    // The seed - ADR-52. A report that cannot name it describes a run nobody can repeat.
    ScenarioMeta? Meta);
