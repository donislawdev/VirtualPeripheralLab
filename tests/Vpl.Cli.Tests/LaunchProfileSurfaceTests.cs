using Vpl.Core;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds what the command line does when it is pointed at a launch profile.
/// </summary>
/// <remarks>
/// Against a real process, for the reason ADR-15 records: unit tests over the exit
/// code logic all stayed green when the entry point was changed to return a constant
/// zero. Everything here is about the number another team's pipeline sees and the
/// sentences a person reads before deciding to trust a command.
///
/// 🔴 THE PROFILE IS ONLY EVER READ BECAUSE THE USER NAMED IT. There is no test for
/// "finds a profile next to the scenario" because there must never be such behaviour -
/// an archive would then carry one along, and unpacking somebody's download would be
/// enough to hand them execution (ADR-31). The absence is asserted below rather than
/// left as a gap.
///
/// Files go into the test's own temporary directory. Nothing here starts a process,
/// creates a device or writes inside the project.
/// </remarks>
public sealed class LaunchProfileSurfaceTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-launch-" + Guid.NewGuid().ToString("N"));

    public LaunchProfileSurfaceTests() => Directory.CreateDirectory(this.directory);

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

    private string Write(string name, string content)
    {
        string path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string AScenario() => this.Write(
        "scenario.yaml",
        "schemaVersion: 1\ndevice:\n  sizeBytes: 16777216\n  sectorSize: 512\n  removable: true\n");

    [Fact]
    public void AProfileIsShownInThreeFormsBeforeAnythingElseIsSaidAboutIt()
    {
        string profile = this.Write("profile.yaml", "executable: app.exe\narguments:\n  - --go\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Contains("app.exe --go", result.StandardError, StringComparison.Ordinal);

        // The byte form is the one that settles an argument, so its absence would make
        // the other two unfalsifiable. 61 70 70 is "app".
        Assert.Contains("61 70 70", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The one that matters: a hidden character never reaches the terminal.
    /// </summary>
    /// <remarks>
    /// U+202E reverses writing direction, so "raport{RLO}exe.txt" renders as if it
    /// ended in .exe reversed - the classic way a program is made to look like a text
    /// file. The form meant for reading must not carry it, the revealed form must name
    /// it, and the tool must say out loud that the value is not what it looks like.
    /// </remarks>
    [Fact]
    public void AHiddenReorderingCharacterIsNeverPassedThroughToTheTerminal()
    {
        var override0 = (char)0x202E;
        string profile = this.Write(
            "hostile.yaml", $"executable: app.exe\narguments:\n  - \"raport{override0}exe.txt\"\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.DoesNotContain(override0, result.StandardError);
        Assert.Contains("\\u202E", result.StandardError, StringComparison.Ordinal);

        // E2 80 AE is U+202E in UTF-8. The byte form has to show what the other two
        // cannot, otherwise a reader whose editor is scrambled has nothing left.
        Assert.Contains("E2 80 AE", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void AProfileWithoutAnExecutableIsRefusedRatherThanIgnored()
    {
        string profile = this.Write("empty.yaml", "arguments:\n  - --go\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
    }

    [Fact]
    public void TheFlagWithoutAPathEndsTheRunRatherThanEatingTheNextWord()
    {
        // Treating the next word as the value would let a mistyped flag swallow the
        // scenario path, and the run would then report a missing file - sending
        // somebody to look for a file that is fine.
        CommandResult result = CommandRunner.Run("run", this.AScenario(), "--launch-profile");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    [Fact]
    public void AProfileThatIsNotThereIsNamedRatherThanPassedOver()
    {
        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", Path.Combine(this.directory, "absent.yaml"));

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("absent.yaml", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The absence that is a decision: a profile beside the scenario is not found.
    /// </summary>
    /// <remarks>
    /// Written as a test because the behaviour it forbids is the one a later session
    /// would add as a convenience. Scenarios travel in archives, and an archive carries
    /// a whole directory - so a tool that looked beside the scenario would execute
    /// whatever the archive brought along, with no bug required and nobody at fault.
    /// </remarks>
    [Fact]
    public void AProfileSittingBesideTheScenarioIsNotFoundOnItsOwn()
    {
        string scenario = this.AScenario();
        this.Write("launch-profile.yaml", "executable: shouldNeverRun.exe\n");
        this.Write("vpl-launch.yaml", "executable: shouldNeverRun.exe\n");
        this.Write("profile.yaml", "executable: shouldNeverRun.exe\n");

        CommandResult result = CommandRunner.Run("run", scenario);

        Assert.DoesNotContain("shouldNeverRun", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("shouldNeverRun", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTheFlagNothingAboutLaunchingIsSaidAtAll()
    {
        // A run nobody asked to launch anything must not grow a paragraph about it.
        CommandResult result = CommandRunner.Run("run", this.AScenario());

        Assert.DoesNotContain("does not start applications", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void ThisVersionSaysPlainlyThatItStartedNothing()
    {
        string profile = this.Write("profile.yaml", "executable: app.exe\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        // Rule 1. A run that read a launch profile and did not act on it says so,
        // rather than leaving the reader to assume the program ran.
        Assert.Contains("does not start applications", result.StandardError, StringComparison.Ordinal);
    }
}
