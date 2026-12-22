namespace Vpl.Structure.Tests;

/// <summary>One compilation unit and the units it is allowed to reference.</summary>
/// <remarks>
/// Every property is required, so a row cannot be half written. A row that named a
/// project and left the allowed set to a default would read as "this one is fine"
/// while saying nothing, which is the failure this whole suite exists to stop.
///
/// The reason is required for the same purpose it is required in the parity
/// registry: an edge recorded without one is indistinguishable from an edge nobody
/// thought about, two sessions later.
/// </remarks>
internal sealed record MatrixRow
{
    /// <summary>The project name, matching the file on disk.</summary>
    public required string Name { get; init; }

    /// <summary>Where it sits, as a repository relative path such as src/Vpl.Core.</summary>
    public required string Location { get; init; }

    /// <summary>Every project this one may declare a reference to. May be empty.</summary>
    public required string[] MayReference { get; init; }

    /// <summary>
    /// Every package this one takes, exactly. Left out, it takes none, so a new package is
    /// refused until somebody writes it here - and before that, its licence is read against
    /// GPL-3.0 and it gets its line in packaging/components.json if it ships.
    /// </summary>
    public string[] Takes { get; init; } = [];

    /// <summary>Why those and not others.</summary>
    public required string Reason { get; init; }
}

