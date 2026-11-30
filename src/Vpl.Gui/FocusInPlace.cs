using System.Windows;

namespace Vpl.Gui;

/// <summary>
/// Gives an element the keyboard focus without scrolling the window to it - OBS-112.
/// </summary>
/// <remarks>
/// 🔴 WHY THIS EXISTS. WPF scrolls every element that gets the focus into view: OnGotFocus calls
/// BringIntoView when the element holds the keyboard focus (FrameworkElement, WPF source read
/// 2026-11-30). The consent window gives the focus to "Do not start" as it opens, and that button
/// is the last thing on the page - so on a low screen the window opened scrolled to its end, with
/// its heading and the program's path above the edge of the view (seen on a 1024x768 guest,
/// 2026-11-30). A consent asked for with the command out of sight is the one thing that screen
/// must not do.
///
/// HOW. The request to scroll is a bubbling routed event, and ScrollViewer listens for it with a
/// class handler that skips events already handled (ScrollViewer, WPF source read 2026-11-30). So
/// for the length of this one call the target marks its own requests handled, and the scroller
/// never hears them. The handler is gone as soon as the call returns - moving the focus with Tab
/// afterwards scrolls exactly as it always does.
/// </remarks>
public static class FocusInPlace
{
    private static readonly RequestBringIntoViewEventHandler Swallow = (_, e) => e.Handled = true;

    /// <summary>Focuses the element and leaves the scroll position where it is.</summary>
    public static void Give(UIElement target)
    {
        ArgumentNullException.ThrowIfNull(target);

        WithoutScrolling(target, () => target.Focus());
    }

    /// <summary>
    /// Runs the action while every request to scroll the target, or anything inside it, into view
    /// is kept from the scrollers around it.
    /// </summary>
    public static void WithoutScrolling(UIElement target, Action action)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(action);

        target.AddHandler(FrameworkElement.RequestBringIntoViewEvent, Swallow);
        try
        {
            action();
        }
        finally
        {
            target.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, Swallow);
        }
    }
}
