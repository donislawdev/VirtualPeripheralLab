using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the half of "the focus indicator is VISIBLE" that can be settled without a desktop.
/// </summary>
/// <remarks>
/// Rule 13 section 9 asks for an indicator with ENOUGH CONTRAST TO BE SEEN, not merely one
/// present in the markup. That splits in two, and only one half belongs in a test.
///
/// The half that does: whether the colour could be seen at all, which is arithmetic over the
/// two colours and has a published threshold. WCAG 1.4.11 puts non-text contrast at 3:1.
///
/// The half that does NOT: whether the ring is actually drawn where a person is looking. That
/// needs an active window with focus on a control, which a test process does not have - measured
/// on 2026-08-20, an attempt to bring a window forward from a non-interactive process
/// photographed the desktop wallpaper instead. It is answered by a screenshot and a person,
/// which is what rule 13 section 8 exists for.
///
/// THE MEASURE HAS A KNEE AND THAT WAS CHECKED. Relative luminance is piecewise - linear below
/// a channel value of 0.03928 and a power curve above it - so it does not behave uniformly over
/// its whole domain, which is what rule 13 section 9 sends the reader to rule 04 about. Every
/// colour in this dictionary sits above that knee, the darkest being 0x14 at 0.078, so within
/// the range we actually use the measure is uniform. Outside it, it is not.
/// </remarks>
public sealed class FocusContrastTests
{
    /// <summary>WCAG 1.4.11. A user interface component has to reach this against its background.</summary>
    private const double NonTextThreshold = 3.0;

    /// <summary>The colour the focus ring is drawn in.</summary>
    private const string FocusStroke = "AccentBaseColor";

    /// <summary>
    /// Every surface the ring can be drawn over. A control sits on one of these three, so the
    /// worst of them is what decides whether the indicator is visible.
    /// </summary>
    private static readonly string[] Surfaces =
        ["SurfaceBaseColor", "SurfaceRaisedColor", "SurfaceSunkenColor"];

    [Fact]
    public void TheFocusRingIsVisibleAgainstEverySurfaceItCanLandOn()
    {
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Palette();
        (double R, double G, double B) ring = palette[FocusStroke];

        foreach (string surface in Surfaces)
        {
            double ratio = Contrast(ring, palette[surface]);

            Assert.True(
                ratio >= NonTextThreshold,
                $"The focus ring reaches only {ratio:0.00}:1 against {surface}, and a user "
                + $"interface component needs {NonTextThreshold:0.0}:1 to be seen. Either the "
                + "accent or that surface has to move.");
        }
    }

    [Fact]
    public void ThePaletteTheseAssertionsReadIsReallyThere()
    {
        // Without this the loop above runs over a palette that failed to parse, finds no colour
        // below the threshold because it found no colour at all, and passes. The same hole was
        // measured twice in this project's document guards on 2026-08-21.
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Palette();

        Assert.Contains(FocusStroke, palette.Keys);
        foreach (string surface in Surfaces)
        {
            Assert.Contains(surface, palette.Keys);
        }
    }

    [Fact]
    public void TheContrastSumIsRightOnColoursWhoseAnswerIsKnown()
    {
        // A wrong formula would still produce numbers, and numbers above three look like a pass.
        // Black against white is the largest ratio there is and its value is published, so it
        // pins the arithmetic to something outside this project.
        (double R, double G, double B) black = (0, 0, 0);
        (double R, double G, double B) white = (1, 1, 1);

        Assert.Equal(21.0, Contrast(black, white), 1);
        Assert.Equal(1.0, Contrast(white, white), 1);
    }

    private static double Contrast((double R, double G, double B) first, (double R, double G, double B) second)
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
        new(@"<Color\s+x:Key=""([A-Za-z0-9_]+)""\s*>\s*#([0-9A-Fa-f]{6})\s*</Color>", RegexOptions.Compiled);

    /// <summary>
    /// The named colours, read from the dictionary file rather than from a loaded resource, so
    /// this needs no desktop and no single threaded apartment.
    /// </summary>
    private static IReadOnlyDictionary<string, (double R, double G, double B)> Palette()
    {
        string path = Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml");

        var palette = new Dictionary<string, (double R, double G, double B)>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return palette;
        }

        foreach (Match match in ColourEntry.Matches(File.ReadAllText(path)))
        {
            string hex = match.Groups[2].Value;
            palette[match.Groups[1].Value] = (
                Byte(hex, 0),
                Byte(hex, 2),
                Byte(hex, 4));
        }

        return palette;
    }

    private static double Byte(string hex, int at) =>
        int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
}
