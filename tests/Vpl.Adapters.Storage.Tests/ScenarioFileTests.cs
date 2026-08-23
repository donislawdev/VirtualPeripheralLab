using Vpl.Adapters.Storage;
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
        string path = this.Write("ok.yaml", "device:\n  sizeBytes: 100\n  removable: true\n");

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

    /// <summary>The library scenario this repository ships still loads.</summary>
    /// <remarks>
    /// The one file that is not written by a test. Every limit and every refusal in
    /// this suite is a chance to accidentally refuse the project's own example, and
    /// this project has already had a reading change do exactly that once.
    /// </remarks>
    [Fact]
    public void TheScenarioThisRepositoryShipsStillLoads()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        ScenarioLoadResult result = ScenarioFile.Load(
            Path.Combine(directory.FullName, "scenarios", "dying-pendrive.yaml"));

        Assert.True(result.IsLoaded);
    }
}
