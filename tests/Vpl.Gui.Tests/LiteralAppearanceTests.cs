using System.IO;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that appearance is data: a view refers to a named value and never
/// writes a number.
/// </summary>
/// <remarks>
/// Written BEFORE the first screen, and that order is the whole point. A guard added
/// after the views exist finds rules already broken, and then it is something to
/// repair rather than something that protects - so the first screen would decide what
/// the guard has to tolerate instead of the other way round.
///
/// The view layer is prose. A margin of 7 where every sibling uses 8 breaks no build,
/// reddens no test and passes review - and becomes visible only after five screens,
/// by which point every one of them has to be touched to fix it.
///
/// Cut deliberately NARROW. It looks at properties known to carry design values and
/// not at every number in a file. The wide version, hunting for suspicious numbers,
/// is the guard that gets switched off within a week.
/// </remarks>
public sealed class LiteralAppearanceTests
{
    /// <summary>
    /// Properties that carry a design value. A number here belongs in the dictionary,
    /// never in a view.
    /// </summary>
    private static readonly string[] DesignProperties =
    [
        "Margin", "Padding",
        "FontSize", "FontWeight",
        "CornerRadius", "StrokeThickness", "BorderThickness",
        "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight",
        "Opacity", "Duration",
        "Background", "Foreground", "BorderBrush", "Fill", "Stroke",
    ];

    /// <summary>
    /// A value is fine when it points at a named value rather than spelling one out.
    /// </summary>
    /// <remarks>
    /// THE CLOSING BRACE MATTERS AS MUCH AS THE SPACE, AND ITS ABSENCE COST A WORKAROUND
    /// TWICE. Requiring whitespace after the keyword meant a binding written without a
    /// path - the form that binds to the item itself - read as hard coded text. OBS-29
    /// recorded the real cost: the workaround looks like ordinary markup, so the next
    /// person copies it without knowing they are stepping around a guard. That is exactly
    /// what happened on 2026-09-05, in a template copied from the one that carried it.
    /// </remarks>
    private static readonly Regex NamedReference =
        new(@"^\{\s*(Static|Dynamic)Resource[\s}]|^\{\s*TemplateBinding[\s}]|^\{\s*Binding[\s}]|^\{\s*ThemeResource[\s}]",
            RegexOptions.Compiled, RegexLimit.Time);

