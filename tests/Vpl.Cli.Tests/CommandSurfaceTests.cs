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

    /// <summary>
    /// One command named outright, so that the help cannot quietly stop listing it.
    /// </summary>
    /// <remarks>
    /// This test used to carry a comment promising both directions while checking one,
    /// for one command - the shape OBS-16 was raised about. The promise is gone and
    /// the work moved to EveryCommandTheHelpAdvertisesIsKnownToTheTool.
    ///
    /// It is kept rather than deleted because a substring assertion turns out to cover
    /// the one case the general guard cannot see: a renderer that SKIPS a catalogue
    /// entry. The general guard walks what help lists, so an entry missing from that
    /// list is missing from its walk too. Measured 2026-08-22 - a renderer made to drop
    /// the second entry left every other assertion green and reddened this one.
    /// </remarks>
    [Fact]
    public void Help_ListsTheDevicePreviewCommand()
    {
        CommandResult result = CommandRunner.Run("--help");

        Assert.Contains("device preview", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// A scenario path nothing can act on, so that asking whether a command EXISTS
    /// never runs one for real.
    /// </summary>
    private const string UnusableScenario = "vpl-help-guard-no-such-scenario.yaml";

    /// <summary>
    /// Every command the help advertises is a command the tool actually knows.
    /// </summary>
    /// <remarks>
    /// This is the assertion the old one only claimed to be. Its predecessor looked
    /// for the substring "device preview" in the help text and never asked the tool
    /// anything - so when a mutation removed the dispatch branch on 2026-08-20, six
    /// tests reddened and that one stayed green while help advertised a command the
    /// tool answered USAGE to.
    ///
    /// WHAT THIS DOES NOT CHECK, written here rather than discovered later, and
    /// MEASURED rather than reasoned about - the first draft of this paragraph claimed
    /// a gap that turned out not to exist, and a mutation said so.
    ///
    /// It cannot prove the other direction - that the tool dispatches nothing help
    /// leaves out - because there is no way from outside to enumerate every string the
    /// tool might accept. That direction is held by two things instead. By
    /// CONSTRUCTION: dispatch and help read the same array, so neither can carry a
    /// command the other does not. And by Help_ListsTheDevicePreviewCommand, which
    /// names one command outright - measured 2026-08-22, a renderer made to skip a
    /// catalogue entry reddens it. That named test is the only thing standing between
    /// a skipped entry and silence, which is the whole reason it survives next to this
    /// one instead of being replaced by it.
    ///
    /// THE GAP THAT REALLY IS OPEN: a command skipped by the renderer that is not the
    /// one that test names. Nothing would notice.
    ///
    /// A command deleted from BOTH sides is also invisible here, and deliberately so.
    /// That case belongs to the surface parity registry, which is hand maintained with
    /// a floor under it exactly so a function cannot be quietly tidied away - measured
    /// the same day: a catalogue entry renamed out of existence reddens that guard and
    /// none of these.
    /// </remarks>
    [Fact]
    public void EveryCommandTheHelpAdvertisesIsKnownToTheTool()
    {
        foreach (string[] command in CommandsAdvertisedInHelp())
        {
            int code = CommandRunner.Run([.. command, UnusableScenario]).ExitCode;

            Assert.False(
                code == (int)ExitCode.Ok,
                $"'{string.Join(' ', command)}' reported success on a scenario path that does not "
                + "exist. This guard rests on no command being able to act without its file. "
                + "Rework it before trusting it again.");

            Assert.False(
                code == (int)ExitCode.Usage,
                $"The help advertises '{string.Join(' ', command)}' and the tool answers USAGE to "
                + "it. Either the command was removed and the help was not, or the help was "
                + "written for a command nobody built.");
        }
    }

    /// <summary>
    /// The floor under the assertion above.
    /// </summary>
    /// <remarks>
    /// That test walks a collection, and an empty collection has nothing to fail on -
    /// so a parser that stopped understanding the help layout would pass it while
    /// checking nothing at all. This project has measured that shape four times in
    /// its own guards.
    ///
    /// The floor is structural rather than a count: the parsed set must be non empty
    /// AND must contain the one command the tool has had since the walking skeleton.
    /// A count would need editing every time a command is added, and a number edited
    /// that often stops being read.
    /// </remarks>
    [Fact]
    public void TheHelpParserFoundRealCommandsBeforeItFoundNothingWrong()
    {
        string[][] commands = CommandsAdvertisedInHelp();

        Assert.NotEmpty(commands);
        Assert.Contains(commands, command => command is ["run"]);
    }

    /// <summary>
    /// The negative control: the probe can tell a real command from an invented one.
    /// </summary>
    /// <remarks>
    /// Without this, a probe that answered "recognised" to everything would satisfy
    /// the assertion above no matter what the tool did. A positive control alone
    /// proves the question was asked, never that the answer discriminates.
    /// </remarks>
    [Fact]
    public void ACommandTheHelpDoesNotAdvertiseIsRejected()
    {
        string[][] advertised = CommandsAdvertisedInHelp();
        Assert.DoesNotContain(advertised, command => command is ["frobnicate"]);

        CommandResult result = CommandRunner.Run("frobnicate", UnusableScenario);

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    /// <summary>
    /// A wrong command is answered with the commands that are right.
    /// </summary>
    /// <remarks>
    /// The message that used to answer an unknown command named ONE command as though
    /// it were the only one, so somebody typing "vpl device" was told about "vpl run".
    /// That was true when the tool had a single command and quietly stopped being true.
    ///
    /// Checked against the commands the help advertises rather than a written list, so
    /// this cannot be the third hand maintained copy of the very thing OBS-16 was about.
    /// </remarks>
    [Fact]
    public void AnUnknownCommandIsAnsweredWithTheCommandsThatDoExist()
    {
        CommandResult result = CommandRunner.Run("frobnicate");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);

        foreach (string[] command in CommandsAdvertisedInHelp())
        {
            Assert.Contains(
                string.Join(' ', command),
                result.StandardError,
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The commands named in the usage block of the real tool's help output.
    /// </summary>
    /// <remarks>
    /// Read from the built binary rather than from the catalogue type, because this
    /// suite deliberately does not call into the tool's own code: the promise being
    /// kept is what a person and a pipeline observe from outside.
    ///
    /// The block runs from the usage heading to the first blank line. On each line
    /// the invocation is separated from its description by at least two spaces, which
    /// the renderer guarantees by padding to the longest invocation. Words end at the
    /// first argument placeholder or flag, so "vpl --help" yields no command - asking
    /// for help is a flag rather than a command, and the parity registry records why.
    /// </remarks>
    private static string[][] CommandsAdvertisedInHelp()
    {
        string help = CommandRunner.Run("--help").StandardOutput;
        var commands = new List<string[]>();
        bool inUsage = false;

        foreach (string line in help.Split('\n'))
        {
            string trimmed = line.Trim();

            if (!inUsage)
            {
                inUsage = trimmed.Equals("Usage:", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.Length == 0)
            {
                break;
            }

            int gap = trimmed.IndexOf("  ", StringComparison.Ordinal);
            string invocation = gap < 0 ? trimmed : trimmed[..gap];

            string[] tokens = invocation.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || !tokens[0].Equals("vpl", StringComparison.Ordinal))
            {
                continue;
            }

            string[] words = [.. tokens
                .Skip(1)
                .TakeWhile(token => !token.StartsWith('<') && !token.StartsWith('-'))];

            if (words.Length > 0)
            {
                commands.Add(words);
            }
        }

        return [.. commands];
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
