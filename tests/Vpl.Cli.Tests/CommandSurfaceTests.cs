using System.Text;
using Vpl.Core;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds the promise the walking skeleton exists to make: a run that injected no
/// fault says so, and ends with a code that tells a pipeline not to trust it.
/// </summary>
/// <remarks>
/// These assertions are deliberately about what did NOT happen - a channel that
/// stayed empty, a report that claims nothing was examined - because this project
/// has measured three times that an assertion on a returned flag survives the very
/// mutation it was written to catch.
///
/// The exit code assertions run against a real process. The unit tests covering
/// exit code precedence stayed green when the entry point was changed to return a
/// constant zero, which is exactly the failure this file exists to catch.
/// </remarks>
public sealed class CommandSurfaceTests
{
    private const string LibraryScenario = "scenarios/dying-pendrive.yaml";

    [Fact]
    public void LibraryScenario_EndsWithFaultNotInjected()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Equal((int)ExitCode.FaultNotInjected, result.ExitCode);
    }

    [Fact]
    public void LibraryScenario_SaysOutLoudThatItProvedNothing()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("proved nothing", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void LibraryScenario_ReportsThatNothingWasInjectedAndNothingPassed()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        // The absence is the point. A report that quietly omitted these would read
        // like a clean run to anything parsing it.
        Assert.Contains("\"faultsInjected\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"rulesPassed\": 0", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"anythingUnexamined\": true", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void LibraryScenario_KeepsProseOutOfTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.Contains("\"exitCode\": 12", result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("proved nothing", result.StandardOutput, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("")]
    public void AskingForHelp_SucceedsAndLeavesTheErrorChannelEmpty(string flag)
    {
        // The empty case is the tool run with nothing after it, which the rules put
        // in the same group as the two flags rather than among mistakes.
        string[] arguments = flag.Length == 0 ? [] : [flag];

        CommandResult result = CommandRunner.Run(arguments);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.Equal(string.Empty, result.StandardError);
        Assert.Contains("Usage:", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void Help_ListsEveryExitCodeInTheContract()
    {
        CommandResult result = CommandRunner.Run("--help");

        foreach (ExitCode code in Enum.GetValues<ExitCode>())
        {
            Assert.Contains(ContractName(code), result.StandardOutput, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Help_LeavesNoExitCodeWithoutAWordedDescription()
    {
        CommandResult result = CommandRunner.Run("--help");

        // An unrendered key prints as its own name in brackets rather than blank, so
        // a code added without a description shows up here instead of in a release.
        Assert.DoesNotContain("[help.", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_SucceedsAndPutsThePlanOnTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.Contains("\"removable\": true", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_NamesWhatTheScenarioLeftUnsaidInsteadOfInventingIt()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        // The library scenario states no sectorSize. The preview must say so rather
        // than print a plausible number - the format contract does not make the field
        // mandatory, so any default here would be invented contract.
        Assert.Contains("\"sectorSize\": null", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"unspecified\": [\"sectorSize\"]", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_SaysOutLoudThatRemovabilityDecidesWriteCaching()
    {
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Contains("write caching", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("unflushed-write-cache", result.StandardError, StringComparison.Ordinal);

        // The warning is prose and must not leak into the data a pipeline reads.
        Assert.DoesNotContain("write caching", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void DevicePreview_CreatesNothing()
    {
        // The preview exists to answer "what will this device be" without starting
        // anything. Nothing it does may leave a device behind.
        CommandResult result = CommandRunner.Run("device", "preview", LibraryScenario);

        Assert.Equal((int)ExitCode.Ok, result.ExitCode);
        Assert.DoesNotContain("created", result.StandardError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DevicePreview_OnAScenarioCarryingACommandField_IsRefusedLikeARun()
    {
        string path = Path.Combine(Path.GetTempPath(), "vpl-preview-guard.yaml");
        File.WriteAllLines(path, ["schemaVersion: 1", "device:", "  sizeBytes: 1000", "command: calc.exe"]);
        try
        {
            CommandResult result = CommandRunner.Run("device", "preview", path);

            // The shape guard runs on every path that reads a scenario, not only on run.
            // A preview that skipped it would read a scenario the run would refuse.
            Assert.Equal((int)ExitCode.Config, result.ExitCode);
            Assert.Equal(string.Empty, result.StandardOutput);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Help_ListsTheDevicePreviewCommand()
    {
        CommandResult result = CommandRunner.Run("--help");

        // Every command the tool accepts is in the help and the other way round.
        Assert.Contains("device preview", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void BadInvocation_WritesNothingAtAllToTheDataChannel()
    {
        CommandResult result = CommandRunner.Run("frobnicate");

        // A script that redirected the data channel to a file must get an empty file
        // for a run that failed, never a file holding half a result.
        Assert.Equal(string.Empty, result.StandardOutput);
        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    /// <summary>
    /// The published name of an exit code, worked out here from the enum member
    /// independently of the way the tool works it out. Two derivations that agree
    /// are evidence, one shared helper called twice is not.
    /// </summary>
    private static string ContractName(ExitCode code)
    {
        string name = code.ToString();
        var builder = new StringBuilder();

        foreach (char letter in name)
        {
            if (builder.Length > 0 && char.IsUpper(letter))
            {
                builder.Append('_');
            }

            builder.Append(char.ToUpperInvariant(letter));
        }

        return builder.ToString();
    }
}
