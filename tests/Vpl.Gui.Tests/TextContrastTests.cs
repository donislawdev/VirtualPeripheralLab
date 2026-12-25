using System.IO;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Every colour a person reads words in reaches the contrast ordinary text needs.
/// </summary>
/// <remarks>
/// WHY THIS EXISTS SEPARATELY FROM THE FOCUS RING. Until 2026-09-05 the only measured
/// contrast in this project was the focus indicator, at 4.79:1 against a 3:1 threshold, and
/// both the observation register and the stage plan quoted that figure. A reader had every
/// reason to think the palette had been checked. One colour had been. The verdict colour for
/// notApplicable sat at 4.24:1 against the base surface, below the 4.5:1 of WCAG 1.4.3, and
/// nothing was watching - which is rule 16 in its mild form: not a lie, but a promise wider
/// than the mechanism behind it.
///
/// THE GUARD CHECKS EVERY SURFACE, NOT THE PAIRS IN USE TODAY, and that is a deliberate
/// choice with a price. Measured on 2026-09-05: the failed verdict cleared the threshold on
/// the base surface by 0.12 and fell to 4.11:1 on the raised one, which is the background of
/// every panel. Today no verdict is drawn on a panel, so a guard reading only real pairs
/// would have passed - and it would have passed BY COINCIDENCE, since moving a label into a
/// panel is a layout change nobody would connect to contrast. The surfaces are a closed set
/// of three, so the stricter question costs nothing to ask.
///
/// WHAT THIS GUARD CANNOT SEE, said plainly: whether the colour reaches the pixel. That is
/// the class of fault behind OBS-14, it has bitten this project twice, and rule 13 section 8
/// answers it with a screenshot and a person. A green run here means the value in the
/// dictionary is readable, not that anybody saw it.
/// </remarks>
public sealed class TextContrastTests
{
    /// <summary>Everything a control can be drawn on top of.</summary>
    private static readonly string[] Surfaces =
        ["SurfaceSunkenColor", "SurfaceBaseColor", "SurfaceRaisedColor"];

    /// <summary>Every colour that paints words a person is meant to read.</summary>
    private static readonly string[] TextColours =
    [
        "TextPrimaryColor",
        "TextSecondaryColor",
        "AccentBaseColor",
        "VerdictPassedColor",
        "VerdictFailedColor",
        "VerdictBlockedColor",
        "VerdictNotApplicableColor",
    ];

    /// <summary>
    /// Text colours the threshold deliberately does not apply to, each with its reason.
    /// TextDisabled is the only one: WCAG 1.4.3 exempts text that is part of an inactive
    /// control, and dimming is the whole point of it - a disabled field that reads as
    /// crisply as an enabled one is the fault this project measured on 2026-09-05.
    /// </summary>
    private static readonly string[] ExemptTextColours = ["TextDisabledColor"];

    /// <summary>Text that only ever sits on a filled button - the primary's and Stop's caption.</summary>
    /// <remarks>
    /// Kept apart from TextColours because it fails on every surface on purpose: it is dark
    /// text, chosen to read on the fills, which are light. Checking it against the surfaces
    /// would redden for the right colour, and leaving it out would leave it unwatched. So it is
    /// checked against the fills it sits on, Wcag.FilledButtonFills.
    /// </remarks>
    private static readonly string[] TextOnAccentColours = ["TextOnAccentColor"];

    /// <summary>
    /// Colours that never paint text. They answer to WCAG 1.4.11 at 3:1 instead. The focus ring
    /// is measured in <see cref="FocusContrastTests"/>, the activity marks below. The button
    /// fills are checked as what a caption sits on, above.
    /// </summary>
    private static readonly string[] NonTextColours =
    [
        "StrokeSubtleColor", "AccentHoverColor", "DangerBaseColor", "DangerHoverColor",
        "ActivityWorkingColor", "ActivityChangingColor", "SeriesWrittenColor", "SeriesReadColor",
    ];

