using System.Globalization;
using System.Text;
using CsCheck;

namespace Vpl.Fuzz.Tests;

/// <summary>Random inputs shared by the properties, and how a failure prints them.</summary>
/// <remarks>
/// TEXT FROM NOTHING STOPS AT THE FIRST CHARACTER and shows only that the first character is checked.
/// What reaches the rest of a reader is a real file with something wrong in it, so the scenarios
/// that ship are damaged here, by whole lines and by values as well as by characters.
/// </remarks>
internal static class Inputs
{
    /// <summary>Characters that mean something in a scenario file.</summary>
    private const string Structure = ":-[]{}#&*!|>'\"%@`,? \n\r\t";

    /// <summary>Values somebody could write where a scenario expects something else.</summary>
    private static readonly string[] Values =
    [
        "", "~", "null", "true", "auto", "none", "Z", "RAW", "exFAT", "0", "-0", "-1", "1", "+5", "007", "5.0", "1e400", ".nan", ".inf",
        "0x10", "0o17", "1_000", "2147483648", "9223372036854775807", "9223372036854775808", "-9223372036854775808",
        "99999999999999999999999999999999", "[]", "{}", "[1, 2]", "{ a: b }", "[[[[[[]]]]]]", "{ start: true }", "{ bytesWritten: 0 }",
        "{ bytesWritten: 9223372036854775807 }", "{ oneIn: 0 }", "{ oneIn: 1 }", "{ frequency: { oneIn: 2147483647 } }",
        "\"\\0\"", "\"\\u202E\"", "'", "\"", "|", ">", "&a 1", "*a", "!!int 5", "? x", "2026-12-22", "\uFF11", "\uD800",
        "write-error", "write-protect", "silent-corruption", "latency", "no-space", "unflushed-write-cache",
        "abrupt-disconnect", "fake-capacity",
    ];

    /// <summary>One character: usually one that matters, sometimes any at all, halves of a pair included.</summary>
    private static readonly Gen<char> Character = Gen.Frequency(
        (6, Gen.Char[' ', '~']),
        (3, Gen.OneOf(Structure.ToCharArray())),
        (1, Gen.Char['\0', '\u001F']),
        (2, Gen.Char));

    /// <summary>Any text, up to a length.</summary>
    public static Gen<string> Text(int longest) => Character.Array[0, longest].Select(characters => new string(characters));

    /// <summary>Any text a file or a report can carry whole: no half of a surrogate pair.</summary>
    public static Gen<string> WholeText(int longest) => Text(longest).Select(Whole);

    /// <summary>A scenario with one to four things wrong in it, starting from one that is right.</summary>
    public static Gen<string> DamagedScenario() => Damaged(Scenarios.Value);

    /// <summary>One of the texts, damaged one to four times.</summary>
    public static Gen<string> Damaged(IReadOnlyList<string> originals) =>
        Gen.Select(Gen.Int[0, originals.Count - 1], Damage.Array[1, 4], (which, damages) =>
            damages.Aggregate(originals[which], (text, damage) => damage.To(text)));

    /// <summary>The input as a failure prints it: every character outside plain ASCII written as its code.</summary>
    public static string Show(string text)
    {
        var shown = new StringBuilder("\"");

        foreach (char character in text)
        {
            shown.Append(character switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                < ' ' or > '~' => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}"),
                _ => character.ToString(),
            });
        }

        return shown.Append('"').ToString();
    }

    /// <summary>Bytes as a failure prints them.</summary>
    public static string Show(byte[] bytes) => Convert.ToHexString(bytes);

    private static readonly Gen<LineDamage> Damage = Gen.Select(
        Gen.Int[0, 7], Gen.Int[0, 10_000], Gen.Int[0, 10_000], Gen.OneOf(Gen.OneOf(Values), Text(12)),
        (kind, at, reach, inserted) => new LineDamage(kind, at, reach, inserted));

    /// <summary>The scenarios beside this program, read once.</summary>
    private static readonly Lazy<string[]> Scenarios = new(() =>
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "scenarios");
        string[] texts = [.. Directory.EnumerateFiles(folder, "*.yaml").Order(StringComparer.Ordinal).Select(File.ReadAllText)];
        return texts.Length >= 10 ? texts : throw new InvalidOperationException($"Only {texts.Length} scenarios to damage were found in {folder}.");
    });

    private static string Whole(string text)
    {
        var whole = new StringBuilder(text.Length);

        foreach (Rune rune in text.EnumerateRunes())
        {
            whole.Append(rune);
        }

        return whole.ToString();
    }

    /// <summary>One thing done to a file: to a line, to the value on it, or to a run of characters.</summary>
    private readonly record struct LineDamage(int Kind, int At, int Reach, string Inserted)
    {
        public string To(string text)
        {
            if (this.Kind >= 6)
            {
                int start = this.At % (text.Length + 1);
                int end = Math.Min(text.Length, start + (this.Reach % 40));
                return this.Kind == 6 ? text[..start] + this.Inserted + text[end..] : text[..start];
            }

            List<string> lines = [.. text.Split('\n')];
            int line = this.At % lines.Count;
            int other = this.Reach % lines.Count;

            switch (this.Kind)
            {
                case 0 or 1:
                    int colon = lines[line].IndexOf(':', StringComparison.Ordinal);
                    lines[line] = colon < 0 ? lines[line] + this.Inserted : $"{lines[line][..(colon + 1)]} {this.Inserted}";
                    break;
                case 2:
                    lines.RemoveAt(line);
                    break;
                case 3:
                    lines.Insert(other, lines[line]);
                    break;
                case 4:
                    (lines[line], lines[other]) = (lines[other], lines[line]);
                    break;
                default:
                    lines[line] = this.Reach % 2 == 0 ? "  " + lines[line] : lines[line].TrimStart();
                    break;
            }

            return string.Join('\n', lines);
        }
    }
}
