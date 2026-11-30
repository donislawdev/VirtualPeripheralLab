using System;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Focus given without scrolling - OBS-112: the consent window opened scrolled to its answers,
/// with its heading and the program's path above the view.
/// </summary>
/// <remarks>
/// A window that is not shown never holds the keyboard focus, so Focus alone would raise nothing
/// here and every test would pass by measuring nothing. The tests raise the request to scroll
/// directly, the way WPF raises it when the focus arrives, and count what reaches the parent - which
/// listens the way ScrollViewer does, skipping requests already handled. The first test is the
/// canary: it shows the request does reach the parent when nothing stops it.
/// </remarks>
public sealed class FocusInPlaceTests
{
    [Fact]
    public void WithoutItTheRequestToScrollReachesTheParent()
    {
        InterfaceThread.Run(() =>
        {
            (Button button, Func<int> heard) = ButtonInParent();

            button.BringIntoView();

            Assert.Equal(1, heard());
        });
    }

    [Fact]
    public void InsideItTheRequestToScrollStopsAtTheTarget()
    {
        InterfaceThread.Run(() =>
        {
            (Button button, Func<int> heard) = ButtonInParent();

            FocusInPlace.WithoutScrolling(button, button.BringIntoView);

            Assert.Equal(0, heard());
        });
    }

    [Fact]
    public void AfterItTheTargetScrollsIntoViewAsBefore()
    {
        InterfaceThread.Run(() =>
        {
            (Button button, Func<int> heard) = ButtonInParent();
            FocusInPlace.WithoutScrolling(button, button.BringIntoView);

            button.BringIntoView();

            Assert.Equal(1, heard());
        });
    }

    [Fact]
    public void AnActionThatThrowsStillLeavesTheTargetScrollingAsBefore()
    {
        InterfaceThread.Run(() =>
        {
            (Button button, Func<int> heard) = ButtonInParent();

            Assert.Throws<InvalidOperationException>(
                () => FocusInPlace.WithoutScrolling(button, () => throw new InvalidOperationException("planted")));
            button.BringIntoView();

            Assert.Equal(1, heard());
        });
    }

    /// <summary>A button inside a parent that counts the requests to scroll it hears.</summary>
    private static (Button Button, Func<int> Heard) ButtonInParent()
    {
        var button = new Button();
        var parent = new Border { Child = button };
        int heard = 0;

        // handledEventsToo false, as ScrollViewer registers its own handler.
        parent.AddHandler(
            FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler((_, _) => heard++),
            handledEventsToo: false);

        return (button, () => heard);
    }
}
