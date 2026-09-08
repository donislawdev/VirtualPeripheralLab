namespace Vpl.Cli.Tests;

/// <summary>
/// The lines every scenario must carry before it says anything about a device.
/// </summary>
/// <remarks>
/// 🔴 WRITTEN HERE RATHER THAN BORROWED FROM A SHIPPED SCENARIO, and that is the whole
/// reason this type exists instead of a path to `scenarios/`. ADR-52 made the schema
/// version and the meta block mandatory, so every fixture meant to reach a device
/// section now needs both. A fixture that copied a real file would start failing
/// whenever that file changed for reasons of its own - and OBS-58 measured the same
/// mistake from the other side, where three tests borrowed a HOLE from a shipped file
/// and turned a defect into an expectation.
///
/// ⚠️ IT IS A HEADER AND NOT A SCENARIO. Nothing here says anything about a device, a
/// timeline or an assertion, because those are what each test is actually about. A
/// shared fixture that carried them would quietly decide what every test measures.
/// </remarks>
internal static class ScenarioFixture
{
    /// <summary>Schema version and meta, in the order the canonical form asks for.</summary>
    public static readonly string[] Header =
    [
        "scenarioSchema: 1",
        "meta:",
        "  name: fixture",
        "  description: written for this test and for nothing else",
        "  seed: 1",
    ];
}
