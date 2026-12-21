using System.IO;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that a named value is of the type the property naming it needs.
/// </summary>
/// <remarks>
/// 🔴 THE FAULT THIS CATCHES BUILDS CLEANLY, PASSES BOTH APPEARANCE GUARDS AND KILLS THE
/// WINDOW. Measured 2026-08-23: BorderThickness pointing at StrokeFocus produced exit
/// code 0xE0434352 at startup. StrokeFocus is a sys:Double, because it is a shape's
/// stroke thickness; BorderThickness needs a Thickness. A resource reference hands the
/// value over WITHOUT a type converter, so nothing between the two notices.
///
/// ⚠️ BOTH EXISTING GUARDS ANSWER "CLEAN" TO A VIEW THAT CANNOT BE SHOWN. The name IS
/// ours, so the name guard is satisfied. The value is NOT a literal, so the literal
/// guard is satisfied. That is overstatement of the worst kind: a reader has every right
/// to believe a view passing both can be displayed, and it cannot.
///
/// 🔴 IT HAPPENED TWICE IN ONE SLICE - once on a grid column width, once on a border
/// thickness - which is what makes it worth a table rather than a comment. The scale
/// carries two families of type for ideas that sound identical in prose: "thickness" and
/// "width" each exist as a number and as a shape, and nothing separated them but the
/// author's memory.
///
/// BESIDE LiteralAppearanceTests RATHER THAN INSIDE IT, and OBS-27 named that file. The
/// question here is a different one - not "is this value written out" nor "is this name
/// ours" but "do these two types meet" - and it needs a table of its own that the other
/// class would carry without ever using.
/// </remarks>
public sealed class AppearanceTypeTests
{
    /// <summary>
    /// Which resource type each property can accept.
    /// </summary>
    /// <remarks>
    /// A table rather than a rule, because there is no rule - it is what the framework
    /// happens to require, property by property. OBS-27 called writing it a decision
    /// rather than a line, and it is: every entry here is a claim about what will build
    /// AND display, and the ones nobody has met yet are deliberately absent.
    ///
    /// A property missing from this table is NOT an offence. The guard judges what it
    /// knows about and stays quiet about the rest, because a table pretending to be
    /// complete would redden on the first property somebody adds and get switched off.
    /// </remarks>
    private static readonly Dictionary<string, string[]> AcceptableTypes = new(StringComparer.Ordinal)
    {
        // Four sided measurements. The measured failure lived exactly here.
        ["Margin"] = ["Thickness"],
        ["Padding"] = ["Thickness"],
        ["BorderThickness"] = ["Thickness"],

        // Plain numbers. StrokeThickness belongs here and BorderThickness does not,
        // which is the whole distinction the scale lost in prose.
        ["Width"] = ["sys:Double"],
        ["Height"] = ["sys:Double"],
        ["MinWidth"] = ["sys:Double"],
        ["MinHeight"] = ["sys:Double"],
        ["MaxWidth"] = ["sys:Double"],
        ["MaxHeight"] = ["sys:Double"],
        ["FontSize"] = ["sys:Double"],
        ["Opacity"] = ["sys:Double"],
        ["StrokeThickness"] = ["sys:Double"],

        // Anything that paints.
        ["Background"] = ["SolidColorBrush"],
        ["Foreground"] = ["SolidColorBrush"],
        ["BorderBrush"] = ["SolidColorBrush"],
        ["CaretBrush"] = ["SolidColorBrush"],
        ["SelectionBrush"] = ["SolidColorBrush"],
        ["Fill"] = ["SolidColorBrush"],
        ["Stroke"] = ["SolidColorBrush"],

        // A brush is built from a Colour, and the two are not interchangeable either.
        ["Color"] = ["Color"],

        ["CornerRadius"] = ["CornerRadius"],
        ["FontWeight"] = ["FontWeight"],
        ["Duration"] = ["Duration"],

        ["Style"] = ["Style"],
        ["FocusVisualStyle"] = ["Style"],
        ["BasedOn"] = ["Style"],

        // 🔴 QUALIFIED BY ELEMENT, AND THE ONLY ENTRY THAT HAS TO BE. Width is a Double
        // on every control and a GridLength on a grid column, so the property name alone
        // answers wrongly for exactly the case this guard was written after. A qualified
        // entry is looked up before the plain one. Added 2026-10-15 with the first grid
        // column a view names a resource for.
        ["ColumnDefinition.Width"] = ["GridLength"],
    };

