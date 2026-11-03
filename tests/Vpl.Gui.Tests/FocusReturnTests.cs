using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// What counts as focus left with nobody once a wait ends - W18, OBS-97.
/// </summary>
/// <remarks>
/// 🔴 THE TREE MIRRORS THE ONE MEASURED. On the live screen 2026-11-03 the load button sat in
/// the path row inside the window's scroller, and while the row was inert WPF moved focus to
/// that scroller. The tree here is the same shape, with a border standing for the window: a
/// window gets its handle by being shown, and a shown window takes focus from the person at
/// this machine.
///
/// ⚠️ WHAT THIS CANNOT SAY: that a window calls this, or that WPF still moves focus where it did.
/// Both need a shown window, and the answer to both is the C4 arm on the machine test, with the
/// focus probe in tools/sondy/w18-litera/fokus.
/// </remarks>
public sealed class FocusReturnTests
{
    [Fact]
    public void FocusWpfMovedUpToTheWindowsScrollerIsLeftWithNobody()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();

            Assert.True(FocusReturn.IsLeftWithNobody(screen.Scroller, screen.Load));
        });
    }

    [Fact]
    public void FocusOnAnyAncestorUpToTheOutermostIsLeftWithNobody()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();

            Assert.True(FocusReturn.IsLeftWithNobody(screen.Row, screen.Load));
            Assert.True(FocusReturn.IsLeftWithNobody(screen.Root, screen.Load));
        });
    }

    [Fact]
    public void FocusNowhereOrStillOnTheControlIsLeftWithNobody()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();

            Assert.True(FocusReturn.IsLeftWithNobody(null, screen.Load));
            Assert.True(FocusReturn.IsLeftWithNobody(screen.Load, screen.Load));
        });
    }

    /// <summary>The person clicked into the path while the file was read - that stays theirs.</summary>
    [Fact]
    public void FocusOnAnotherFieldBesideTheControlIsSomebodysChoice()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();

            Assert.False(FocusReturn.IsLeftWithNobody(screen.Path, screen.Load));
        });
    }

    [Fact]
    public void FocusInAnotherTreeIsSomebodysChoice()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();
            var elsewhere = new Screen();

            Assert.False(FocusReturn.IsLeftWithNobody(elsewhere.Scroller, screen.Load));
            Assert.False(FocusReturn.IsLeftWithNobody(elsewhere.Load, screen.Load));
        });
    }

    /// <summary>A hyperlink has no visual parents to compare, so it is answered rather than thrown.</summary>
    [Fact]
    public void FocusOnSomethingThatIsNotAVisualIsSomebodysChoice()
    {
        InterfaceThread.Run(() =>
        {
            var screen = new Screen();

            Assert.False(FocusReturn.IsLeftWithNobody(new Hyperlink(), screen.Load));
        });
    }

    /// <summary>
    /// A border for the window, the window's scroller, a row, a path field and the load button.
    /// </summary>
    private sealed class Screen
    {
        public Screen()
        {
            Row.Children.Add(Path);
            Row.Children.Add(Load);
            Scroller.Content = Row;
            Root.Child = Scroller;

            // A scroller places its content through its template, and the template is applied
            // when it is first measured. Until then the row is its content but not its visual
            // child, and every ancestor question here would be answered no for that reason alone.
            Root.Measure(new Size(400, 400));

            // Checked rather than assumed: a tree that did not come out as intended would let
            // the "somebody's choice" answers pass without the rule being asked at all.
            Assert.True(Load.IsDescendantOf(Scroller), "The load button never became a visual descendant of the scroller.");
            Assert.True(Load.IsDescendantOf(Root), "The load button never became a visual descendant of the root.");
        }

        public Border Root { get; } = new();

        public ScrollViewer Scroller { get; } = new();

        public StackPanel Row { get; } = new();

        public TextBox Path { get; } = new();

        public Button Load { get; } = new();
    }
}
