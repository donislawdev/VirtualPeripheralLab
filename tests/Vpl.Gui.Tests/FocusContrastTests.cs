using System.Collections.Generic;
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
/// THIS FILE COVERS THE RING AND NOTHING ELSE, which is a narrower promise than it read as
/// until 2026-09-05. A reader who saw a measured contrast guard here had grounds to think the
/// palette had been checked - and one colour had. Text contrast is a different threshold over
/// a different set and lives in <see cref="TextContrastTests"/>. The arithmetic both use is
/// in <see cref="Wcag"/>, so the two cannot drift apart about what a ratio is.
/// </remarks>
public sealed class FocusContrastTests
{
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
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        (double R, double G, double B) ring = palette[FocusStroke];

        foreach (string surface in Surfaces)
        {
            double ratio = Wcag.Contrast(ring, palette[surface]);

            Assert.True(
                ratio >= Wcag.NonTextThreshold,
                $"The focus ring reaches only {ratio:0.00}:1 against {surface}, and a user "
                + $"interface component needs {Wcag.NonTextThreshold:0.0}:1 to be seen. Either the "
                + "accent or that surface has to move.");
        }
    }

    /// <summary>
    /// The ring a control filled with the accent wears - the primary button's. Drawn in the
    /// accent like the ordinary ring it would be the accent on the accent, there and unseen,
    /// so it is drawn in the dark caption colour, and it has to stand out from both fills the
    /// button can show while it has focus.
    /// </summary>
    [Fact]
    public void TheRingOnAnAccentFillIsVisibleAgainstBothFills()
    {
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        Assert.Contains("TextOnAccentColor", palette.Keys);

        foreach (string fill in new[] { "AccentBaseColor", "AccentHoverColor" })
        {
            Assert.Contains(fill, palette.Keys);
            double ratio = Wcag.Contrast(palette["TextOnAccentColor"], palette[fill]);
            Assert.True(
                ratio >= Wcag.NonTextThreshold,
                $"The ring on an accent fill reaches only {ratio:0.00}:1 against {fill}, under "
                + $"the {Wcag.NonTextThreshold:0.0}:1 a component needs to be seen.");
        }
    }

    [Fact]
    public void ThePaletteTheseAssertionsReadIsReallyThere()
    {
        // Without this the loop above runs over a palette that failed to parse, finds no colour
        // below the threshold because it found no colour at all, and passes. The same hole was
        // measured twice in this project's document guards on 2026-08-21.
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();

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
        // pins the arithmetic to something outside this project. Both appearance guards read
        // this one formula, so this pins theirs as well.
        (double R, double G, double B) black = (0, 0, 0);
        (double R, double G, double B) white = (1, 1, 1);

        Assert.Equal(21.0, Wcag.Contrast(black, white), 1);
        Assert.Equal(1.0, Wcag.Contrast(white, white), 1);
    }
}
