using System.Windows;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// When a window that sizes itself to its content lets go of that size - W18, OBS-98.
/// </summary>
/// <remarks>
/// The moment is decided by <see cref="SizeHandover"/>, which knows nothing of WPF, and most of
/// what matters is asked of it directly. The wiring is asked of a real window that is never
/// shown - its first layout stood in for by raising Loaded on it - because a shown window takes
/// keyboard focus from the person at this machine.
///
/// ⚠️ WHAT THIS CANNOT SAY: that the size read after content arrives late is the size WITH that
/// content. That release waits for the next layout, a window never shown is never laid out, and
/// the answer is a screenshot of both device screens on the machine test.
/// </remarks>
public sealed class WindowSizingTests
{
    [Fact]
    public void AWindowWaitingForNothingLetsGoAtItsFirstLayoutAndNeverAgain()
    {
        var handover = new SizeHandover();

        Assert.True(handover.LaidOut());
        Assert.False(handover.LaidOut());
        Assert.False(handover.ContentSettled());
    }

    /// <summary>🔴 The whole of OBS-98: the first layout holds a status line, not the plan.</summary>
    [Fact]
    public void AWindowWaitingForContentKeepsFittingItUntilTheContentIsIn()
    {
        var handover = new SizeHandover();
        handover.WaitForContent();

        Assert.False(handover.LaidOut());
        Assert.True(handover.ContentSettled());
        Assert.False(handover.ContentSettled());
    }

    /// <summary>A local file can be read before the window has been laid out at all.</summary>
    [Fact]
    public void ContentInBeforeTheFirstLayoutLetsGoAtThatLayout()
    {
        var handover = new SizeHandover();
        handover.WaitForContent();

        Assert.False(handover.ContentSettled());
        Assert.True(handover.LaidOut());
    }

    /// <summary>A later read asks again, and a size the person may have dragged stays theirs.</summary>
    [Fact]
    public void WaitingAskedForOnceTheSizeHasGoneChangesNothing()
    {
        var handover = new SizeHandover();
        Assert.True(handover.LaidOut());

        handover.WaitForContent();

        Assert.False(handover.ContentSettled());
    }

    [Fact]
    public void AFittingWindowWaitingForNothingLetsGoAtItsFirstLayout()
    {
        InterfaceThread.Run(() =>
        {
            Window window = FittingWindow();

            RaiseLoaded(window);

            Assert.Equal(WindowSizing.AfterFirstLayout, window.SizeToContent);
        });
    }

    [Fact]
    public void AFittingWindowWaitingForContentStillFitsItAfterItsFirstLayout()
    {
        InterfaceThread.Run(() =>
        {
            Window window = FittingWindow();
            WindowSizing.WaitForContent(window);

            RaiseLoaded(window);

            Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);
        });
    }

    [Fact]
    public void AFittingWindowWhoseContentCameFirstLetsGoAtItsFirstLayout()
    {
        InterfaceThread.Run(() =>
        {
            Window window = FittingWindow();
            WindowSizing.WaitForContent(window);
            WindowSizing.ContentSettled(window);

            RaiseLoaded(window);

            Assert.Equal(WindowSizing.AfterFirstLayout, window.SizeToContent);
        });
    }

    /// <summary>Set the way the shared window style sets it, without the style's dictionary.</summary>
    private static Window FittingWindow()
    {
        var window = new Window { SizeToContent = SizeToContent.WidthAndHeight };
        WindowSizing.SetFitsContentThenFree(window, true);
        return window;
    }

    private static void RaiseLoaded(Window window) =>
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, window));
}
