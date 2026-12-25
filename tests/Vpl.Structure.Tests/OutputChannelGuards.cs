using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Standard output carries a command's result and nothing else. Everything a person reads goes to
/// standard error.
/// </summary>
/// <remarks>
/// A script reads <c>vpl run --json</c> through a pipe, and one stray line in front of the document
/// makes it unreadable. The command line tests cover the paths somebody thought to run. The line that
/// breaks this is in the one nobody ran, so the source is read instead.
/// </remarks>
public sealed class OutputChannelGuards
{
    /// <summary>Where standard output is handed to a writer, exactly, per command.</summary>
    private static readonly Dictionary<string, int> ResultsWrittenBy = new(StringComparer.Ordinal)
    {
        ["src/Vpl.Cli/Commands/DeviceCreateCommand.cs"] = 1,
        ["src/Vpl.Cli/Commands/DevicePreviewCommand.cs"] = 1,

        // The JSON report, or the JUnit one. A run prints one of them.
        ["src/Vpl.Cli/Commands/ScenarioRunCommand.cs"] = 2,

        // The help a person asked for is a result.
        ["src/Vpl.Cli/Program.cs"] = 1,
    };

    /// <summary>The one file that sets the console up before the first word is written to it or read from it.</summary>
    private const string SetsTheConsoleUp = "src/Vpl.Cli/Terminal/ConsoleLetters.cs";

    /// <summary>All that file does with the console. None of it writes a word.</summary>
    private static readonly string[] SettingUp =
    [
        "In", "InputEncoding", "IsErrorRedirected", "IsInputRedirected", "IsOutputRedirected", "OpenStandardError", "OpenStandardInput",
        "OpenStandardOutput", "OutputEncoding", "SetError", "SetOut",
    ];

    [Fact]
    public void OnlyTheCommandLineIsBuiltAgainstTheConsole()
    {
        string[] users =
        [
            .. ProjectGraph.OnDisk().Where(unit => unit.Location.StartsWith("src/", StringComparison.Ordinal))
                .Where(unit => AssemblyFacts.Read(ProjectGraph.BuiltPath(unit.Name)).AssemblyReferences.Contains("System.Console", StringComparer.Ordinal))
                .Select(unit => unit.Name),
        ];

        Assert.Equal(["Vpl.Cli"], users);
    }

    [Fact]
    public void StandardOutputIsWrittenOnlyByTheCommandsThatHaveAResult()
    {
        (string File, string[] Problems, int Results)[] read =
        [
            .. Sources.Shipped().Select(path => (Name: CodeShape.NameOf(path), Root: CodeShape.TreeOf(path).GetRoot(TestContext.Current.CancellationToken)))
                .Select(file => (file.Name, (file.Name == SetsTheConsoleUp ? [] : Misuses(file.Root)).Select(use => $"  {file.Name}: {use}").ToArray(), Results(file.Root))),
        ];
        string[] problems = [.. read.SelectMany(file => file.Problems)];

        Assert.True(
            problems.Length == 0,
            "Say Console.Error for anything a person reads, with its words from Messages, and hand Console.Out only to the writer of a "
            + "command's result:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        Assert.Equal(
            ResultsWrittenBy.OrderBy(entry => entry.Key, StringComparer.Ordinal),
            read.Where(file => file.Results > 0).ToDictionary(file => file.File, file => file.Results, StringComparer.Ordinal).OrderBy(entry => entry.Key, StringComparer.Ordinal));
    }

    /// <summary>That file is left out of the check above, so what it does is written down here exactly.</summary>
    [Fact]
    public void SettingTheConsoleUpWritesNothing()
    {
        string path = Assert.Single(Sources.Shipped(), path => CodeShape.NameOf(path) == SetsTheConsoleUp);
        Microsoft.CodeAnalysis.SyntaxNode root = CodeShape.TreeOf(path).GetRoot(TestContext.Current.CancellationToken);

        Assert.Equal(SettingUp, SourceHabits.ConsoleUses(root).Select(use => use.Name.Identifier.ValueText).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Console.WriteLine(words);", "names no channel")]
    [InlineData("Console.Out.WriteLine(words);", "writes to standard output itself")]
    [InlineData("var screen = Console.Out;", "writes to standard output itself")]
    [InlineData("Console.OpenStandardOutput();", "names no channel")]
    [InlineData("Console.Error.WriteLine(\"Something went wrong.\");", "text written in the code")]
    [InlineData("Console.Error.Write($\"{count} files\");", "text written in the code")]
    public void AStrayWriteIsNamed(string body, string expected) =>
        Assert.Contains(expected, Assert.Single(Misuses(Parse(body))), StringComparison.Ordinal);

    [Fact]
    public void ResultsAndMessagesAreLeftAlone()
    {
        Microsoft.CodeAnalysis.SyntaxNode root = Parse("Help.WriteTo(Console.Out); Console.Error.WriteLine(Messages.Render(Messages.Key)); if (Console.IsInputRedirected) { Console.ReadLine(); }");

        Assert.Empty(Misuses(root));
        Assert.Equal(1, Results(root));
    }

    /// <summary>How many times a file hands standard output to a writer.</summary>
    private static int Results(Microsoft.CodeAnalysis.SyntaxNode root) =>
        SourceHabits.ConsoleUses(root).Count(use => use.Name.Identifier.ValueText == "Out" && use.Parent is ArgumentSyntax);

    private static IEnumerable<string> Misuses(Microsoft.CodeAnalysis.SyntaxNode root) =>
        SourceHabits.ConsoleUses(root).Select(use => use.Name.Identifier.ValueText switch
        {
            "Out" => use.Parent is ArgumentSyntax ? null : $"{use.Parent} writes to standard output itself",
            "Error" => WritesALiteral(use) ? $"{use.Parent!.Parent} is text written in the code" : null,
            "ReadLine" or "IsInputRedirected" or "IsErrorRedirected" or "CancelKeyPress" => null,
            string other => $"Console.{other} names no channel, or changes one",
        }).OfType<string>();

    private static bool WritesALiteral(MemberAccessExpressionSyntax channel) =>
        channel.Parent?.Parent is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax or InterpolatedStringExpressionSyntax }, ..] };

    private static Microsoft.CodeAnalysis.SyntaxNode Parse(string body) =>
        Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText($"class C {{ void M() {{ {body} }} }}", CodeShape.Language, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot(TestContext.Current.CancellationToken);
}