    /// <summary>The marks of the run activity badge, which carry its state to the eye.</summary>
    private static readonly string[] ActivityMarkColours =
        ["ActivityWorkingColor", "ActivityChangingColor", "SeriesWrittenColor", "SeriesReadColor"];

    [Fact]
    public void EveryTextColourIsReadableOnEverySurface()
    {
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        var tooFaint = new List<string>();

        foreach (string colour in TextColours)
        {
            foreach (string surface in Surfaces)
            {
                double ratio = Wcag.Contrast(palette[colour], palette[surface]);
                if (ratio < Wcag.TextThreshold)
                {
                    tooFaint.Add($"{colour} on {surface} is {ratio:0.00}:1");
                }
            }
        }

        Assert.True(
            tooFaint.Count == 0,
            $"Ordinary text needs {Wcag.TextThreshold:0.0}:1 under WCAG 1.4.3 and these pairs "
            + $"do not reach it:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", tooFaint)}"
            + $"{Environment.NewLine}Either the colour or the surface has to move. A colour that "
            + "genuinely does not need the threshold belongs in ExemptTextColours WITH ITS REASON, "
            + "not out of the list.");
    }

    [Fact]
    public void ACaptionOnAFilledButtonIsReadableOnEveryFill()
    {
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        Assert.True(TextOnAccentColours.All(palette.ContainsKey), "A text-on-accent colour is missing from the palette.");
        Assert.True(Wcag.FilledButtonFills.All(palette.ContainsKey), "A filled button's fill is missing from the palette.");

        var tooFaint = new List<string>();
        foreach (string colour in TextOnAccentColours)
        {
            foreach (string fill in Wcag.FilledButtonFills)
            {
                double ratio = Wcag.Contrast(palette[colour], palette[fill]);
                if (ratio < Wcag.TextThreshold)
                {
                    tooFaint.Add($"{colour} on {fill} is {ratio:0.00}:1");
                }
            }
        }

        Assert.True(
            tooFaint.Count == 0,
            $"A caption on the accent needs {Wcag.TextThreshold:0.0}:1 like any other text:"
            + $"{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", tooFaint)}");
    }

    /// <summary>The activity marks are seen on every surface, so a state is not shown in a mark nobody sees.</summary>
    /// <remarks>
    /// The badge sits on the raised surface today. Every surface is checked for the reason the
    /// text colours are: the guard should not depend on where the badge happens to sit.
    /// </remarks>
    [Fact]
    public void EveryActivityMarkStandsOutOnEverySurface()
    {
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        Assert.True(ActivityMarkColours.All(palette.ContainsKey), "An activity mark colour is missing from the palette.");

        var tooFaint = new List<string>();
        foreach (string colour in ActivityMarkColours)
        {
            foreach (string surface in Surfaces)
            {
                double ratio = Wcag.Contrast(palette[colour], palette[surface]);
                if (ratio < Wcag.NonTextThreshold)
                {
                    tooFaint.Add($"{colour} on {surface} is {ratio:0.00}:1");
                }
            }
        }

        Assert.True(
            tooFaint.Count == 0,
            $"A mark needs {Wcag.NonTextThreshold:0.0}:1 under WCAG 1.4.11:"
            + $"{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", tooFaint)}");
    }

    [Fact]
    public void EveryColourInTheDictionaryIsClassified()
    {
        // Without this the guard above covers whatever somebody remembered to list, and a colour
        // added later is unwatched while every test stays green. Equality rather than a count,
        // because a count drifts from the code - measured twice in both directions in this
        // project's parity ratchet at OBS-22.
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();

        string[] classified = [.. Surfaces, .. TextColours, .. ExemptTextColours, .. NonTextColours, .. TextOnAccentColours];
        var unclassified = palette.Keys.Where(name => !classified.Contains(name)).ToList();
        var missing = classified.Where(name => !palette.ContainsKey(name)).ToList();

        Assert.True(
            unclassified.Count == 0,
            $"The appearance dictionary names colours this guard has never been told about, so "
            + $"nothing checks whether they are readable: {string.Join(", ", unclassified)}. Put "
            + "each one in Surfaces, TextColours, ExemptTextColours or NonTextColours.");

        Assert.True(
            missing.Count == 0,
            $"This guard names colours the dictionary does not define, so it is checking nothing "
            + $"where it reads as checking something: {string.Join(", ", missing)}.");
    }

    [Fact]
    public void EveryBrushDrawingTextIsOnTheTextList()
    {
        // This is what stops TextColours being a wish. The list above says which colours paint
        // words. This reads the markup and finds which ones ACTUALLY do. Painting text with a
        // brush classified as non-text - AccentHover, say, which is declared and unused - would
        // otherwise escape the threshold entirely while the classification test stayed green.
        IReadOnlyDictionary<string, string> brushColours = Wcag.BrushColours();
        string[] allowed = [.. TextColours, .. ExemptTextColours, .. TextOnAccentColours];

        var offenders = new List<string>();
        foreach ((string file, string brush) in ForegroundBrushes())
        {
            if (!brushColours.TryGetValue(brush, out string? colour))
            {
                offenders.Add($"{Path.GetFileName(file)} paints text with '{brush}', which the "
                    + "dictionary does not define as a brush");
                continue;
            }

            if (!allowed.Contains(colour))
            {
                offenders.Add($"{Path.GetFileName(file)} paints text with '{brush}' ({colour}), "
                    + "which is not classified as a text colour");
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Text is being painted with colours no contrast threshold applies to:"
            + $"{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", offenders)}");
    }

    [Fact]
    public void TheMarkupTheseAssertionsReadIsReallyThere()
    {
        // Three floors, because each assertion above has its own way of passing over nothing.
        IReadOnlyDictionary<string, (double R, double G, double B)> palette = Wcag.Palette();
        Assert.True(palette.Count > 0, $"No colours parsed out of {Wcag.DictionaryPath}.");

        IReadOnlyDictionary<string, string> brushes = Wcag.BrushColours();
        Assert.True(brushes.Count > 0, $"No brushes parsed out of {Wcag.DictionaryPath}.");

        // A list rather than a count, so this floor cannot be satisfied by a reader that found
        // one usage in one file. These three are painted in different files and one of them is
        // reached only through a Setter in the dictionary, so all three shapes of the scan have
        // to work for this to pass.
        List<string> found = [.. ForegroundBrushes().Select(use => use.Brush).Distinct()];
        foreach (string expected in new[] { "TextPrimary", "TextSecondary", "VerdictNotApplicable" })
        {
            Assert.True(
                found.Contains(expected),
                $"The scan for text brushes never found '{expected}', which is painted in the "
                + $"markup. It found: {string.Join(", ", found)}. The scan is broken, not the views.");
        }
    }

    private static readonly Regex ForegroundAttribute =
        new(@"Foreground=""\{StaticResource\s+([A-Za-z0-9_]+)\s*\}""", RegexOptions.Compiled, RegexLimit.Time);

    private static readonly Regex ForegroundSetter =
        new(@"Property=""Foreground""\s+Value=""\{StaticResource\s+([A-Za-z0-9_]+)\s*\}""",
            RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// Every brush used to paint text, from the views AND from the dictionary. The dictionary
    /// has to be in scope even though it is excluded from the literal guard: a Setter there
    /// paints the text of every control of a type, which is wider reach than any single view.
    /// </summary>
    private static IEnumerable<(string File, string Brush)> ForegroundBrushes()
    {
        foreach (string file in ViewScan.Files().Concat(ViewScan.Dictionaries()))
        {
            if (!File.Exists(file))
            {
                continue;
            }

            string markup = File.ReadAllText(file);
            foreach (Match match in ForegroundAttribute.Matches(markup))
            {
                yield return (file, match.Groups[1].Value);
            }

            foreach (Match match in ForegroundSetter.Matches(markup))
            {
                yield return (file, match.Groups[1].Value);
            }
        }
    }
}
