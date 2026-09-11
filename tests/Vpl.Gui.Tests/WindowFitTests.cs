using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the three things that together decide whether a window can be used on a screen
/// smaller than the one it was written on.
/// </summary>
/// <remarks>
/// 🔴 WHAT WENT WRONG AND WHY NOTHING SAW IT. Measured 2026-09-12: every window carried
/// SizeToContent="WidthAndHeight" spelled out in its own file, which makes a window
/// compute its size from content and DISCARD every other request - a smaller size, and
/// maximise too. The create screen settled at 1067x1499 and stayed there. On a 1920x1080
/// desktop its bottom 459 pixels were off the screen, on a 1366x768 laptop 771, and with
/// no scrolling anywhere that content was UNREACHABLE rather than merely unseen - the
/// button that creates the device among it. The author's screen is 3840x2160, so nothing
/// looked wrong for three weeks.
///
/// 🔴 AND THEN THE FIRST FIX FAILED THE SAME WAY, WHICH IS WHY THESE GUARDS EXIST AT ALL.
/// The settings were moved into one style with TargetType="Window" and no key. An
/// implicit style is looked up by an element's EXACT type, and every window here is its
/// own type deriving from Window - so it applied to nothing. It built, it parsed, no
/// guard reddened, and all three windows lost their background AND their sizing at once.
/// The tell was three different screens coming up at an identical 2880x1537. ⚠️ A single
/// wrong number would have read as a layout opinion; only the SAMENESS gave it away.
///
/// ⚠️ WHAT THESE READ AND WHAT THEY THEREFORE CANNOT SAY. They read the view files as
/// text, which is what every appearance guard here does. That answers "is the wiring
/// present" and never "does the window fit on a 1366x768 laptop" - the second is a
/// question about a live desktop and its answer is tools/gui/stany-okna.ps1 plus a
/// person. These stop the wiring being removed by accident; they do not stop a layout
/// from being wrong. Full reasoning: ADR-54.
/// </remarks>
public sealed class WindowFitTests
{
    private const string SharedStyle = "Style=\"{StaticResource ToolWindow}\"";

    [Fact]
    public void EveryWindowWearsTheSharedWindowStyle()
    {
        List<string> without = WindowViews()
            .Where(view => !view.Text.Contains(SharedStyle, StringComparison.Ordinal))
            .Select(view => view.Name)
            .ToList();

        Assert.True(
            without.Count == 0,
            "Every window has to name the shared style, because a keyless TargetType=\"Window\" " +
            "style reaches no window in this product - each one is its own derived type. " +
            "Windows not naming it: " + string.Join(", ", without));
    }

    [Fact]
    public void EveryWindowPutsItsContentInsideAScroller()
    {
        List<string> without = WindowViews()
            .Where(view => !view.Text.Contains("<ScrollViewer", StringComparison.Ordinal))
            .Select(view => view.Name)
            .ToList();

        Assert.True(
            without.Count == 0,
            "Every window needs a scroller around its content. Without one, anything below " +
            "the screen edge is unreachable rather than merely unseen - measured at 459 " +
            "pixels of a create screen on an ordinary 1920x1080 desktop. " +
            "Windows without one: " + string.Join(", ", without));
    }

    [Fact]
    public void NoWindowDecidesItsOwnSizingRules()
    {
        // 🔴 THE POINT IS THE SECOND WINDOW, NOT THE FIRST. One window spelling this out
        // is merely untidy; the fault was that THREE did, so the same mistake had to be
        // found and fixed three times and could be fixed in two of them.
        // 🔴 THE EQUALS SIGN IS THE WHOLE ASSERTION. Without it this matches the word
        // wherever it appears, and these files EXPLAIN what the setting does - so the
        // first version reddened on its own comments. A guard that cannot tell a
        // description from an instruction gets switched off within the week.
        List<string> deciding = WindowViews()
            .Where(view => view.Text.Contains("SizeToContent=", StringComparison.Ordinal))
            .Select(view => view.Name)
            .ToList();

        Assert.True(
            deciding.Count == 0,
            "How a window sizes itself belongs to the shared style and to nowhere else. " +
            "Windows deciding it themselves: " + string.Join(", ", deciding));
    }

    [Fact]
    public void TheSharedStyleStillCarriesEveryPartThatIsLoadBearing()
    {
        // Each of these does a different job and removing any one brings the fault back
        // in a different shape: without the maximum the window grows past the screen,
        // without the release it refuses every size but its own, without the minimum a
        // narrow window clips at the right edge where nothing scrolls sideways.
        string[] required =
        [
            "x:Key=\"ToolWindow\"",
            "Property=\"SizeToContent\"",
            "Property=\"MaxHeight\"",
            "Property=\"MaxWidth\"",
            "Property=\"MinWidth\"",
            "WindowSizing.FitsContentThenFree",

            // The scroller's own setting, named here rather than in a guard of its own,
            // because a scroller that may not scroll vertically is the same fault as no
            // scroller at all - and this is the one part of it a text guard can see.
            "Property=\"VerticalScrollBarVisibility\"",
        ];

        string dictionary = File.ReadAllText(
            Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Appearance.xaml"));

        List<string> missing = required
            .Where(part => !dictionary.Contains(part, StringComparison.Ordinal))
            .ToList();

        Assert.True(
            missing.Count == 0,
            "The shared window style is missing parts that each carry their own half of " +
            "the fit: " + string.Join(", ", missing));
    }

    /// <summary>
    /// The view files whose root is a window, never an empty set.
    /// </summary>
    /// <remarks>
    /// ⚠️ FINDING NOTHING IS A FAILURE HERE. Not every view is a window - the device plan
    /// is a user control shared by two screens and has no size of its own to get wrong -
    /// so this filters. A filter that quietly matched nothing would leave four green
    /// tests watching an empty list, which is the shape a guard takes after it has
    /// stopped guarding.
    /// </remarks>
    private static IEnumerable<(string Name, string Text)> WindowViews()
    {
        var found = ViewScan.Files()
            .Select(path => (Name: Path.GetFileName(path), Text: File.ReadAllText(path)))
            .Where(view => view.Text.Contains("<Window", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            found.Count > 0,
            "No window views were found, so these guards are watching nothing. Either the " +
            "views moved or the filter stopped matching.");

        return found;
    }
}
