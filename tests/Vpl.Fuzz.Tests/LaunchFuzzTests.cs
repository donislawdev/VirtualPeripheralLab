using System.Diagnostics;
using System.Globalization;
using System.Text;
using CsCheck;
using Vpl.Adapters.Launch;
using Vpl.Core.Runs;
using Vpl.Tests;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>What the application is given, what it prints, and what the person is shown before it starts.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class LaunchFuzzTests
{
    private const string Program = @"C:\Program Files\tested app\app.exe";

    /// <summary>Windows is the judge: the line is read back by the function programs split their own with.</summary>
    [Fact]
    public void TheApplicationReceivesExactlyTheArgumentsOfTheProfile() =>
        Gen.OneOf(Gen.OneOf('\\', '"', ' ', '\t', 'a').Array[0, 8].Select(characters => new string(characters)), Inputs.Text(12))
            .Where(argument => !argument.Contains('\0', StringComparison.Ordinal))
            .Array[0, 6]
            .Holds(
                5_000,
                arguments =>
                {
                    ProcessStartInfo request = LaunchRequest.For(new LaunchProfile { Executable = Program, Arguments = arguments });
                    Assert.Equal([Program, .. arguments], WindowsArguments.Of(WindowsCommandLine.For(request)));
                },
                arguments => string.Join(' ', arguments.Select(Inputs.Show)));

    /// <summary>The output arrives in pieces cut anywhere, a line ending in half included.</summary>
    [Fact]
    public void TheLinesOfTheOutputDoNotDependOnHowItWasCut() =>
        Gen.Select(Gen.OneOf(Gen.OneOf('\r', '\n', 'a').Array[0, 20].Select(characters => new string(characters)), Inputs.Text(30)), Gen.Int[1, 7])
            .Holds(
                5_000,
                drawn =>
                {
                    var delivered = new List<string>();
                    var lines = new OutputLines(delivered.Add);

                    foreach (char[] piece in drawn.Item1.Chunk(drawn.Item2))
                    {
                        lines.Add(piece);
                    }

                    lines.End();
                    Assert.Equal(LinesOf(drawn.Item1), delivered);
                },
                drawn => $"{Inputs.Show(drawn.Item1)} in pieces of {drawn.Item2}");

    /// <summary>
    /// Whatever draws nothing or moves what stands around it is replaced where a person reads it,
    /// and the value is said to carry it.
    /// </summary>
    [Fact]
    public void ACharacterThatHidesIsAlwaysShown() =>
        Gen.Select(Gen.OneOf(HidingCharacter, Inputs.Text(2)), Inputs.Text(4), Inputs.Text(4))
            .Select(drawn => drawn.Item2 + drawn.Item1 + drawn.Item3)
            .Holds(
                20_000,
                value =>
                {
                    VerbatimDisplay.ThreeForms shown = VerbatimDisplay.Of(value);

                    Assert.Equal(Hides(value), VerbatimDisplay.LooksHostile(value));
                    Assert.False(Hides(shown.Source), "the readable form still hides something");
                    Assert.False(Hides(shown.Revealed), "the spelled out form still hides something");
                },
                Inputs.Show);

    /// <summary>Every character that hides, found by asking all of them, so none depends on somebody's memory.</summary>
    private static readonly Gen<string> HidingCharacter = Gen.OneOf(
        [.. Enumerable.Range(0, 0x110000).Where(Rune.IsValid).Select(code => new Rune(code).ToString()).Where(Hides)]);

    /// <summary>Whether the text has a character that is drawn as nothing, moves what is around it, or is half a character.</summary>
    private static bool Hides(string text)
    {
        for (int at = 0; at < text.Length; at += char.IsSurrogatePair(text, at) ? 2 : 1)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(text, at)
                is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> LinesOf(string text)
    {
        var lines = new List<string>();
        using var reader = new StringReader(text);

        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }
}
