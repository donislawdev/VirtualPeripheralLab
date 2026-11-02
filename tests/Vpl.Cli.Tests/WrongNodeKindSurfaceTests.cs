using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds W15 on the command line: a field written as the wrong node kind ends the run with
/// code 3 and names the field (ADR-60), and a value from the file never reaches the terminal
/// with its control characters intact (S03).
/// </summary>
/// <remarks>
/// Against the built tool, the shape this suite is built on: the promise is about the
/// number a pipeline sees and the line a person reads.
///
/// 🔴 NOTHING HERE CAN MAKE A DEVICE. No command line carries --allow-launch, every refusal
/// asserted here happens before a device would be asked for, and the one test that names a
/// launch profile uses a scenario whose device block cannot be built.
///
/// 🔴 EVERY CONTROL CHARACTER IS WRITTEN AS A NUMBER. This project measured a text escape
/// sequence being turned into the real character on its way into a file, which makes a
/// test about that character pass without testing anything.
/// </remarks>
public sealed class WrongNodeKindSurfaceTests : IDisposable
{
    private const char Escape = (char)27;
    private const char Backslash = (char)92;

    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-node-kind-" + Guid.NewGuid().ToString("N"));

    public WrongNodeKindSurfaceTests() => Directory.CreateDirectory(this.directory);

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

    /// <summary>A scenario: the shared header and then whatever the test is about.</summary>
    private string Scenario(params string[] lines) => this.Write(
        "scenario.yaml", string.Join("\n", [.. ScenarioFixture.Header, .. lines]) + "\n");

    private string Write(string name, string content)
    {
        string path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>The escape sequence that turns what follows red, as YAML spells it in quotes.</summary>
    private static string YamlEscapeThenRed => Backslash + "x1B[31m";

    /// <summary>The revealed form VerbatimDisplay gives the escape character.</summary>
    private static string RevealedEscape => Backslash + "u001B";

    /// <summary>🔴 B01: the silent green. One rule as a value, not a list, raised nothing.</summary>
    [Fact]
    public void AnAssertionsSectionThatIsNotAListEndsTheRunWithThree()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario("assertions: data-integrity"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("'assertions' section that is not a list", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAssertionsEntryThatIsNoNameIsNamedByItsPosition()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario(
            "assertions:",
            "  - data-integrity",
            "  - [data-integrity]"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Entry 2 under 'assertions'", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>`timeline: {}` ran with no fault and no word about it.</summary>
    [Fact]
    public void ATimelineThatIsNotAListEndsTheRunWithThree()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario("timeline: {}"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("'timeline' that is not a list", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>🔴 B02, the audit's own example: `fileSystem: [NTFS]` made a RAW device.</summary>
    [Fact]
    public void ADeviceFieldWrittenAsAListIsNamedByThePreview()
    {
        CommandResult result = CommandRunner.Run("device", "preview", this.Scenario(
            "device:",
            "  sizeBytes: 16777216",
            "  sectorSize: 512",
            "  removable: true",
            "  fileSystem: [NTFS]"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Field 'device.fileSystem' is written as a list or a block", result.StandardError, StringComparison.Ordinal);
        Assert.Equal(string.Empty, result.StandardOutput.Trim());
    }

    /// <summary>
    /// 🔴 A launch profile field of the wrong kind starts nothing and shows nothing for consent.
    /// </summary>
    /// <remarks>
    /// The refusal comes before the command is shown, so nobody is asked to agree to a
    /// command the file does not describe. The scenario's device block cannot be built, so
    /// this test stays off the machine even if the refusal were gone.
    /// </remarks>
    [Fact]
    public void ALaunchProfileFieldOfTheWrongKindStartsNothing()
    {
        string profile = this.Write(
            "profile.yaml", "executable: app.exe\nworkingDirectory:\n  - C:/work\n");

        CommandResult result = CommandRunner.Run(
            "run", this.Scenario("device:", "  volumeLabel: NOTHING"), "--launch-profile", profile);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("writes 'workingDirectory' in a form this version does not read", result.StandardError, StringComparison.Ordinal);

        // The three forms of the command are what consent is asked over. Their absence is
        // what says nothing was offered - 61 70 70 is "app" in the byte form.
        Assert.DoesNotContain("61 70 70", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 S03: an unknown rule name carrying an escape sequence never reaches the terminal raw.
    /// </summary>
    [Fact]
    public void AnUnknownRuleNameCarryingAnEscapeIsShownSafeAndSpelledOut()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario(
            "assertions:",
            $"  - \"data{YamlEscapeThenRed}integrity\""));

        Assert.Equal(3, result.ExitCode);
        Assert.DoesNotContain(Escape, result.StandardError);
        Assert.Contains(RevealedEscape, result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>🔴 S03, the second path: a fault name in a refused step.</summary>
    [Fact]
    public void AFaultNameCarryingAnEscapeIsShownSafeAndSpelledOut()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario(
            "timeline:",
            "  - on: { start: true }",
            $"    apply: \"write{YamlEscapeThenRed}error\""));

        // A refused step still asks for a fault, which this run cannot inject (ADR-59).
        Assert.Equal(12, result.ExitCode);
        Assert.DoesNotContain(Escape, result.StandardError);
        Assert.Contains(RevealedEscape, result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>The control: a plain unknown name is quoted as it was written.</summary>
    /// <remarks>
    /// Without it, a run that dropped the name altogether would pass both tests above -
    /// no escape character on the line, because there is no name on the line.
    /// </remarks>
    [Fact]
    public void APlainUnknownRuleNameIsQuotedAsWritten()
    {
        CommandResult result = CommandRunner.Run("run", this.Scenario(
            "assertions:",
            "  - data-integrety"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("'data-integrety'", result.StandardError, StringComparison.Ordinal);
    }
}
