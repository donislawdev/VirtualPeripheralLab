using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Vpl.Gui;

/// <summary>
/// Hands the mouse wheel from a scroller inside a page to the page, once the inner scroller
/// cannot go any further that way.
/// </summary>
/// <remarks>
/// 🔴 A NESTED SCROLLER KEEPS THE WHEEL EVEN WHEN IT HAS NOTHING LEFT TO SCROLL. WPF's
/// ScrollViewer marks every wheel turn over it as handled, at its end or not, so a page holding
/// two logs could only be scrolled with the pointer kept off both - which the owner's first real
/// use of the run screen found hard (2026-12-01): the logs fill most of the window once a run
/// has said something.
///
/// So a scroller that asks for this keeps the wheel while it can move in the wheel's direction,
/// and passes the turn up the tree as soon as it is at that end. Scrolling down through a log
/// therefore reads the log to its last line and then carries on down the page, which is what a
/// browser does with a box inside a page.
///
/// Opted into per scroller rather than set for every ScrollViewer by type: a window's own
/// scroller is the outermost one and has nobody to hand the wheel to, and a text box keeps a
/// scroller inside its template that is none of this class's business.
///
/// <see cref="Keeps"/> decides without a window, so the rule is tested on numbers.
/// </remarks>
public static class WheelHandover
{
    /// <summary>
    /// How close to an end counts as the end, in device independent pixels.
    /// </summary>
    /// <remarks>
    /// Half a pixel, below anything a person can see, so that an offset left a fraction short of
    /// its end by layout rounding does not keep the wheel for a scroll nobody would notice.
    /// </remarks>
    public const double EndTolerance = 0.5;

    /// <summary>Whether this scroller passes the wheel to the page at its ends.</summary>
    public static readonly DependencyProperty ToPageAtTheEndsProperty = DependencyProperty.RegisterAttached(
        "ToPageAtTheEnds",
        typeof(bool),
        typeof(WheelHandover),
        new PropertyMetadata(false, OnToPageAtTheEndsChanged));

    public static bool GetToPageAtTheEnds(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ToPageAtTheEndsProperty);
    }

    public static void SetToPageAtTheEnds(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ToPageAtTheEndsProperty, value);
    }

    /// <summary>Whether a scroller at this offset keeps a wheel turn of this direction.</summary>
    /// <param name="verticalOffset">How far down the scroller is.</param>
    /// <param name="scrollableHeight">How far down it can go.</param>
    /// <param name="delta">The turn: positive towards the top, negative towards the bottom.</param>
    public static bool Keeps(double verticalOffset, double scrollableHeight, int delta) => delta switch
    {
        > 0 => verticalOffset > EndTolerance,
        < 0 => verticalOffset < scrollableHeight - EndTolerance,
        _ => false,
    };

    private static void OnToPageAtTheEndsChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is not ScrollViewer scroller)
        {
            return;
        }

        scroller.PreviewMouseWheel -= OnPreviewMouseWheel;

        if (change.NewValue is true)
        {
            scroller.PreviewMouseWheel += OnPreviewMouseWheel;
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer scroller
            || Keeps(scroller.VerticalOffset, scroller.ScrollableHeight, e.Delta)
            || VisualTreeHelper.GetParent(scroller) is not UIElement parent)
        {
            return;
        }

        // The inner scroller would take the turn and do nothing with it, so it never sees it,
        // and the same turn starts again from the scroller's parent - from where it rises to
        // the page's scroller like any wheel turn over the page itself.
        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = scroller,
        });
    }
}
