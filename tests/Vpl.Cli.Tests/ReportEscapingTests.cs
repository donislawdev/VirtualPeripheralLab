using System.Text.Json;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// A scenario file cannot write fields of its own into the machine readable report.
/// </summary>
/// <remarks>
/// 🔴 THIS IS A MEASURED DEFECT, NOT A PRECAUTION. Until 2026-09-03 the report was
/// assembled by wrapping values in quotation marks with no escaping at all, and two of
/// those values come out of somebody else's file. A scenario carrying
/// volumeLabel: a", "created": true, "x": "b produced a report that parsed cleanly and
/// carried EIGHTEEN fields instead of sixteen. Two of them were written by the input
/// file. One was called "created" - a field name from this tool's own vocabulary.
///
/// ⚠️ THE FAILURE MODE IS ACCEPTANCE, NOT REJECTION, which is why the assertion here
/// counts fields rather than checking that the document parses. A test that only asked
/// "is this valid JSON" would have passed on the broken version, because the injected
/// document was perfectly valid - it just said things no code had measured.
///
/// Run through the built tool rather than against the escaping function, because the
/// promise is about what a pipeline reads on standard output. That is the shape this
/// whole suite is built on.
/// </remarks>
public sealed class ReportEscapingTests
{
    /// <summary>
    /// The label that closes the string, adds two fields and reopens it.
    /// </summary>
    /// <remarks>
    /// Written out as the exact text a scenario would carry. "created" is chosen on
    /// purpose over a harmless name: it is a real field of the creation report, so an
    /// injected one is indistinguishable from a measured one to anything downstream.
    /// </remarks>
    private const string HostileLabel = """a", "created": true, "x": "b""";

    /// <summary>Fields the device plan carries, counted from a clean run.</summary>
    /// <remarks>
    /// Held as an equality rather than a lower bound, because the defect ADDS fields.
    /// A bound in the wrong direction would pass through the very thing it guards.
    /// ⚠️ Adding a field to the plan reddens this on purpose - the report is a public
    /// contract and a change to it is meant to be noticed.
    /// </remarks>
    // 17 since 2026-09-22: advertisesWriteCache joined the plan (ADR-56). A legitimate
    // field moves this number by one, in this line, in the same edit - the defect this
    // guards against moves it by two through the label and touches nothing here.
    private const int FieldsInADevicePlan = 17;

    [Fact]
    public void AHostileVolumeLabelDoesNotAddFieldsToTheReport()
    {
        using var scenario = new TemporaryScenario(HostileLabel);

        CommandResult result = CommandRunner.Run("device", "preview", scenario.Path);

        Assert.Equal(0, result.ExitCode);

        using JsonDocument report = JsonDocument.Parse(result.StandardOutput);
        int fields = report.RootElement.EnumerateObject().Count();

        Assert.True(
            fields == FieldsInADevicePlan,
            $"The report carries {fields} fields and should carry {FieldsInADevicePlan}. "
            + "A scenario file has written fields of its own into it:"
            + Environment.NewLine
            + result.StandardOutput);
    }

    /// <summary>
    /// 🔴 THE OTHER HALF: escaping has to be reversible, not merely safe.
    /// </summary>
    /// <remarks>
    /// A repair that stripped the dangerous characters would pass the test above and
    /// quietly report a label the user never chose. The value has to come back exactly
    /// as it went in.
    /// </remarks>
    [Fact]
    public void TheLabelComesBackExactlyAsTheScenarioWroteIt()
    {
        using var scenario = new TemporaryScenario(HostileLabel);

        CommandResult result = CommandRunner.Run("device", "preview", scenario.Path);

        using JsonDocument report = JsonDocument.Parse(result.StandardOutput);

        Assert.Equal(HostileLabel, report.RootElement.GetProperty("volumeLabel").GetString());
    }

    /// <summary>
    /// Control characters and a backslash survive as data rather than breaking the line.
    /// </summary>
    /// <remarks>
    /// A tab or a newline inside a value ends the line a pipeline is reading, so the
    /// document stops being one document. The backslash matters for a different reason:
    /// escaping the quotation mark and forgetting the escape character itself turns
    /// a trailing backslash into an escape for the closing quote.
    /// </remarks>
    [Fact]
    public void ControlCharactersAndBackslashesSurviveAsData()
    {
        // Written as code points rather than as escape sequences on purpose. This
        // project has measured a text sequence being normalised into the real character
        // somewhere along the way, which turns a substitution into a no-op that looks
        // like it worked.
        string awkward = "a" + (char)9 + "b" + (char)10 + "c" + (char)92 + (char)34 + "d" + (char)1;

        using var scenario = new TemporaryScenario(awkward);

        CommandResult result = CommandRunner.Run("device", "preview", scenario.Path);

        Assert.Equal(0, result.ExitCode);

        using JsonDocument report = JsonDocument.Parse(result.StandardOutput);

        Assert.Equal(awkward, report.RootElement.GetProperty("volumeLabel").GetString());
    }

    /// <summary>
    /// A scenario file written to the system temporary directory and removed after.
    /// </summary>
    /// <remarks>
    /// Never inside the repository: a test that leaves a scenario behind changes what
    /// the next run of the tool sees. The label is written through a YAML double quoted
    /// scalar, so the two characters that are special there are escaped and everything
    /// else travels literally.
    /// </remarks>
    private sealed class TemporaryScenario : IDisposable
    {
        public TemporaryScenario(string volumeLabel)
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"vpl-escaping-{Guid.NewGuid():N}.yaml");

            string quoted = volumeLabel
                // Code points as NUMBERS, never as text escape sequences. Measured in
                // this project: a sequence written as text can be normalised into the
                // real character before it reaches the code looking for it, which turns
                // a substitution into a no-op that reads as if it had worked.
                .Replace(((char)92).ToString(), "\\\\", StringComparison.Ordinal)
                .Replace(((char)34).ToString(), "\\\"", StringComparison.Ordinal)
                .Replace(((char)10).ToString(), "\\n", StringComparison.Ordinal)
                .Replace(((char)9).ToString(), "\\t", StringComparison.Ordinal)
                .Replace(((char)1).ToString(), "\\u0001", StringComparison.Ordinal);

            File.WriteAllText(
                Path,
                string.Join(
                    Environment.NewLine,
                    "scenarioSchema: 1",
                    string.Empty,
                    "meta:",
                    "  name: report-escaping",
                    "  description: carries a volume label that tries to write its own fields",
                    "  seed: 1",
                    string.Empty,
                    "device:",
                    "  sizeBytes: 16777216",
                    "  sectorSize: 512",
                    "  removable: true",
                    "  fileSystem: exFAT",
                    $"  volumeLabel: \"{quoted}\""));
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
