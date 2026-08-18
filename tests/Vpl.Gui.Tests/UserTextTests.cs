using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that text a person reads is never a literal in a view.
/// </summary>
/// <remarks>
/// The interface is translated, so a string written into a view cannot be. The command
/// line is a different case and deliberately so: it is English only by rule, which is
/// why its catalogue is the whole thing rather than one language among several.
///
/// The guard scans views. Text assigned in code behind is out of its reach and that is
/// written down rather than left to be discovered - see the list of what this does not
/// catch, below.
/// </remarks>
public sealed class UserTextTests
{
    /// <summary>Attributes that put words in front of a person.</summary>
    private static readonly string[] TextProperties = ["Text", "Content", "Title", "ToolTip", "Header"];

    private static readonly Regex NamedReference =
        new(@"^\{\s*(Static|Dynamic)Resource\s|^\{\s*TemplateBinding\s|^\{\s*Binding\s|^\{\s*x:Static\s",
            RegexOptions.Compiled);

    [Fact]
    public void NoViewSpellsOutTextAPersonReads()
    {
        var offences = new List<string>();

        foreach (string file in ViewScan.Files())
        {
            string[] lines = File.ReadAllLines(file);
            for (int number = 0; number < lines.Length; number++)
            {
                foreach (string property in TextProperties)
                {
                    foreach (Match match in Regex.Matches(lines[number], @"(?<![\w.])" + property + @"\s*=\s*""([^""]*)"""))
                    {
                        string value = match.Groups[1].Value.Trim();
                        if (value.Length == 0 || NamedReference.IsMatch(value))
                        {
                            continue;
                        }

                        offences.Add($"{Path.GetFileName(file)}:{number + 1} {property}=\"{value}\"");
                    }
                }
            }
        }

        Assert.Empty(offences);
    }

    [Fact]
    public void EveryLanguageCarriesExactlyTheSameKeys()
    {
        // A language missing a key shows the key itself on screen, which is visible but
        // ugly. A language carrying an EXTRA key is worse: it looks translated and is
        // dead weight nobody removes, because nothing points at it.
        string[] cultures = UiStrings.Languages.Keys.ToArray();
        Assert.True(cultures.Length >= 2, "The parity check needs at least two languages to mean anything.");

        IReadOnlyDictionary<string, string> first = UiStrings.Languages[cultures[0]];

        foreach (string culture in cultures.Skip(1))
        {
            IReadOnlyDictionary<string, string> other = UiStrings.Languages[culture];

            Assert.Empty(first.Keys.Except(other.Keys, StringComparer.Ordinal));
            Assert.Empty(other.Keys.Except(first.Keys, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void AMissingTranslationShowsItselfRatherThanComingBackBlank()
    {
        string rendered = UiStrings.Render("gui.key.thatDoesNotExist");

        // Blank text is a bug that hides. A key printed as itself is a bug that says so.
        Assert.Equal("[gui.key.thatDoesNotExist]", rendered);
    }
}
