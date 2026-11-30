using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Where a window ends up once it is put inside the work area - OBS-109.
/// </summary>
/// <remarks>
/// The first two rows are the two windows measured on a 1024x768 screen with a 48 pixel taskbar
/// on 2026-11-30, before the fix: the run window hung 61 pixels under the taskbar and the consent
/// window 170, both of its buttons among them. The rest are the shapes a screen can take that
/// the author's own does not show: the taskbar on another edge, a second monitor left of the
/// primary one, a work area narrower than the smallest the window may be.
///
/// Whether the real window is moved at all is a question about a live desktop, and its answer is
/// the placement line of tools/gui/render, not this table.
/// </remarks>
public sealed class WorkAreaFitTests
{
    /// <summary>The guest screen: 1024x768 less a 48 pixel taskbar at the bottom.</summary>
    private static readonly Rect Guest = new(0, 0, 1024, 720);

    /// <summary>The window style's minimum width, WidthWindowMinimum.</summary>
    private static readonly Size Minimum = new(608, 0);

    private static readonly (string Name, Rect Window, Rect WorkArea, Size Minimum, Rect Expected)[] Cases =
    [
        ("run window measured on the guest: taller than the work area and under the taskbar",
            new Rect(52, 52, 648, 736), Guest, Minimum, new Rect(52, 0, 648, 720)),
        ("consent window measured on the guest: centred on its owner, 170 pixels under the taskbar",
            new Rect(0, 161, 644, 736), Guest, Minimum, new Rect(0, 0, 644, 720)),
        ("a window that fits stays where it stands",
            new Rect(100, 100, 640, 400), Guest, Minimum, new Rect(100, 100, 640, 400)),
        ("a shorter window under the taskbar moves up only as far as it overhangs",
            new Rect(100, 500, 640, 400), Guest, Minimum, new Rect(100, 320, 640, 400)),
        ("a window past the right edge moves left only as far as it overhangs",
            new Rect(700, 100, 640, 400), Guest, Minimum, new Rect(384, 100, 640, 400)),
        ("a wider window than the work area is narrowed and starts at its left edge",
            new Rect(200, 100, 1200, 400), Guest, Minimum, new Rect(0, 100, 1024, 400)),
        ("taskbar at the top: a window above the work area moves down",
            new Rect(100, 10, 640, 400), new Rect(0, 48, 1024, 720), Minimum, new Rect(100, 48, 640, 400)),
        ("taskbar at the left: a window left of the work area moves right",
            new Rect(0, 100, 640, 400), new Rect(48, 0, 976, 768), Minimum, new Rect(48, 100, 640, 400)),
        ("a second monitor left of the primary one keeps the window on it, at negative coordinates",
            new Rect(-400, 300, 640, 500), new Rect(-1366, 0, 1366, 728), Minimum, new Rect(-640, 228, 640, 500)),
        ("a work area narrower than the minimum keeps the minimum and the top left corner on the screen",
            new Rect(100, 100, 700, 400), new Rect(0, 0, 600, 560), Minimum, new Rect(0, 100, 608, 400)),
        ("a work area shorter than the minimum height keeps the title bar on the screen",
            new Rect(100, 100, 640, 400), new Rect(0, 0, 1024, 300), new Size(608, 350), new Rect(100, 0, 640, 350)),
        ("no work area to fit into leaves the window alone",
            new Rect(52, 52, 648, 736), Rect.Empty, Minimum, new Rect(52, 52, 648, 736)),
    ];

    [Fact]
    public void EveryWindowLandsWhereTheTableSays()
    {
        List<string> wrong = Cases
            .Select(c => (c.Name, c.Expected, Actual: WorkAreaFit.Within(c.Window, c.WorkArea, c.Minimum)))
            .Where(c => c.Actual != c.Expected)
            .Select(c => $"{c.Name}: expected {c.Expected}, got {c.Actual}")
            .ToList();

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// The table is run against fits that are wrong on purpose, and each one has to fail it -
    /// otherwise the table could pass a fit that leaves the bug in place.
    /// </summary>
    [Fact]
    public void TheTableRejectsAFitThatDoesNothingOrOnlyMovesOrOnlyShrinks()
    {
        var planted = new (string Name, Func<Rect, Rect, Size, Rect> Fit)[]
        {
            ("does nothing", (window, _, _) => window),
            ("moves without shrinking", (window, work, _) => new Rect(
                Math.Max(work.Left, Math.Min(window.Left, work.Right - window.Width)),
                Math.Max(work.Top, Math.Min(window.Top, work.Bottom - window.Height)),
                window.Width,
                window.Height)),
            ("shrinks without moving", (window, work, _) => new Rect(
                window.Left,
                window.Top,
                Math.Min(window.Width, work.Width),
                Math.Min(window.Height, work.Height))),
        };

        List<string> unnoticed = planted
            .Where(p => Cases.Where(c => !c.WorkArea.IsEmpty).All(c => p.Fit(c.Window, c.WorkArea, c.Minimum) == c.Expected))
            .Select(p => p.Name)
            .ToList();

        Assert.True(unnoticed.Count == 0, "The table passes a wrong fit: " + string.Join(", ", unnoticed));
    }
}
