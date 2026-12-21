using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vpl.Core.Devices;
using Vpl.Tests;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// What the project website says about the program is what the program says today.
/// </summary>
/// <remarks>
/// 🔴 THE WEBSITE NEVER TYPES OUT WHAT THE PROGRAM CAN SAY. Its list of commands, its exit
/// codes with their meanings, the fault names and the version come from
/// <c>web/data/facts/vpl.json</c>, and this test works that file out from the program
/// itself: the help screen of the real tool, run as a process the way a person runs it, the
/// fault names of the core, and the version the build stamps into both executables. When
/// any of them changes, this fails until the file is written again:
///
/// <code>$env:VPL_WRITE_SITE_FACTS = "1"; dotnet test tests/Vpl.Cli.Tests -- --filter-class "*SiteFactsTests"</code>
///
/// and the site's diff is read before it is committed.
///
/// The help is parsed by a function over text, so its canaries feed it a help screen with a
/// command and a code that must be found, and one without the exit code heading, which must
/// be refused rather than read as a tool with no exit codes.
///
/// ⚠️ WHAT THIS DOES NOT SEE. The sentences of the website that are not facts - what a fault
/// is for, how to read a run - are compared with nothing. The Polish site translates the
/// program's words in its own language file, and the build stops when a word is missing
/// there, not when an English sentence it translates has changed.
/// </remarks>
public sealed partial class SiteFactsTests
{
    /// <summary>The facts file, relative to the repository root.</summary>
    private const string FactsFile = "web/data/facts/vpl.json";

    /// <summary>Set to 1 to write the facts file rather than only compare it.</summary>
    private const string WriteVariable = "VPL_WRITE_SITE_FACTS";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        // The file is data the site reads, never HTML, and the help's <scenario-file> has to
        // stay readable in a diff rather than turn into escape sequences.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public void TheWebsiteFactsAreWhatTheProgramSaysToday()
    {
        string root = CommandRunner.RepositoryRoot();
        string path = Path.Combine(root, FactsFile);

        CommandResult help = CommandRunner.Run("--help");
        Assert.Equal(0, help.ExitCode);
        string expected = Serialise(Facts(help.StandardOutput, root));

        // A floor, so that a reader returning nothing cannot pass as a program with nothing to say.
        ProgramFacts facts = Facts(help.StandardOutput, root);
        Assert.True(
            facts.Commands.Count >= 3 && facts.ExitCodes.Count >= 10 && facts.Faults.Count >= 6,
            $"Only {facts.Commands.Count} commands, {facts.ExitCodes.Count} exit codes and "
            + $"{facts.Faults.Count} faults were read, so the comparison below would prove nothing.");

        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, expected, new UTF8Encoding(false));
        }

        string actual = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).ReplaceLineEndings("\n") : string.Empty;
        Assert.True(
            actual == expected,
            $"{FactsFile} no longer says what the program says. Write it again with {WriteVariable}=1 "
            + "(see the remarks of this test), then read the website's diff before committing it.");
    }

    [Fact]
    public void TheHelpReaderFindsEveryCommandAndEveryExitCode()
    {
        const string sample =
            "vpl - a summary line.\n\n"
            + "Usage:\n"
            + "  vpl run <scenario-file>  Run a scenario.\n"
            + "  vpl --help               Show this help.\n\n"
            + "Exit codes:\n"
            + "    0  OK               The run succeeded.\n"
            + "  130  INTERRUPTED      Interrupted by the user.\n";

        (IReadOnlyList<Command> commands, IReadOnlyList<Code> codes) = ReadHelp(sample);

        Assert.Equal(["vpl run <scenario-file>", "vpl --help"], commands.Select(c => c.Invocation));
        Assert.Equal("Run a scenario.", commands[0].Description);
        Assert.Equal([0, 130], codes.Select(c => c.Value));
        Assert.Equal("INTERRUPTED", codes[1].Name);
        Assert.Equal("Interrupted by the user.", codes[1].Meaning);
    }

    [Fact]
    public void AHelpScreenWithoutItsExitCodesIsRefusedRatherThanReadAsNone()
    {
        const string sample = "Usage:\n  vpl run <scenario-file>  Run a scenario.\n";

        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => ReadHelp(sample));
        Assert.Contains("Exit codes:", refused.Message, StringComparison.Ordinal);
    }

    private static ProgramFacts Facts(string help, string root)
    {
        string text = help.ReplaceLineEndings("\n");
        (IReadOnlyList<Command> commands, IReadOnlyList<Code> codes) = ReadHelp(text);
        return new ProgramFacts(Version(root), text.TrimEnd('\n'), commands, codes, FaultNamesOfTheCore());
    }

    private static string Serialise(ProgramFacts facts) =>
        JsonSerializer.Serialize(
            new
            {
                version = facts.Version,
                help = facts.Help,
                commands = facts.Commands.Select(c => new { invocation = c.Invocation, description = c.Description }),
                exitCodes = facts.ExitCodes.Select(c => new { code = c.Value, name = c.Name, meaning = c.Meaning }),
                faults = facts.Faults,
            },
            Json) + "\n";

    /// <summary>The commands and the exit codes of a help screen, in the order it prints them.</summary>
    internal static (IReadOnlyList<Command> Commands, IReadOnlyList<Code> Codes) ReadHelp(string help)
    {
        string[] lines = help.ReplaceLineEndings("\n").Split('\n');
        int usage = Array.IndexOf(lines, "Usage:");
        int exitCodes = Array.IndexOf(lines, "Exit codes:");
        if (usage < 0 || exitCodes < 0)
        {
            throw new InvalidDataException(
                "The help screen has no 'Usage:' or no 'Exit codes:' heading, so it cannot be read.");
        }

        var commands = new List<Command>();
        foreach (string line in lines.Skip(usage + 1).TakeWhile(l => l.Length > 0))
        {
            Match m = UsageLine().Match(line);
            if (!m.Success)
            {
                throw new InvalidDataException($"A usage line could not be read: '{line}'.");
            }

            commands.Add(new Command(m.Groups[1].Value, m.Groups[2].Value));
        }

        var codes = new List<Code>();
        foreach (string line in lines.Skip(exitCodes + 1).TakeWhile(l => l.Length > 0))
        {
            Match m = ExitCodeLine().Match(line);
            if (!m.Success)
            {
                throw new InvalidDataException($"An exit code line could not be read: '{line}'.");
            }

            codes.Add(new Code(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[2].Value, m.Groups[3].Value));
        }

        return (commands, codes);
    }

    private static List<string> FaultNamesOfTheCore() =>
        [.. typeof(FaultNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal)];

    private static string Version(string root)
    {
        string props = File.ReadAllText(Path.Combine(root, "Directory.Build.props"), Encoding.UTF8);
        Match m = VersionElement().Match(props);
        return m.Success
            ? m.Groups[1].Value
            : throw new InvalidDataException("Directory.Build.props names no <Version>.");
    }

    private sealed record ProgramFacts(string Version, string Help, IReadOnlyList<Command> Commands, IReadOnlyList<Code> ExitCodes, IReadOnlyList<string> Faults);

    internal sealed record Command(string Invocation, string Description);

    internal sealed record Code(int Value, string Name, string Meaning);

    [GeneratedRegex("^  (\\S.*?\\S)\\s{2,}(\\S.*)$", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex UsageLine();

    [GeneratedRegex("^\\s*(\\d+)  ([A-Z_]+)\\s+(\\S.*)$", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex ExitCodeLine();

    [GeneratedRegex("<Version>([^<]+)</Version>", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex VersionElement();
}
