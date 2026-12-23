using Vpl.Core;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds that a refused scenario reaches a pipeline as a refusal.
/// </summary>
/// <remarks>
/// Against a real process, for the reason ADR-15 records: the unit tests covering
/// exit code precedence all stayed green when the entry point was changed to return
/// a constant zero. Everything below is about the number another team's CI sees.
///
/// The files are written into the test's own temporary directory and removed after.
/// Nothing here creates a device, nothing here is written inside the project, and
/// nothing here needs a scenario the repository ships.
/// </remarks>
public sealed class IntakeRefusalTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-intake-" + Guid.NewGuid().ToString("N"));

    public IntakeRefusalTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over, and
            // saying nothing about it is worse than the leftover.
            Console.Error.WriteLine($"Could not remove the temporary directory {this.directory}.");
        }
    }

    private string Write(string name, string content)
    {
        string path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>The control. An ordinary scenario is not refused by any of this.</summary>
    /// <remarks>
    /// Five refusals that all fire are indistinguishable from a tool that refuses
    /// every file. This one has to reach the run and come back with the code that
    /// says the run proved nothing, which is a completely different number.
    /// </remarks>
    [Fact]
    public void AnOrdinaryScenarioIsNotRefused()
    {
        CommandResult result = CommandRunner.Run("run", "scenarios/dying-pendrive.yaml");

        Assert.Equal((int)ExitCode.FaultNotInjected, result.ExitCode);
    }

    [Fact]
    public void AnAliasIsRefusedBeforeAnythingIsBuilt()
    {
        string path = this.Write("alias.yaml", "base: &b\n  sizeBytes: 1\ncopy: *b\n");

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);
        Assert.Contains("alias", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 🔴 A file another program holds is named. Until 2026-12-23 both commands ended with code 5 and
    /// printed nothing at all, so nobody could tell what to do about it.
    /// </summary>
    [Fact]
    public void AFileAnotherProgramHoldsIsNamed()
    {
        string path = this.Write("held.yaml", "scenarioSchema: 1\n");
        using FileStream held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);

        foreach (string[] command in new string[][] { ["run", path], ["device", "preview", path] })
        {
            CommandResult result = CommandRunner.Run(command);

            Assert.Equal((int)ExitCode.Io, result.ExitCode);
            Assert.Contains("could not be read: " + path, result.StandardError, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnAnchorIsRefused()
    {
        string path = this.Write("anchor.yaml", "anchor: &a 1\nother: 2\n");

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);
    }

    [Fact]
    public void AnExplicitTypeTagIsRefused()
    {
        string path = this.Write("tag.yaml", "value: !!python/object:os.system 1\n");

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);
    }

    /// <summary>A file nested past the limit is refused rather than walked.</summary>
    /// <remarks>
    /// A hundred thousand levels in two hundred kilobytes. Before 2026-08-23 this file
    /// was read, and the recursive walks downstream would have gone as deep as it
    /// asked - which in .NET ends the PROCESS rather than the command, so there would
    /// have been no exit code at all and no report of any kind.
    /// </remarks>
    [Fact]
    public void AFileNestedPastTheLimitIsRefused()
    {
        string deep = "a: " + new string('[', 100_000) + "1" + new string(']', 100_000);
        string path = this.Write("deep.yaml", deep);

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);
    }

    /// <summary>A file over the size limit is refused without being read.</summary>
    [Fact]
    public void AFileOverTheSizeLimitIsRefused()
    {
        string path = this.Write("big.yaml", "list: [" + string.Join(",", Enumerable.Repeat("x", 600_000)) + "]");

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);

        // 🔴 THE SIZE AND NOT ONLY THE CODE, and the reason is measured rather than
        // tidy. TWO guards refuse this file with the same exit code: the one that reads
        // the directory entry and refuses before opening anything, and the hard stop
        // that gives up part way through the stream. The mutation registry showed on
        // 2026-09-03 that disabling the first left this test green, so the test was
        // pinning neither.
        //
        // They answer differently in the one place a person looks: the early one names
        // the file's real length, the late one can only say the limit plus one, because
        // by then it has stopped counting. Asserting the real length is what says WHICH
        // guard replied - and the early one is the only one whose sentence, "refused
        // before reading it", is true.
        Assert.Contains(
            $"{new FileInfo(path).Length}",
            result.StandardError,
            StringComparison.Ordinal);
    }

    /// <summary>Every command takes the same path, not only the one that runs.</summary>
    /// <remarks>
    /// The sequence used to exist three times, once per command, and a check added to
    /// a sequence written out three times gets added twice. This asserts the preview
    /// refuses the same file the run refuses, which is the property that would break
    /// first if the copies ever came back.
    /// </remarks>
    [Fact]
    public void ThePreviewRefusesWhatTheRunRefuses()
    {
        string path = this.Write("alias-preview.yaml", "base: &b\n  sizeBytes: 1\ncopy: *b\n");

        CommandResult result = CommandRunner.Run("device", "preview", path);

        Assert.Equal((int)ExitCode.InputRefused, result.ExitCode);
    }

    /// <summary>A file holding several documents is refused, not half used.</summary>
    /// <remarks>
    /// Measured on the real tool before the refusal existed: the preview printed the
    /// first document's device, exited zero, and never mentioned the second. A
    /// pipeline reading that zero was told the whole file had been used.
    ///
    /// Against a real process because that zero is the thing that was wrong, and a
    /// unit test asserting a result object would not have seen it.
    /// </remarks>
    [Fact]
    public void AFileWithSeveralDocumentsIsRefused()
    {
        string path = this.Write(
            "multi.yaml",
            "device:\n  sizeBytes: 100\n  removable: true\n---\ndevice:\n  sizeBytes: 999999\n");

        CommandResult result = CommandRunner.Run("device", "preview", path);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("more than one", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A malformed file names the line, and stays a CONFIG error.</summary>
    /// <remarks>
    /// The distinction the exit codes carry: a refusal in the twenties means the tool
    /// will not read the file, and CONFIG means it read it and the file is wrong.
    /// Collapsing the two would tell somebody with a typo that their file looks
    /// hostile.
    /// </remarks>
    [Fact]
    public void AMalformedFileNamesTheLineAndStaysAConfigError()
    {
        string path = this.Write("malformed.yaml", "timeline:\n  - apply: [unclosed\n");

        CommandResult result = CommandRunner.Run("run", path);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("line 3", result.StandardError, StringComparison.Ordinal);
    }
}