/// <summary>
/// The written set of allowed references between compilation units.
/// </summary>
/// <remarks>
/// In the glossary, referenceMatrix. The architecture note lists seven units and
/// says, in the present tense, that a guard watches the references between them -
/// and from 2026-08-21 to 2026-08-22 that sentence described a guard watching one
/// edge out of the whole graph. This is the guard it was describing.
///
/// WHAT THIS IS AND IS NOT. It is a record of a decision, not a derivation of one.
/// It cannot answer whether an edge written here OUGHT to be allowed - only that
/// somebody wrote it down on purpose. That is the same narrow promise the parity
/// registry makes: the register makes a change visible, never correct.
///
/// ROWS ARE KEYED TO WHAT IS ON DISK, so a unit arrives here with its project rather than
/// being guessed at in advance. A row written for a unit nobody has built would be a
/// decision taken without the case that forces it. Vpl.Application arrived that way in
/// A4a, with the run that forced it, and Vpl.Adapters.Observation in A4b with the run lock.
/// </remarks>
internal static class ReferenceMatrix
{
    public static readonly MatrixRow[] Rows =
    [
        // ----- product units -------------------------------------------------

        new()
        {
            Name = "Vpl.Core",
            Location = "src/Vpl.Core",
            MayReference = [],
            Reason = "Zero dependencies beyond the runtime, and the ports live here. The empty "
                   + "set is the strongest row in this table, and it is also the only one with a "
                   + "second guard behind it: CoreIsolationTests reads what the core actually "
                   + "uses, this row reads what it declares.",
        },
        new()
        {
            Name = "Vpl.Application",
            Location = "src/Vpl.Application",
            MayReference = ["Vpl.Core"],
            Reason = "The use cases, with every way they touch the world handed in as a port - "
                   + "architecture 1d, A4a. The core and nothing else, and that is the point: a "
                   + "use case that reached an adapter could no longer be driven by a fake, and "
                   + "the run with a device has no other place to be tested than here (ADR-33). "
                   + "ExecutionBoundaryTests also refuses it the ability to start a process.",
        },
        new()
        {
            Name = "Vpl.Adapters.Storage",
            Location = "src/Vpl.Adapters.Storage",
            MayReference = ["Vpl.Core"],
            Takes = ["YamlDotNet"],
            Reason = "An adapter reaches the core directly because the layer that would sit "
                   + "between them does not exist yet - ADR-17.",
        },
        new()
        {
            Name = "Vpl.Adapters.Iscsi",
            Location = "src/Vpl.Adapters.Iscsi",
            MayReference = ["Vpl.Core"],
            Takes = ["ISCSI", "System.Management"],
            Reason = "The same, and the architecture note says it in as many words for this one. "
                   + "It is also the only unit allowed to know the iSCSI library exists.",
        },
        new()
        {
            Name = "Vpl.Adapters.Launch",
            Location = "src/Vpl.Adapters.Launch",
            MayReference = ["Vpl.Core"],
            Reason = "The same as the other two adapters, and it exists as a unit of its own "
                   + "for a reason none of them have: it is the ONLY place allowed to start a "
                   + "process on the scenario path. ExecutionBoundaryTests refuses that "
                   + "capability to the core, the scenario reader and the command line, so a "
                   + "launch has nowhere else to live. Splitting it out is what keeps the "
                   + "reviewable surface of 'what can run a program' down to one file.",
        },
        new()
        {
            Name = "Vpl.Adapters.Observation",
            Location = "src/Vpl.Adapters.Observation",
            MayReference = ["Vpl.Core"],
            Reason = "The same as the other adapters, and a unit of its own because it observes "
                   + "the whole machine rather than our device: the run's clock, the run lock and, "
                   + "from A4b-2, the input-output monitor that reads file names system wide "
                   + "(architecture 5e). Keeping that capability in one unit keeps the question "
                   + "'what can read other programs' activity' down to one place, and ADR-62 "
                   + "condition 3 keeps it free of packages.",
        },
        new()
        {
            Name = "Vpl.Cli",
            Location = "src/Vpl.Cli",
            MayReference =
                ["Vpl.Core", "Vpl.Application", "Vpl.Adapters.Storage", "Vpl.Adapters.Iscsi", "Vpl.Adapters.Launch",
                 "Vpl.Adapters.Observation"],
            Reason = "An adapter referencing three other adapters, which looks wrong until the "
                   + "reason is read: the command line IS the composition root, and something has "
                   + "to hand the use cases their ports. Resolved 2026-08-21 by ADR-17.\n"
                   + "Widened 2026-11-16 by A4a with Vpl.Application, which now holds both use cases "
                   + "this surface used to carry. ⚠️ This row used to say it would SHRINK the day "
                   + "that layer arrived, and it did not: a composition root still has to name the "
                   + "adapters it composes - the executor, the launcher, the file reader and the "
                   + "report writer. What left the command line is the orchestration, not the edges.\n"
                   + "Widened 2026-09-01 by P5a-3, and the edge went in with its own measurement "
                   + "beside it: referencing the launch adapter does NOT give this project a "
                   + "reference to System.Diagnostics.Process, checked by ExecutionBoundaryTests "
                   + "on the same build. Composing a port is not the same as being able to use "
                   + "what implements it, and that difference is the whole execution boundary.\n"
                   + "Widened 2026-12-09 by A4b with the observation adapter, for the clock and "
                   + "the run lock every run is now handed (ADR-67).",
        },
        new()
        {
            Name = "Vpl.Gui",
            Location = "src/Vpl.Gui",
            MayReference =
                ["Vpl.Core", "Vpl.Application", "Vpl.Adapters.Storage", "Vpl.Adapters.Iscsi", "Vpl.Adapters.Launch",
                 "Vpl.Adapters.Observation"],
            Takes = ["WPF-UI"],
            Reason = "The only unit that knows WPF and WPF-UI exist. Widened 2026-08-23 by the "
                   + "slice that built the device preview and device create screens, and the "
                   + "previous wording asked for exactly that: the row was left narrow so this "
                   + "would redden and be decided in the open. It did redden, on both edges.\n"
                   + "The edges are the same ones the command line has and they are here for "
                   + "the same reason - a SURFACE is the composition root, so something on it has "
                   + "to hand the use cases their ports. Storage loads a scenario file, iSCSI "
                   + "creates the device.\n"
                   + "Widened again by the run screen with Vpl.Application, which runs the scenario "
                   + "for both surfaces, and the launch adapter, which starts the application under "
                   + "test. ⚠️ This row used to say it would shrink the day Vpl.Application arrived; "
                   + "the command line row showed in A4a that a composition root keeps its adapter "
                   + "edges. ExecutionBoundaryTests holds this unit to the command line's terms: it "
                   + "composes the launcher and may not start a process itself.\n"
                   + "Widened 2026-12-09 by A4b with the observation adapter, as on the command "
                   + "line: both windows that create a device take the run lock (ADR-67).",
        },

        // ----- test units ----------------------------------------------------
        //
        // Test projects are in the matrix on the same terms as product ones. They
        // are compilation units, they declare references, and a test suite reaching
        // across a layer is how a layer stops being real - the reach is written in
        // a file nobody rereads, and the production graph stays clean while the
        // habit does not.

        new()
        {
            Name = "Vpl.Core.Tests",
            Location = "tests/Vpl.Core.Tests",
            MayReference = ["Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "Until 2026-08-22 this also referenced Vpl.Adapters.Storage, for one file "
                   + "of six tests aimed at the YAML reader. Writing that edge down as allowed "
                   + "would have been recording an accident as a decision, so the file moved to "
                   + "the adapter's own suite in the change that added this matrix.",
        },
        new()
        {
            Name = "Vpl.Application.Tests",
            Location = "tests/Vpl.Application.Tests",
            MayReference = ["Vpl.Application", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "The use cases under test, plus the core because every port they are handed "
                   + "and every report they return is a core type. No adapter: the fakes stand "
                   + "where the executor, the launcher and the terminal stand in the product, and "
                   + "that is what lets the path with a device run here without creating one.",
        },
        new()
        {
            Name = "Vpl.Adapters.Storage.Tests",
            Location = "tests/Vpl.Adapters.Storage.Tests",
            MayReference = ["Vpl.Adapters.Storage", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "The adapter under test, plus the core because the document model the "
                   + "reader produces is defined there and the assertions name it.",
        },
        new()
        {
            Name = "Vpl.Adapters.Iscsi.Tests",
            Location = "tests/Vpl.Adapters.Iscsi.Tests",
            MayReference = ["Vpl.Adapters.Iscsi", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "The adapter under test, plus the core because the INQUIRY answers are "
                   + "DERIVED from a core record and the tests assert that derivation. Only the "
                   + "clean half of the adapter is reachable this way - the live half is proved "
                   + "by a run on the measurement machine and by nothing here.",
        },
        new()
        {
            Name = "Vpl.Adapters.Launch.Tests",
            Location = "tests/Vpl.Adapters.Launch.Tests",
            MayReference = ["Vpl.Adapters.Launch", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "The adapter under test, plus the core because the profile it shapes and "
                   + "the outcome it returns are both core types and the assertions name them. "
                   + "This is the one suite in the tree that starts real processes, which is "
                   + "its job rather than an accident: the shaping half is a pure function and "
                   + "is asserted directly, and the half that crosses into the operating system "
                   + "cannot be proved any other way.",
        },
        new()
        {
            Name = "Vpl.Adapters.Observation.Tests",
            Location = "tests/Vpl.Adapters.Observation.Tests",
            MayReference = ["Vpl.Adapters.Observation", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "The adapter under test, plus the core because the answers it gives are core "
                   + "types and the assertions name them. The run lock is tested on a real mutex "
                   + "under a name of the test's own, so no test can meet a real run.",
        },
        new()
        {
            Name = "Vpl.Cli.Tests",
            Location = "tests/Vpl.Cli.Tests",
            MayReference = ["Vpl.Cli", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "ADR-15: this suite runs the BUILT BINARY as a process rather than calling "
                   + "product types, because the unit shaped variant leaves untouched exactly "
                   + "the line that was broken. The reference is what puts the executable next "
                   + "to the tests and what lets them name exit codes instead of numbers.",
        },
        new()
        {
            Name = "Vpl.Fuzz.Tests",
            Location = "tests/Vpl.Fuzz.Tests",
            MayReference =
                ["Vpl.Core", "Vpl.Adapters.Iscsi", "Vpl.Adapters.Launch", "Vpl.Adapters.Observation", "Vpl.Adapters.Storage", "Vpl.Cli", "Vpl.Gui"],
            Takes = ["xunit.v3", "CsCheck"],
            Reason = "Random inputs for everything that reads what this program did not write, and "
                   + "those readers live in every layer. One project rather than a few properties in "
                   + "each suite, so the package that draws the inputs is taken once and the weekly "
                   + "search has one program to run. Nothing references it back.",
        },
        new()
        {
            Name = "Vpl.Gui.Tests",
            Location = "tests/Vpl.Gui.Tests",
            MayReference = ["Vpl.Gui"],
            Takes = ["xunit.v3"],
            Reason = "The interface under test and nothing else. This is the only suite that "
                   + "targets a windows specific framework, so anything it referenced would be "
                   + "dragged onto that target with it.",
        },
        new()
        {
            Name = "Vpl.Parity.Tests",
            Location = "tests/Vpl.Parity.Tests",
            MayReference = ["Vpl.Cli", "Vpl.Core"],
            Takes = ["xunit.v3"],
            Reason = "Guards the boundary between the two surfaces, so it belongs to neither. It "
                   + "reaches the command line project to get the binary copied next to it and "
                   + "to read the command catalogue, and checks the screen side by looking for "
                   + "view FILES - which is what keeps it off the windows target.",
        },
        new()
        {
            Name = "Vpl.Structure.Tests",
            Location = "tests/Vpl.Structure.Tests",
            MayReference = [],
            Takes = ["xunit.v3", "Microsoft.CodeAnalysis.CSharp"],
            Reason = "This suite. The empty set is load bearing: a guard that referenced the "
                   + "projects it judges would be a node in the graph it judges, and its own row "
                   + "would have to excuse itself. It reads project files as text instead.",
        },
    ];
}
