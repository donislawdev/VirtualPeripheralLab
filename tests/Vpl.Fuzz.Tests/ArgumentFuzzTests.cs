using CsCheck;
using Vpl.Cli;
using Vpl.Cli.Tests;
using Vpl.Core;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>What somebody types after vpl, mistyped, repeated, cut short or pasted from elsewhere.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class ArgumentFuzzTests
{
    private static readonly string[] Flags = [CommandOptions.LaunchProfileFlag, CommandOptions.AllowLaunchFlag, CommandOptions.JUnitFlag];

    /// <summary>
    /// Every word is accounted for or the line is refused, and a launch is allowed only by the word
    /// that allows it. A word nobody read would be a wish the program ignored in silence.
    /// </summary>
    [Fact]
    public void NoWordOfTheLineIsLost() =>
        Gen.Select(Word.Array[0, 8], Gen.Int[0, 3], Gen.Int[0, 2]).Holds(
            10_000,
            drawn =>
            {
                (string[] words, int flags, int most) = drawn;
                CommandOptions options = CommandOptions.From(words, Flags[..flags], most);

                if (options.MalformedOptionMessageKey is { } said)
                {
                    // A key without a sentence comes back in brackets.
                    Assert.NotEqual($"[{said}]", Messages.Render(said, options.MalformedOptionArgument ?? string.Empty));
                    return;
                }

                string?[] understood =
                [
                    .. options.Arguments,
                    .. options.LaunchProfilePath is { } profile ? [CommandOptions.LaunchProfileFlag, profile] : Array.Empty<string>(),
                    .. options.JUnitPath is { } report ? [CommandOptions.JUnitFlag, report] : Array.Empty<string>(),
                    .. words.Where(word => options.LaunchAllowed && word == CommandOptions.AllowLaunchFlag),
                ];

                Assert.Equal(words.Order(StringComparer.Ordinal), understood.Order(StringComparer.Ordinal));
                Assert.True(options.Arguments.Length <= most);
                Assert.All([options.LaunchProfilePath, options.JUnitPath], path => Assert.False(path is not null && string.IsNullOrWhiteSpace(path), "an empty path was accepted"));
            },
            Show);

    /// <summary>
    /// The program itself, started with such a line. Few, because each one is a process.
    /// </summary>
    /// <remarks>
    /// NOTHING HERE CAN CREATE A DEVICE OR A FILE. No word drawn names a scenario that exists, and
    /// --junit comes only with the dash that sends the report to the output.
    /// </remarks>
    [Fact]
    public void TheProgramAnswersAnyLineWithADocumentedCode() =>
        Gen.Select(Command, Gen.OneOf(Word.Where(word => word != CommandOptions.JUnitFlag).Select(word => new[] { word }), Gen.Const(ReportToOutput)).Array[0, 3])
            .Select(drawn => (string[])[.. drawn.Item1, .. drawn.Item2.SelectMany(words => words)])
            .Holds(
                16,
                words =>
                {
                    CommandResult answer = CommandRunner.Run(words);

                    Assert.Contains((ExitCode)answer.ExitCode, (ExitCode[])[ExitCode.Ok, ExitCode.Usage, ExitCode.Config, ExitCode.InputRefused]);
                    Assert.False(answer.ExitCode != 0 && string.IsNullOrWhiteSpace(answer.StandardError), "refused without a word of why");
                    Assert.DoesNotContain(answer.StandardError, character => char.IsControl(character) && character is not ('\r' or '\n'));
                },
                words => string.Join(' ', words.Select(Inputs.Show)));

    private static readonly string[] ReportToOutput = [CommandOptions.JUnitFlag, CommandOptions.DataChannel];

    // "device hold" is not among them: it needs no file, so half of what is drawn here would make a real device.
    private static readonly Gen<string[]> RealCommand = Gen.OneOf<string[]>(["run"], ["device", "preview"], ["device", "create"]);

    /// <summary>Mostly a command there is, because a line without one is answered before the rest of it is read.</summary>
    private static readonly Gen<string[]> Command = Gen.Frequency(
        (3, RealCommand),
        (1, Gen.OneOf<string[]>(["device"], ["Run"], ["--help"], [])));

    /// <summary>A flag, a flag with something wrong in it, or any text. Never a null character, which no program can be given.</summary>
    private static readonly Gen<string> Word = Gen.OneOf(
        Gen.OneOf([.. Flags, CommandOptions.DataChannel, "", " ", "--", "--help", "--Allow-Launch", "--allow-launch=yes", "no-such-scenario.yaml"]),
        Inputs.Text(12).Where(text => !text.Contains('\0', StringComparison.Ordinal)));

    private static string Show((string[] Words, int Flags, int Most) drawn) =>
        $"{string.Join(' ', drawn.Words.Select(Inputs.Show))} with {drawn.Flags} flags known and room for {drawn.Most}";
}
