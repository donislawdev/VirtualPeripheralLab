using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Holds the reference graph between compilation units against the written matrix.
/// </summary>
/// <remarks>
/// OBS-21, and the position it closes had been deferred three times with a
/// different reason each time. The architecture note has said in the present tense,
/// since it was written, that a guard watches the references between compilation
/// units, while the only guard that existed watched the edges leaving the core -
/// one direction out of a graph of twelve projects. Inviolable rule 16 calls a
/// guard written into a document and missing from the code worse than one nobody
/// wrote down.
///
/// WHAT THIS DOES NOT CHECK, written here rather than discovered later:
///
///   - whether an allowed edge SHOULD be allowed. The matrix records a decision and
///     cannot second guess it. What it removes is the silent edge, not the wrong one.
///   - package references. A project taking a dependency on a library is a different
///     question with its own rule - the licence sieve - and nothing here looks at it.
///   - a project outside src and tests. The search is two directories deep on
///     purpose, so a unit parked somewhere else is invisible to every assertion below.
///   - whether a declared reference is USED. That is the other guard's question, and
///     the two are deliberately not merged: see the remarks on ProjectGraph.
///   - the reverse of EveryProjectOnDiskIsInTheSolution. A solution entry pointing at
///     a project that does not exist needs no assertion here, because the build fails
///     on it before any test runs. An assertion would be a second, weaker copy of
///     something already impossible to miss.
/// </remarks>
public sealed class ReferenceMatrixTests
{
    [Fact]
    public void NoRowIsHalfWritten()
    {
        foreach (MatrixRow row in ReferenceMatrix.Rows)
        {
            Assert.False(string.IsNullOrWhiteSpace(row.Name), "A row was written with no project name.");
            Assert.False(
                string.IsNullOrWhiteSpace(row.Location),
                $"'{row.Name}' does not say where in the tree it sits.");
            Assert.False(
                string.IsNullOrWhiteSpace(row.Reason),
                $"'{row.Name}' lists what it may reference and does not say why. An edge without "
                + "a reason is indistinguishable from an edge nobody thought about.");
        }
    }

