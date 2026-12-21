using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using Vpl.Tests;

namespace Vpl.Gui.Tests;

/// <summary>
/// The contrast arithmetic both appearance guards read, and the palette they read it over.
/// </summary>
/// <remarks>
/// Shared for the same reason <see cref="ViewScan"/> is shared: two guards computing the
/// same ratio from two copies of the formula can disagree without either turning red, and
/// the one that drifts is the one nobody is looking at. There is one formula here and one
/// test pinning it to a published value.
///
/// THE MEASURE HAS A KNEE AND THAT WAS CHECKED. Relative luminance is piecewise - linear
/// below a channel value of 0.03928 and a power curve above it - so it does not behave
/// uniformly over its whole domain, which is what rule 13 section 9 sends the reader to
/// rule 04 about. Every colour in this dictionary sits above that knee, the darkest being
/// 0x14 at 0.078, so within the range we actually use the measure is uniform. Outside it,
/// it is not.
/// </remarks>
internal static class Wcag
{
    /// <summary>WCAG 1.4.3. Ordinary text has to reach this against what it is drawn on.</summary>
    public const double TextThreshold = 4.5;

    /// <summary>WCAG 1.4.11. A user interface component has to reach this against its background.</summary>
    public const double NonTextThreshold = 3.0;

    /// <summary>
    /// The fills of the filled buttons - the primary's accent and Stop's danger red, each at
    /// rest and under the pointer. Both carry TextOnAccent captions and the focus ring drawn in
    /// it, so both guards that check those read this one list.
    /// </summary>
    public static readonly string[] FilledButtonFills =
        ["AccentBaseColor", "AccentHoverColor", "DangerBaseColor", "DangerHoverColor"];

    public static double Contrast(
        (double R, double G, double B) first,
        (double R, double G, double B) second)
    {
        double a = Luminance(first);
        double b = Luminance(second);
        (double high, double low) = a > b ? (a, b) : (b, a);

        return (high + 0.05) / (low + 0.05);
    }

    private static double Luminance((double R, double G, double B) colour) =>
        (0.2126 * Channel(colour.R)) + (0.7152 * Channel(colour.G)) + (0.0722 * Channel(colour.B));

    private static double Channel(double value) =>
        value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    private static readonly Regex ColourEntry =
        new(@"<Color\s+x:Key=""([A-Za-z0-9_]+)""\s*>\s*#([0-9A-Fa-f]{6})\s*</Color>", RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// The named colours, read from the dictionary file rather than from a loaded resource, so
    /// this needs no desktop and no single threaded apartment.
    /// </summary>
    public static IReadOnlyDictionary<string, (double R, double G, double B)> Palette()
    {
        var palette = new Dictionary<string, (double R, double G, double B)>(StringComparer.Ordinal);
        if (!File.Exists(DictionaryPath))
        {
            return palette;
        }

        foreach (Match match in ColourEntry.Matches(File.ReadAllText(DictionaryPath)))
        {
            string hex = match.Groups[2].Value;
            palette[match.Groups[1].Value] = (
                Byte(hex, 0),
                Byte(hex, 2),
                Byte(hex, 4));
        }

        return palette;
    }

    private static readonly Regex BrushEntry =
        new(@"<SolidColorBrush\s+x:Key=""([A-Za-z0-9_]+)""\s+Color=""\{StaticResource\s+([A-Za-z0-9_]+)\s*\}""",
            RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// Which named colour each named brush is painted from, read from the dictionary rather
    /// than assumed from the naming convention. A brush whose colour is named by something
    /// other than "its own name plus Color" would otherwise silently fall out of every check
    /// that starts from a brush.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BrushColours()
    {
        var brushes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(DictionaryPath))
        {
            return brushes;
        }

        foreach (Match match in BrushEntry.Matches(File.ReadAllText(DictionaryPath)))
        {
            brushes[match.Groups[1].Value] = match.Groups[2].Value;
        }

        return brushes;
    }

    /// <summary>The appearance dictionary, which is the one file design values live in.</summary>
    public static string DictionaryPath =>
        Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml");

    private static double Byte(string hex, int at) =>
        int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
}
