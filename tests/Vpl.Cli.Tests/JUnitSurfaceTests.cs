using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// `vpl run --junit` as a pipeline meets it: the file, the data channel, the exit code - ADR-63.
/// </summary>
/// <remarks>
/// Against the real process, for the reason ADR-15 records. The writer's mapping is tested on its
/// own beside it (JUnitReportWriterTests); what is held here is what only the command line decides:
/// where the document goes, what happens to the JSON report, and which code the run ends with.
///
/// 🔴 NOTHING HERE CREATES A DEVICE. No line carries a launch profile together with consent, so every
/// run is the reading ADR-33 keeps it: what the scenario would prove, creating nothing. The JUnit
/// files go into this test's own temporary directory.
/// </remarks>
public sealed class JUnitSurfaceTests : IDisposable
{
    private const string LibraryScenario = "scenarios/dying-pendrive.yaml";

    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-junit-" + Guid.NewGuid().ToString("N"));

    public JUnitSurfaceTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private string InHere(string name) => Path.Combine(this.directory, name);

    private static string Property(XDocument document, string name) =>
        (string)document.Descendants("property").Single(element => (string?)element.Attribute("name") == name).Attribute("value")!;

    /// <summary>
    /// The file and the JSON report describe one run: the same exit code in both and in the process.
    /// </summary>
    [Fact]
    public void TheFileIsWrittenAndTheJsonReportStaysOnTheDataChannel()
    {
        string junit = this.InHere("results.xml");

        CommandResult result = CommandRunner.Run("run", LibraryScenario, "--junit", junit);

        XDocument document = XDocument.Load(junit);
        using JsonDocument json = JsonDocument.Parse(result.StandardOutput);

        Assert.Equal(result.ExitCode, json.RootElement.GetProperty("exitCode").GetInt32());
        Assert.Equal(result.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture), Property(document, "vpl.exitCode"));
        Assert.Equal("vpl.dying-pendrive", (string?)document.Root!.Element("testsuite")!.Attribute("name"));
        Assert.Contains("The JUnit report was written to", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>A dash sends the JUnit document to the data channel in the JSON report's place.</summary>
    [Fact]
    public void ADashPutsTheJUnitDocumentOnTheDataChannelInsteadOfTheJson()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario, "--junit", "-");

        XDocument document = XDocument.Parse(result.StandardOutput);

        Assert.Equal("testsuites", document.Root!.Name.LocalName);
        Assert.Equal(result.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture), Property(document, "vpl.exitCode"));
        Assert.DoesNotContain("\"exitCode\"", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// A run refused before it started still writes a document, so the file a CI workspace kept from
    /// the last build cannot pass for this one.
    /// </summary>
    [Fact]
    public void ARefusedRunReplacesAnOldFileWithOneErrorNamingItsCode()
    {
        string scenario = this.InHere("broken.yaml");
        File.WriteAllText(scenario, "scenarioSchema: 1\nmeta: [\n");
        string junit = this.InHere("results.xml");
        File.WriteAllText(junit, "<testsuites tests=\"1\"><testsuite><testcase name=\"old green\"/></testsuite></testsuites>");

        CommandResult result = CommandRunner.Run("run", scenario, "--junit", junit);

        XDocument document = XDocument.Load(junit);
        XElement only = Assert.Single(document.Descendants("testcase"));

        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal("run", (string?)only.Attribute("name"));
        Assert.Contains("refusedBeforeStart", (string?)only.Element("error")!.Attribute("message"), StringComparison.Ordinal);
        Assert.Equal(result.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture), Property(document, "vpl.exitCode"));

        // The JSON rule stands: a run that never started writes nothing on the data channel.
        Assert.Equal(string.Empty, result.StandardOutput);
    }

    /// <summary>
    /// 🔴 The report never replaces a file the run reads. Checked before anything is read, so the
    /// scenario is untouched and nothing ran.
    /// </summary>
    [Fact]
    public void AJUnitPathNamingTheScenarioIsRefusedAndTheScenarioIsUnchanged()
    {
        string scenario = this.InHere("mine.yaml");
        File.Copy(Path.Combine(CommandRunner.RepositoryRoot(), LibraryScenario), scenario);
        byte[] before = File.ReadAllBytes(scenario);

        CommandResult result = CommandRunner.Run("run", scenario, "--junit", scenario.ToUpperInvariant());

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("which is a file this run reads", result.StandardError, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(scenario));
        Assert.Equal(string.Empty, result.StandardOutput);
    }

    [Fact]
    public void TheFlagWithoutAPathIsAUsageError()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario, "--junit");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("The option '--junit' needs a path", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// A value given twice is refused rather than resolved by position - for the launch profile too,
    /// whose second path used to replace the first without a word.
    /// </summary>
    [Theory]
    [InlineData("--junit")]
    [InlineData("--launch-profile")]
    public void AnOptionWithAValueGivenTwiceIsRefused(string option)
    {
        CommandResult result = CommandRunner.Run(
            "run", LibraryScenario, option, this.InHere("first"), option, this.InHere("second"));

        Assert.Equal(2, result.ExitCode);
        Assert.Contains($"The option {option} was given more than once", result.StandardError, StringComparison.Ordinal);
        Assert.False(File.Exists(this.InHere("first")));
        Assert.False(File.Exists(this.InHere("second")));
    }

    /// <summary>
    /// A report that could not be written ends the run with IO, and the JSON report says IO too, so a
    /// pipeline that asked for a file does not go green on a run it cannot read.
    /// </summary>
    [Fact]
    public void AReportThatCannotBeWrittenEndsWithIo()
    {
        string junit = Path.Combine(this.directory, "no-such-folder", "results.xml");

        CommandResult result = CommandRunner.Run("run", LibraryScenario, "--junit", junit);

        using JsonDocument json = JsonDocument.Parse(result.StandardOutput);

        Assert.Equal(5, result.ExitCode);
        Assert.Equal(5, json.RootElement.GetProperty("exitCode").GetInt32());
        Assert.Contains("The JUnit report could not be written to", result.StandardError, StringComparison.Ordinal);
        Assert.False(File.Exists(junit));
    }
}
