using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Core.Runs;

/// <summary>
/// Everything the machine report of one scenario run says, as data.
/// </summary>
/// <remarks>
/// 🔴 THE MODEL, NOT THE TEXT - architecture 1b ("the core as the model, an adapter only as
/// the writer") and 1d. Until A4a the report existed only as a sequence of writes in the
/// command line, so no other surface could produce it and no test could look at it without
/// parsing the output. The field names on the wire are a public contract and live in the
/// writer, beside the order they are written in. The names of these properties are not.
///
/// The code is the one the run ends with, written into the report as its first field - the
/// same number the process returns.
/// </remarks>
/// <param name="Meta">
/// What the scenario said about itself. Only the seed reaches the report - the name and the
/// description stay in the file the reader already has, while the seed is the one input a run
/// cannot be repeated without.
/// </param>
public sealed record RunReport(
    ExitCode Code,
    RunOutcome Outcome,
    LaunchStep Launch,
    DeviceHold Hold,
    IReadOnlyList<FaultStepEvidence> Steps,
    IReadOnlyList<Verdict> Verdicts,
    ScenarioMeta? Meta)
{
    /// <summary>Where the run's clock started, or null when the run held no device - ADR-67 point 3.</summary>
    /// <remarks>
    /// Every instant in the report becomes seconds from this anchor. A run without a device has no
    /// moment worth placing, and its report stays the same from one run to the next.
    /// </remarks>
    public RunClockAnchor? Clock { get; init; }
}