    /// <summary>Every unit appears once, so no row can be shadowed by a second one.</summary>
    /// <remarks>
    /// A duplicate row is the quiet way past this whole suite. The lookup below takes
    /// the first match, so a second, more permissive row for the same project would sit
    /// in the file looking like a decision and never be read by anything.
    /// </remarks>
    [Fact]
    public void EveryUnitIsRegisteredOnlyOnce()
    {
        string[] names = ReferenceMatrix.Rows.Select(row => row.Name).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>No project declares a reference the matrix does not allow.</summary>
    /// <remarks>
    /// The assertion the position was opened for. Until this existed, Vpl.Cli could
    /// have referenced Vpl.Gui, an adapter could have referenced another adapter, and
    /// the interface could have reached past the application layer straight into the
    /// storage adapter - and none of the three had anything to turn a run red.
    /// </remarks>
    [Fact]
    public void EveryDeclaredReferenceIsAllowedByTheMatrix()
    {
        var violations = new List<string>();

        foreach (CompilationUnit unit in ProjectGraph.OnDisk())
        {
            MatrixRow? row = RowFor(unit.Name);
            if (row is null)
            {
                // Reported by the assertion below rather than here. A project with no row
                // is a missing decision, and calling every one of its edges a violation
                // would bury that under a pile of consequences.
                continue;
            }

            foreach (string reference in unit.References)
            {
                if (!row.MayReference.Contains(reference, StringComparer.Ordinal))
                {
                    violations.Add(
                        $"{unit.Location} declares a reference to '{reference}', and the matrix "
                        + $"allows it {Describe(row.MayReference)}. Either the reference crosses a "
                        + "layer, or the matrix has to say why it does not - and that second one "
                        + "is a decision, not an edit.");
                }
            }
        }

        Report(violations);
    }

    /// <summary>Every project in the tree has a row.</summary>
    /// <remarks>
    /// One half of a pair held as an equality, for the reason this project has now
    /// measured twice in opposite directions: a threshold kept as an inequality drifts
    /// away from the state of the code and nothing says so.
    ///
    /// This half catches the row being tidied away. Deleting a row leaves its project
    /// with no constraint at all, and without this assertion that project could then
    /// reference anything - the register would be shorter and every run still green.
    /// </remarks>
    [Fact]
    public void EveryProjectOnDiskHasARowInTheMatrix()
    {
        string[] missing = ProjectGraph.OnDisk()
            .Where(unit => RowFor(unit.Name) is null)
            .Select(unit => $"{unit.Location} exists in the tree and has no row in the matrix, so "
                          + "nothing constrains what it may reference. Add the row in the change "
                          + "that adds the project.")
            .ToArray();

        Report(missing);
    }

    /// <summary>Every row has a project.</summary>
    /// <remarks>
    /// The other half, and a separate test rather than a second assertion inside the
    /// one above. The two directions have to redden DIFFERENT tests, or the mutation
    /// registry cannot tell one entry from the other - the lesson the parity ceiling
    /// and its floor both had to learn, one slice apart.
    ///
    /// This half catches the matrix drifting ahead of the tree: a row left behind after
    /// a project is renamed or removed. Such a row looks like protection and gives
    /// none, and the renamed project would meanwhile have no row at all.
    /// </remarks>
    [Fact]
    public void EveryRowInTheMatrixHasAProjectOnDisk()
    {
        string[] present = ProjectGraph.OnDisk().Select(unit => unit.Name).ToArray();

        string[] phantom = ReferenceMatrix.Rows
            .Where(row => !present.Contains(row.Name, StringComparer.Ordinal))
            .Select(row => $"The matrix has a row for '{row.Name}' and no such project is in the "
                         + "tree. A row without a project protects nothing, and if the project was "
                         + "renamed then its new name has no row at all.")
            .ToArray();

        Report(phantom);
    }

    /// <summary>Every project in the tree is in the solution.</summary>
    /// <remarks>
    /// A project on disk and absent from the solution file is not built by a solution
    /// wide build and not run by a solution wide test pass. For a suite of guards that
    /// is the worst available failure: it does not go red, it goes silent - and the
    /// summary line still says every test passed, because from the runner's point of
    /// view every test that exists did.
    ///
    /// Checked here rather than anywhere else because this is the only suite that reads
    /// the tree as files, which is what it takes to notice something that never ran.
    /// </remarks>
    [Fact]
    public void EveryProjectOnDiskIsInTheSolution()
    {
        string[] listed = ProjectGraph.InTheSolution();

        string[] orphans = ProjectGraph.OnDisk()
            .Where(unit => !listed.Contains(unit.Name, StringComparer.Ordinal))
            .Select(unit => $"{unit.Location} is in the tree and not in Vpl.slnx, so a solution "
                          + "wide build never builds it and a solution wide test pass never runs "
                          + "it. If it holds tests, they have been reporting nothing.")
            .ToArray();

        Report(orphans);
    }

    /// <summary>
    /// The floor under every assertion above.
    /// </summary>
    /// <remarks>
    /// Three of them end in Assert.Empty, and an empty set has no violations in it. A
    /// reader that found no projects, or found projects and no references, passes all
    /// of them and looks exactly like a clean graph. This project has measured that
    /// shape four times, including a document guard that reported WSZYSTKIE TRAFIAJA
    /// having read zero files.
    ///
    /// Structural rather than a count, on purpose. An exact number would have to be
    /// edited every time a project is added, and a number edited that often stops being
    /// read - the same reasoning that keeps the reference counts elsewhere in this
    /// project labelled information rather than expectation.
    ///
    /// The second assertion is the one that matters most and is easiest to overlook.
    /// EveryDeclaredReferenceIsAllowedByTheMatrix walks the references it was handed,
    /// so a parser that returns none for every project leaves it walking nothing at
    /// all - green, immediately, and for every future change too.
    /// </remarks>
    [Fact]
    public void TheGuardIsLookingAtSomethingRealBeforeItFindsNothingWrong()
    {
        CompilationUnit[] units = ProjectGraph.OnDisk();

        Assert.NotEmpty(units);

        Assert.Contains(
            units,
            unit => unit.References.Length > 0);

        Assert.NotEmpty(ProjectGraph.InTheSolution());
    }

    /// <summary>Fails with every finding printed whole, or passes.</summary>
    /// <remarks>
    /// Not Assert.Empty, and the difference was measured on 2026-08-22 rather than
    /// assumed. Assert.Empty prints the collection ELIDED - the first run of this suite
    /// against a deliberately broken matrix reported
    ///
    ///   ["src/Vpl.Cli declares a reference to 'Vpl.Core', an"···, ...]
    ///
    /// so the verdict arrived and the sentence explaining what to do about it did not.
    /// Every message in this file is written to be read by whoever the guard stops, and
    /// a guard that stops somebody without saying why gets switched off rather than
    /// obeyed.
    /// </remarks>
    private static void Report(IReadOnlyCollection<string> findings) =>
        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));

    private static MatrixRow? RowFor(string name) =>
        ReferenceMatrix.Rows.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.Ordinal));

    private static string Describe(string[] allowed) =>
        allowed.Length == 0 ? "nothing at all" : "only " + string.Join(", ", allowed);
}