    [Fact]
    public void NoPropertyNamesAValueOfATypeItCannotTake()
    {
        IReadOnlyDictionary<string, string> types = ResourceTypes();
        var offences = new List<string>();
        int checkedPairs = 0;

        foreach (string file in FilesToScan())
        {
            string[] lines = File.ReadAllLines(file);

            // The element whose tag was opened last, carried across lines because an
            // attribute often stands on a line of its own below the tag it belongs to.
            string? element = null;

            for (int number = 0; number < lines.Length; number++)
            {
                string line = lines[number];

                foreach (Match match in PropertyNamingAResource.Matches(line))
                {
                    string property = match.Groups[1].Value;
                    string named = match.Groups[2].Value;
                    string? owner = LastOpenedElement(line[..match.Index]) ?? element;

                    if (!TryAcceptableTypes(owner, property, out string[]? acceptable))
                    {
                        continue;
                    }

                    // A name the dictionary does not define is somebody else's problem -
                    // the name guard already refuses it, and complaining here as well
                    // would give one mistake two voices.
                    if (!types.TryGetValue(named, out string? actual))
                    {
                        continue;
                    }

                    checkedPairs++;

                    if (!acceptable.Contains(actual, StringComparer.Ordinal))
                    {
                        offences.Add(
                            $"{Path.GetFileName(file)}:{number + 1} {property} on {owner ?? "an unknown element"} "
                            + $"names {named}, which is a {actual} where a {string.Join(" or ", acceptable)} is needed");
                    }
                }

                element = LastOpenedElement(line) ?? element;
            }
        }

        Assert.True(
            offences.Count == 0,
            "A property names a value of a type it cannot take, which builds and then kills the "
            + "window at startup: " + string.Join("; ", offences));

        // 🔴 THE FLOOR, AND THIS GUARD NEEDS IT MORE THAN MOST. Every branch above is a
        // "continue", so a scan that matched nothing, or a dictionary that parsed as
        // empty, finds no offence and looks exactly like a scan that works.
        Assert.True(checkedPairs > 20, $"Only {checkedPairs} property and value pairs were compared.");
    }

    [Fact]
    public void TheTableAndTheDictionaryAreBothReallyThere()
    {
        IReadOnlyDictionary<string, string> types = ResourceTypes();

        Assert.True(types.Count > 20, $"The dictionary parsed as {types.Count} named values.");
        Assert.True(AcceptableTypes.Count > 10, "The table of acceptable types is too small to mean anything.");

        // The two families this guard exists to keep apart really are both present. If
        // the scale ever held only one of them, the whole comparison would be moot and
        // the guard would pass by having nothing to confuse.
        Assert.Contains("Thickness", types.Values);
        Assert.Contains("sys:Double", types.Values);
    }

    /// <summary>Views and the dictionary. The measured failure was in a view.</summary>
    /// <remarks>
    /// The dictionary is included even though the literal guard excludes it, because a
    /// setter inside a style names resources exactly as a view does and can get the type
    /// wrong exactly as a view can.
    /// </remarks>
    private static IEnumerable<string> FilesToScan() =>
        ViewScan.Files().Append(
            Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml"));

    /// <summary>The declared type of every named value in the dictionary.</summary>
    /// <remarks>
    /// Read as text, so the guard needs no desktop and no single threaded apartment - the
    /// same reason its neighbours read the file rather than a loaded dictionary.
    /// </remarks>
    private static IReadOnlyDictionary<string, string> ResourceTypes()
    {
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        string path = Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml");

        if (!File.Exists(path))
        {
            return types;
        }

        foreach (Match match in DeclaredResource.Matches(File.ReadAllText(path)))
        {
            types[match.Groups[2].Value] = match.Groups[1].Value;
        }

        return types;
    }

    /// <summary>The table entry for a property, asked for on its element first.</summary>
    /// <remarks>
    /// The qualified name wins so that a grid column is judged as a column. With no element
    /// known - an attribute the scan could not place - the plain entry answers, which for a
    /// column means a GridLength gets refused as a Double. That is the loud direction: a
    /// placing fault shows up as a red test on a correct view, never as a wrong view passing.
    /// </remarks>
    private static bool TryAcceptableTypes(
        string? element, string property, [NotNullWhen(true)] out string[]? acceptable) =>
        (element is not null && AcceptableTypes.TryGetValue(element + "." + property, out acceptable))
        || AcceptableTypes.TryGetValue(property, out acceptable);

    /// <summary>The name of the last tag opened in a piece of markup, or null.</summary>
    /// <remarks>
    /// An opening tag only. A closing tag and a comment both start with a character the
    /// pattern refuses, so neither is mistaken for the element attributes belong to.
    /// </remarks>
    private static string? LastOpenedElement(string markup)
    {
        MatchCollection tags = OpeningTag.Matches(markup);
        return tags.Count == 0 ? null : tags[^1].Groups[1].Value;
    }

    private static readonly Regex OpeningTag =
        new(@"<([A-Za-z][A-Za-z0-9_.:]*)", RegexOptions.Compiled, RegexLimit.Time);

    private static readonly Regex DeclaredResource =
        new(@"<([A-Za-z][A-Za-z0-9_:]*)\s+x:Key\s*=\s*""([^""]+)""", RegexOptions.Compiled, RegexLimit.Time);

    private static readonly Regex PropertyNamingAResource =
        new(@"([A-Za-z][A-Za-z0-9_.]*)\s*=\s*""\{\s*StaticResource\s+([A-Za-z0-9_.]+)\s*\}""",
            RegexOptions.Compiled, RegexLimit.Time);
}
