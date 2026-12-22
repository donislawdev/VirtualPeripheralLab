using Vpl.Core;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// Holds the ORDER of the one path from a file to a document.
/// </summary>
/// <remarks>
/// Every assertion here is about which check answers FIRST, because the order is the
/// contract and not an implementation detail. A size limit that runs after the file
/// is read is not a size limit, and an intake walk that runs after a document is
/// built has already paid for the thing it exists to refuse.
///
/// The way to test an order is to write a file that trips SEVERAL checks at once and
/// assert which one speaks. Each test below does that, and each of them would still
/// pass if the checks were merely present, so the pairing is the point.
/// </remarks>
public sealed class ScenarioFileTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-load-" + Guid.NewGuid().ToString("N"));

    public ScenarioFileTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            Console.Error.WriteLine($"Could not remove the temporary directory {this.directory}.");
        }
    }

    /// <summary>What every scenario must carry before it says anything else.</summary>
    /// <remarks>
    /// 🔴 WRITTEN HERE RATHER THAN BORROWED FROM A SHIPPED SCENARIO. ADR-52 made the
    /// schema version and the meta block mandatory, so every fixture meant to LOAD needs
    /// both - and one that copied a real file would start failing whenever that file
    /// changed for reasons of its own. OBS-58 taught this from the other side: a test
    /// that needs an example writes its own.
    /// </remarks>
    private const string Header =
        "scenarioSchema: 1\nmeta:\n  name: fixture\n"
        + "  description: written for this test and for nothing else\n  seed: 1\n";

    private string Write(string name, string content)
    {
        string path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>The negative control. An ordinary scenario loads.</summary>
    [Fact]
    public void AnOrdinaryScenarioLoads()
    {
        string path = this.Write("ok.yaml", Header + "device:\n  sizeBytes: 100\n  removable: true\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.True(result.IsLoaded);
        Assert.Null(result.Failure);
        Assert.Equal(ExitCode.Ok, result.ExitCode);
    }

    [Fact]
    public void AMissingFileIsNotFoundRatherThanUnreadable()
    {
        ScenarioLoadResult result = ScenarioFile.Load(Path.Combine(this.directory, "nothing.yaml"));

        Assert.Equal(ScenarioLoadFailure.NotFound, result.Failure);
        Assert.Equal(ExitCode.Config, result.ExitCode);
    }

    /// <summary>Size answers before anything that would need the file read.</summary>
    /// <remarks>
    /// The file below is over the size limit AND carries a forbidden field. If the
    /// shape guard spoke, the file was read - which is the one thing the size limit
    /// exists to prevent. The assertion is therefore on WHICH refusal came back, not
    /// on the fact that one did.
    /// </remarks>
    [Fact]
    public void SizeAnswersBeforeTheFileIsEverRead()
    {
        string padding = string.Join(",", Enumerable.Repeat("x", 600_000));
        string path = this.Write("big-and-forbidden.yaml", $"command: app.exe\nlist: [{padding}]");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.Refused, result.Failure);
        Assert.Equal(IntakeVerdict.TooLarge, result.Intake);
        Assert.Equal(ExitCode.InputRefused, result.ExitCode);
    }

    /// <summary>The intake answers before a document is built.</summary>
    /// <remarks>
    /// Deep AND carrying a forbidden field. The shape guard walks a document
    /// recursively and would have had to build one first, so a forbidden field
    /// answered here would mean the walk that refuses depth had not run in time.
    /// </remarks>
    [Fact]
    public void TheIntakeAnswersBeforeAnyDocumentIsBuilt()
    {
        string deep = new string('[', 100) + "1" + new string(']', 100);
        string path = this.Write("deep-and-forbidden.yaml", $"command: app.exe\nnested: {deep}\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.Refused, result.Failure);
        Assert.Equal(IntakeVerdict.TooDeep, result.Intake);
    }

    /// <summary>A key that contains itself is refused before the YAML library builds it.</summary>
    /// <remarks>
    /// GHSA-r5w3-c3gf-w53h: building such a document in YamlDotNet before 18.1.2 ends the
    /// process with a stack overflow, which nothing can catch. The library is fixed since, and
    /// the refusal stays the reason a hostile file cannot reach that code at all.
    /// </remarks>
    [Theory]
    [InlineData("? &a [*a]\n: x\n")]
    [InlineData("? &a {k: *a}\n: x\n")]
    public void AKeyThatContainsItselfNeverReachesTheLibrary(string content)
    {
        ScenarioLoadResult result = ScenarioFile.Load(this.Write("itself.yaml", Header + content));

        Assert.Equal(ScenarioLoadFailure.Refused, result.Failure);
        Assert.Equal(IntakeVerdict.UsesAlias, result.Intake);
        Assert.Equal(ExitCode.InputRefused, result.ExitCode);
    }

    /// <summary>The shape guard still speaks for a file nothing else refuses.</summary>
    /// <remarks>
    /// The other side of the two tests above. Without it, a load that refused
    /// everything early would pass both of them and the forbidden field guard could
    /// have stopped running entirely with nothing to say so.
    /// </remarks>
    [Fact]
    public void AForbiddenFieldIsStillCaughtWhenNothingElseRefuses()
    {
        string path = this.Write("forbidden.yaml", "device:\n  sizeBytes: 1\ncommand: app.exe\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.ForbiddenField, result.Failure);
        Assert.Equal("command", result.OffendingField);
        Assert.Equal(ExitCode.Config, result.ExitCode);
    }

    [Fact]
    public void AnUnparseableFileCarriesItsPosition()
    {
        string path = this.Write("bad.yaml", "timeline:\n  - apply: [unclosed\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.NotParseable, result.Failure);
        Assert.Equal(ScenarioReadProblemKind.Malformed, result.Problem?.Kind);
        Assert.Equal(3, result.Problem?.Line);
    }

    /// <summary>Broken text the library reports with an exception that is not its own.</summary>
    /// <remarks>
    /// Each of these ended the program with a stack trace and "a tool failure" until 2026-12-22.
    /// The fuzzing tests found the last two and showed how common the first is.
    /// </remarks>
    [Theory]
    [InlineData("a: [b:c\nd:\n  - e\n", 2)]
    [InlineData("a: 1\n{b\nc: 2\n", 3)]
    [InlineData("a: 1\nb: !![\n", 2)]
    public void TextBrokenInAWayTheLibraryDoesNotExpectIsStillAMalformedFile(string text, int line)
    {
        ScenarioLoadResult result = ScenarioFile.Load(this.Write("bad.yaml", text));

        Assert.Equal(ScenarioLoadFailure.NotParseable, result.Failure);
        Assert.Equal(ExitCode.Config, result.ExitCode);
        Assert.Equal(line, result.Problem?.Line);
    }

    /// <summary>A scenario that does not say which contract it is written in.</summary>
    /// <remarks>
    /// ADR-52. The field was in the format from the beginning and nothing ever read it,
    /// which is why every file this project shipped could spell it differently for three
    /// weeks without anything noticing.
    /// </remarks>
    [Fact]
    public void AScenarioWithNoSchemaVersionIsRefused()
    {
        string path = this.Write("no-version.yaml", "device:\n  sizeBytes: 100\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.SchemaRefused, result.Failure);
        Assert.Equal(SchemaVersionVerdict.Missing, result.Schema?.Verdict);
        Assert.Equal(ExitCode.Config, result.ExitCode);
    }

    /// <summary>
    /// 🔴 A scenario from a NEWER contract ends differently and hands back nothing.
    /// </summary>
    /// <remarks>
    /// 🔴 TWO ASSERTIONS AND THE SECOND ONE IS THE POINT. The code tells a pipeline
    /// "upgrade the tool" apart from "fix the scenario", and until 2026-09-08 nothing in
    /// this product returned it at all while the help table advertised it. The absent
    /// document is what stops a surface deriving a plan with v1 rules from a file whose
    /// fields may mean something else - a plan that would look right (ADR-52).
    /// </remarks>
    [Fact]
    public void AScenarioFromANewerContractIsReadAsSuchAndHandsBackNoDocument()
    {
        string path = this.Write(
            "from-the-future.yaml",
            "scenarioSchema: 99\ndevice:\n  sizeBytes: 100\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ExitCode.SchemaTooNew, result.ExitCode);
        Assert.False(result.IsLoaded, "A version we do not understand handed over a document.");
        Assert.Equal(99, result.Schema?.Version);
    }

    /// <summary>The version answers before anything about what the file MEANS.</summary>
    /// <remarks>
    /// The file below has no version AND no meta block. If the meta refusal spoke, the
    /// reader had already started giving v1 meanings to a document that never said it was
    /// v1 - which is the order this check exists to hold, not a preference.
    /// </remarks>
    [Fact]
    public void TheVersionAnswersBeforeTheMetaBlock()
    {
        string path = this.Write("neither.yaml", "device:\n  sizeBytes: 100\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.SchemaRefused, result.Failure);
    }

    /// <summary>A scenario that never says what it is or what it reproduces.</summary>
    /// <remarks>
    /// Every reason at once rather than one per run - format section 12. The count is
    /// held by equality, because a reader stopping at the first problem would still
    /// satisfy an assertion that only asked whether the seed was named.
    /// </remarks>
    [Fact]
    public void AScenarioWithNoMetaBlockIsRefusedWithEveryReason()
    {
        string path = this.Write(
            "no-meta.yaml",
            "scenarioSchema: 1\nmeta:\n  name: only-a-name\ndevice:\n  sizeBytes: 100\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.MetaRefused, result.Failure);
        Assert.Equal(ExitCode.Config, result.ExitCode);
        Assert.True(
            result.MetaRefusals.Count == 2,
            "Expected two reasons and got: " + string.Join(", ", result.MetaRefusals));
    }

    /// <summary>The shape guard still answers before the version does.</summary>
    /// <remarks>
    /// The forbidden field guard is about what a scenario may CONTAIN, and it has to keep
    /// speaking first: a file carrying an execution field is refused whatever version it
    /// claims, and a version check that ran first would let the older refusal go quiet.
    /// </remarks>
    [Fact]
    public void TheShapeGuardAnswersBeforeTheVersionDoes()
    {
        string path = this.Write(
            "forbidden-and-versionless.yaml", "device:\n  sizeBytes: 1\ncommand: app.exe\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.ForbiddenField, result.Failure);
    }

    /// <summary>
    /// 🔴 ADR-60: a section of the wrong node kind is refused before anything reads it.
    /// </summary>
    /// <remarks>
    /// Written as text and parsed by the real reader, because what the YAML library makes of
    /// `timeline: {}` and of a key with nothing after it is the half a document built by hand
    /// would only assume. Every surface goes through this loader, so this is the refusal the
    /// command line and the window both give.
    /// </remarks>
    [Theory]
    [InlineData("timeline: {}\n", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("timeline: write-error\n", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("timeline:\n", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("assertions: data-integrity\n", SectionRefusalKeys.AssertionsIsNotAList)]
    [InlineData("assertions:\n", SectionRefusalKeys.AssertionsIsNotAList)]
    [InlineData("device: [16777216]\n", SectionRefusalKeys.DeviceIsNotABlock)]
    public void ASectionOfTheWrongNodeKindIsRefusedByTheLoader(string section, string expected)
    {
        string path = this.Write("wrong-kind.yaml", Header + section);

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.SectionsRefused, result.Failure);
        Assert.Equal([expected], result.SectionRefusals);
        Assert.Equal(ExitCode.Config, result.ExitCode);
        Assert.False(result.IsLoaded, "A section of the wrong kind handed over a document.");
    }

    /// <summary>The negative control: an empty list is a list, and loads.</summary>
    [Fact]
    public void EmptyListsLoad()
    {
        string path = this.Write("empty-lists.yaml", Header + "timeline: []\nassertions: []\n");

        Assert.True(ScenarioFile.Load(path).IsLoaded);
    }

    /// <summary>The version still answers first: a newer contract may give a section another kind.</summary>
    [Fact]
    public void TheVersionAnswersBeforeTheSections()
    {
        string path = this.Write("future-shapes.yaml", "scenarioSchema: 99\ntimeline: {}\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.SchemaRefused, result.Failure);
        Assert.Equal(ExitCode.SchemaTooNew, result.ExitCode);
    }

    /// <summary>The sections answer before meta: a meta written as a list is told it is a list.</summary>
    [Fact]
    public void TheSectionsAnswerBeforeTheMetaBlock()
    {
        string path = this.Write("meta-as-a-list.yaml", "scenarioSchema: 1\nmeta: [fixture]\n");

        ScenarioLoadResult result = ScenarioFile.Load(path);

        Assert.Equal(ScenarioLoadFailure.SectionsRefused, result.Failure);
        Assert.Equal([SectionRefusalKeys.MetaIsNotABlock], result.SectionRefusals);
    }

    /// <summary>
    /// 🔴 Every scenario this repository ships still loads after ADR-60 narrowed the format.
    /// </summary>
    /// <remarks>
    /// The narrowing is allowed because nothing written for this format is refused by it -
    /// and that claim stands on this test rather than on a reading of the files. The floor
    /// on the count is there because a directory that moved would otherwise pass with none -
    /// and it did catch one: the scenarios for tests moving out of the library.
    /// </remarks>
    [Fact]
    public void EveryScenarioThisRepositoryShipsStillLoads()
    {
        string repository = RepositoryRoot();

        string[] shipped =
        [
            .. Directory.GetFiles(Path.Combine(repository, "scenarios"), "*.yaml"),
            .. Directory.GetFiles(Path.Combine(repository, "tests", "scenarios"), "*.yaml"),
        ];
        Assert.True(shipped.Length >= 11, $"Expected the library and the scenarios for tests, eleven files, and found {shipped.Length}.");

        string[] refused =
        [
            .. shipped.Where(path => !ScenarioFile.Load(path).IsLoaded).Select(Path.GetFileName)!,
        ];

        Assert.True(refused.Length == 0, "Shipped scenarios that no longer load: " + string.Join(", ", refused));
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Vpl.slnx")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return folder.FullName;
    }

    /// <summary>The library scenario this repository ships still loads.</summary>
    /// <remarks>
    /// The one file that is not written by a test. Every limit and every refusal in
    /// this suite is a chance to accidentally refuse the project's own example, and
    /// this project has already had a reading change do exactly that once.
    /// </remarks>
    [Fact]
    public void TheScenarioThisRepositoryShipsStillLoads()
    {
        string repository = RepositoryRoot();

        ScenarioLoadResult result = ScenarioFile.Load(
            Path.Combine(repository, "scenarios", "dying-pendrive.yaml"));

        Assert.True(result.IsLoaded);
    }
}
