using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
    private static readonly Regex NamedReference =
        new(@"^\{\s*(Static|Dynamic)Resource\s|^\{\s*TemplateBinding\s|^\{\s*Binding\s|^\{\s*ThemeResource\s",
            RegexOptions.Compiled);

    [Fact]
    public void NoViewSpellsOutADesignValue()
    {
        var offences = new List<string>();

        foreach (string file in ViewScan.Files())
        {
            string[] lines = File.ReadAllLines(file);
            for (int number = 0; number < lines.Length; number++)
            {
                foreach (string property in DesignProperties)
                {
                    foreach (Match match in Regex.Matches(lines[number], property + @"\s*=\s*""([^""]*)"""))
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

        foreach (string file in ViewScan.Files())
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
                    // somewhere it cannot be seen.
                    if (named.StartsWith('{'))
                    {
                        offences.Add($"{Path.GetFileName(file)}:{number + 1} type keyed reference {named}");
                        continue;
                    }

                    if (!ours.Contains(named))
                    {
                        offences.Add($"{Path.GetFileName(file)}:{number + 1} {named} is not in Appearance.xaml");
                    }
                }
            }
        }

        Assert.Empty(offences);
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
        new(@"\{\s*(?:Static|Dynamic)Resource\s+(\{[^}]*\}|[A-Za-z0-9_.]+)", RegexOptions.Compiled);

    private static readonly Regex DictionaryKey =
        new(@"x:Key\s*=\s*""([^""]+)""", RegexOptions.Compiled);

    /// <summary>
    /// The names our own dictionary defines. Read from the file rather than from a
    /// loaded dictionary, so the guard needs no desktop and no single threaded
    /// apartment to run.
    /// </summary>
    private static HashSet<string> OurDictionaryKeys()
    {
        string path = Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return keys;
        }

        foreach (Match match in DictionaryKey.Matches(File.ReadAllText(path)))
        {
            keys.Add(match.Groups[1].Value);
        }

        return keys;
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