    [Fact]
    public void NoViewSpellsOutADesignValue()
    {
        var offences = new List<string>();

        foreach (string file in FilesThatOnlyNameValues())
        {
            string[] lines = File.ReadAllLines(file);
            for (int number = 0; number < lines.Length; number++)
            {
                foreach (string property in DesignProperties)
                {
                    foreach (Match match in Regex.Matches(lines[number], SpellingOf(property), RegexOptions.None, RegexLimit.Time))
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

        // NOT Assert.Empty. It prints the collection elided, so somebody hunting a
        // value they never wrote gets neither the file nor the line - OBS-29.
        Assert.True(
            offences.Count == 0,
            "A view carries something it should not: " + string.Join("; ", offences));
    }

    /// <summary>
    /// Every resource a view names has to be one of OURS.
    /// </summary>
    /// <remarks>
    /// Without this, the closed scale is not held by a guard at all - it is held by
    /// the runtime failing on a name it cannot resolve. That was enough while our
    /// dictionary was the only one merged. Measured on 2026-08-20, the library's two
    /// dictionaries bring 999 further named values, and every one of them would
    /// resolve silently. A scale of forty nine names quietly becomes a scale of a
    /// thousand, and the literal guard stays green throughout.
    ///
    /// There is deliberately NO list of permitted library names. Every name a view
    /// uses today is ours, so such a list would have no entries, and a mechanism with
    /// nothing in it is guarded by nothing. When a library name is genuinely needed
    /// this reddens, and that is the moment to decide - not now, in advance, on a
    /// case nobody has met.
    /// </remarks>
    [Fact]
    public void NoViewNamesAResourceThatIsNotOurs()
    {
        HashSet<string> ours = OurDictionaryKeys();
        var offences = new List<string>();

        foreach (string file in FilesThatOnlyNameValues())
        {
            string[] lines = File.ReadAllLines(file);
            for (int number = 0; number < lines.Length; number++)
            {
                foreach (Match match in ResourceReference.Matches(lines[number]))
                {
                    string named = match.Groups[1].Value.Trim();

                    // A reference keyed by TYPE rather than by name, which is how a
                    // style reaches for a library style to build on. Views do not
                    // carry those, and one appearing here means a decision was made
                    // somewhere it cannot be seen. In a dictionary of the theme it is a style
                    // chaining onto our own default, and the guard below reads those.
                    if (named.StartsWith('{'))
                    {
                        if (ViewScan.Dictionaries().Contains(file, StringComparer.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        offences.Add($"{Path.GetFileName(file)}:{number + 1} type keyed reference {named}");
                        continue;
                    }

                    if (!ours.Contains(named))
                    {
                        offences.Add($"{Path.GetFileName(file)}:{number + 1} {named} is not in our dictionaries");
                    }
                }
            }
        }

        // NOT Assert.Empty. It prints the collection elided, so somebody hunting a
        // value they never wrote gets neither the file nor the line - OBS-29.
        Assert.True(
            offences.Count == 0,
            "A view carries something it should not: " + string.Join("; ", offences));
    }

    [Fact]
    public void TheDictionaryTheGuardComparesAgainstIsReallyThere()
    {
        // The check above passes trivially if the dictionary reads as empty, and an
        // empty set looks exactly like a set nothing violates. This project has
        // measured that failure once already, in a canary that read the real
        // repository instead of the copy it was handed.
        Assert.NotEmpty(OurDictionaryKeys());
    }

    private static readonly Regex ResourceReference =
        new(@"\{\s*(?:Static|Dynamic)Resource\s+(\{[^}]*\}|[A-Za-z0-9_.]+)", RegexOptions.Compiled, RegexLimit.Time);

    private static readonly Regex DictionaryKey =
        new(@"x:Key\s*=\s*""([^""]+)""", RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// The names our own dictionary defines. Read from the file rather than from a
    /// loaded dictionary, so the guard needs no desktop and no single threaded
    /// apartment to run.
    /// </summary>
    private static HashSet<string> OurDictionaryKeys() =>
        [.. ViewScan.Dictionaries().SelectMany(path => DictionaryKey.Matches(File.ReadAllText(path))).Select(match => match.Groups[1].Value)];

    /// <summary>
    /// Every style this dictionary chains onto has to be one of ours.
    /// </summary>
    /// <remarks>
    /// 🔴 THE HOLE THIS CLOSES WAS KNOWN AND DEFERRED FOR A GOOD REASON THAT STOPPED
    /// BEING TRUE. The guard above scans VIEWS, and the dictionary is deliberately out
    /// of its reach - it is the one place a design value may be a number. BasedOn lives
    /// exactly there, so a style chaining onto a library style was invisible to
    /// everything. OBS-18 recorded it and deferred it because the dictionary carried no
    /// BasedOn at all, and a guard watching zero cases is a guard that proves nothing.
    ///
    /// ⚠️ THE TRIGGER FIRED SIDEWAYS. The entry named it "the first library control used
    /// in the interface", and no library control has been used. What actually happened
    /// on 2026-09-05 is that W6 added two BasedOn references for a reason of its own -
    /// naming a style turns OFF the type keyed default, so the text roles would silently
    /// have lost their colour, size and wrapping. A change made for one thing invalidated
    /// the recorded reason for deferring another, quietly, and the entry would have gone
    /// on looking sensible while no longer being true.
    ///
    /// WHY THE MEASUREMENT MATTERS HERE: counted on a neighbouring project's views, 45
    /// of 125 resource names came from outside their own dictionaries, and ten of those
    /// were library names of the Default*Style shape - which is the BasedOn case exactly.
    /// That is second tier evidence under rule 16, measured by us on somebody else's
    /// code, and it is why this is worth a guard rather than a comment.
    /// </remarks>
    [Fact]
    public void EveryStyleTheDictionaryChainsOntoIsOurs()
    {
        HashSet<string> ours = OurDictionaryKeys();
        var offences = new List<string>();
        int found = 0;

        foreach (string file in ViewScan.Dictionaries())
        {
            string[] lines = File.ReadAllLines(file);

            for (int number = 0; number < lines.Length; number++)
            {
                foreach (Match match in ChainedStyle.Matches(lines[number]))
                {
                    found++;

                    if (NotOurs(match.Groups[1].Value.Trim(), ours) is { } offence)
                    {
                        offences.Add($"{Path.GetFileName(file)}:{number + 1} chains onto {offence}");
                    }
                }
            }
        }

        Assert.True(
            offences.Count == 0,
            "A style chains onto something outside our own scale: " + string.Join("; ", offences));

        // 🔴 THE FLOOR THAT COULD NOT BE WRITTEN UNTIL NOW, and the reason OBS-18 was
        // deferred rather than half done. A scan finding no BasedOn at all passes for the
        // wrong reason and looks exactly like a scan that works. This assertion is what
        // makes the guard say whether it looked at anything.
        Assert.True(found > 0, "The dictionary carries no BasedOn at all, so this guard checked nothing.");
    }

    /// <summary>What a style chains onto, when it is not ours, or null.</summary>
    private static string? NotOurs(string named, HashSet<string> ours)
    {
        // A type keyed reference is how a style chains onto the default for a type. Ours are
        // unprefixed, because our own defaults are keyed by the plain framework type. A PREFIXED
        // one - ui:Button and its like - reaches into a library, which is the case this guard
        // exists for.
        if (TypeKeyed.Match(named) is { Success: true } typed)
        {
            string typeName = typed.Groups[1].Value;
            return typeName.Contains(':', StringComparison.Ordinal) ? $"the library type {typeName}" : null;
        }

        return ours.Contains(named) ? null : $"{named}, which is not ours";
    }

    private static readonly Regex ChainedStyle =
        new(@"BasedOn\s*=\s*""\{\s*(?:Static|Dynamic)Resource\s+(\{[^}]*\}|[A-Za-z0-9_.]+)",
            RegexOptions.Compiled, RegexLimit.Time);

    private static readonly Regex TypeKeyed =
        new(@"^\{\s*x:Type\s+([^}\s]+)\s*\}$", RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// The views, and every dictionary of the theme but the one that holds the values.
    /// </summary>
    private static string[] FilesThatOnlyNameValues() => [.. ViewScan.Files(), .. ViewScan.Dictionaries()[1..]];

    /// <summary>
    /// A design property given a value, on an element or in a setter of a style.
    /// </summary>
    private static string SpellingOf(string property) =>
        @"(?:\b" + property + @"\s*=|\bProperty\s*=\s*""" + property + @"""\s+Value\s*=)\s*""([^""]*)""";

    /// <summary>
    /// A style writes its value in a setter, a view on the element. Both spellings are put before the
    /// pattern, because one it does not know would pass as a file without offences.
    /// </summary>
    [Theory]
    [InlineData("<Border Padding=\"12\" />", "12")]
    [InlineData("<Setter Property=\"Padding\" Value=\"12\" />", "12")]
    [InlineData("<Setter TargetName=\"Shell\" Property=\"Padding\" Value=\"{StaticResource SpacingBase}\" />", "{StaticResource SpacingBase}")]
    [InlineData("<Setter Property=\"HorizontalAlignment\" Value=\"Left\" />", null)]
    public void AValueIsFoundOnAnElementAndInASetter(string line, string? expected)
    {
        Match found = Regex.Match(line, SpellingOf("Padding"), RegexOptions.None, RegexLimit.Time);

        Assert.Equal(expected, found.Success ? found.Groups[1].Value : null);
    }

    [Fact]
    public void TheGuardActuallyReadsSomething()
    {
        // A guard scanning an empty set passes for the wrong reason and looks identical
        // to one that works. This project has already measured that failure once, in a
        // canary that read the real repository instead of the copy it was given.
        Assert.NotEmpty(ViewScan.Files());
    }

}
