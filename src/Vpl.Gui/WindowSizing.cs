using System.Windows;
using System.Windows.Threading;

namespace Vpl.Gui;

/// <summary>
/// Lets a window take its size from its content once, and then hand that size over to
/// the person using it.
/// </summary>
/// <remarks>
/// 🔴 WHY THIS EXISTS. Sizing to content is the right FIRST answer and the wrong LAST
/// one. Measured 2026-09-12: the create screen settled at 1067x1499 and then ignored
/// every request to change it - a smaller size, and maximise too - because a window with
/// SizeToContent set recomputes its size from content and discards anything else. On a
/// 1920x1080 desktop that window is 459 pixels too tall, on a 1366x768 laptop 771, and
/// with no scrolling anywhere the part under the edge was not merely unseen: it was
/// UNREACHABLE, including the button that creates the device. The author's own screen is
/// 3840x2160, which is why nothing looked wrong for three weeks.
///
/// ⚠️ THE FIX IS NOT "PICK A WINDOW SIZE". A number chosen to make one screen look right
/// is exactly what the appearance dictionary refuses to hold - hard geometry stops being
/// right at the first change of font, scaling or translation. So the window still
/// computes its own size from what is in it. It simply stops insisting on it afterwards.
///
/// HOW IT BEHAVES, IN ORDER: the window measures its content and sizes to it. The
/// dictionary's maximum keeps that below the screen's working area. This releases the
/// constraint once the first layout is done, so the size becomes an ordinary window size
/// that can be dragged, maximised and restored. While it grows, the window is moved into the
/// work area of the monitor it stands on, and at the release it is shrunk into it if it must
/// (<see cref="ScreenWorkArea"/>, OBS-109) - the maximum bounds a size and says nothing about
/// where the window stands.
///
/// 🔴 A WINDOW WHOSE CONTENT ARRIVES AFTER IT OPENS SAYS SO - OBS-98. Released at the first
/// layout, such a window keeps the size of whatever stood in for the content, and since R11
/// that is a status line. <see cref="WaitForContent"/> holds the release until
/// <see cref="ContentSettled"/>, and <see cref="SizeHandover"/> decides the moment.
///
/// ⚠️ AN ATTACHED PROPERTY RATHER THAN A LINE IN EACH WINDOW, and the reason is the one
/// the interface rules give for everything else here: three windows exist today and the
/// fourth must not have to remember. It is set once, in the type keyed Window style, so
/// a window written next year gets this by existing rather than by being told.
/// </remarks>
public static class WindowSizing
{
    /// <summary>
    /// Whether this window should size itself to its content once and then let go.
    /// </summary>
    public static readonly DependencyProperty FitsContentThenFreeProperty =
        DependencyProperty.RegisterAttached(
            "FitsContentThenFree",
            typeof(bool),
            typeof(WindowSizing),
            new PropertyMetadata(false, OnFitsContentThenFreeChanged));

    /// <summary>Reads the flag. For XAML and for guards.</summary>
    public static bool GetFitsContentThenFree(DependencyObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (bool)target.GetValue(FitsContentThenFreeProperty);
    }

    /// <summary>Sets the flag.</summary>
    public static void SetFitsContentThenFree(DependencyObject target, bool value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(FitsContentThenFreeProperty, value);
    }

    /// <summary>
    /// What a window's <see cref="Window.SizeToContent"/> becomes once it has been laid
    /// out once.
    /// </summary>
    /// <remarks>
    /// Named rather than written at the point of use, so that the guard asserting this
    /// behaviour and the code performing it cannot drift apart into two opinions about
    /// what "let go" means.
    /// </remarks>
    public static SizeToContent AfterFirstLayout => SizeToContent.Manual;

    /// <summary>The moment each fitting window lets go, kept on the window itself.</summary>
    private static readonly DependencyProperty HandoverProperty =
        DependencyProperty.RegisterAttached(
            "Handover",
            typeof(SizeHandover),
            typeof(WindowSizing),
            new PropertyMetadata(null));

    /// <summary>
    /// Holds the size until <see cref="ContentSettled"/>, for a window that fills itself after
    /// it opens. Called before the window is shown.
    /// </summary>
    /// <remarks>
    /// Nothing happens for a window that does not fit its content - it has no size to hold.
    /// </remarks>
    public static void WaitForContent(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        HandoverOf(window)?.WaitForContent();
    }

    /// <summary>
    /// The content <see cref="WaitForContent"/> waited for is in the window, or is not coming.
    /// Safe to call after every fill - only the first one that matters does anything.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SIZE IS READ AFTER THE NEXT LAYOUT, NOT NOW. The content was set a moment ago and
    /// the window has not measured it yet, so the size it reports now is the one without it -
    /// the very fault this exists to stop. The release waits at the priority WPF raises Loaded
    /// at, which runs when layout and render have finished (DispatcherPriority, WPF
    /// documentation, read 2026-11-03).
    ///
    /// ⚠️ A WINDOW CLOSED IN BETWEEN IS LEFT ALONE. Closing removes its presentation source, and
    /// WPF raises Unloaded then (object lifetime events, WPF documentation, read 2026-11-03), so
    /// a window no longer loaded has nothing left to size.
    /// </remarks>
    public static void ContentSettled(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (HandoverOf(window)?.ContentSettled() is true)
        {
            window.Dispatcher.Post(
                () =>
                {
                    if (window.IsLoaded)
                    {
                        HandOver(window);
                    }
                },
                DispatcherPriority.Loaded);
        }
    }

    /// <summary>Makes the window as tall as what it shows now, when that is taller than the window is.</summary>
    /// <remarks>
    /// For a screen that changes into another one in the same window. Never shorter, because a window that
    /// jumps away from under the pointer is worse than one with some room at the bottom.
    /// </remarks>
    /// <param name="window">The window.</param>
    public static void GrowToContent(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (window.WindowState != WindowState.Normal || !window.IsLoaded)
        {
            return;
        }

        double height = window.ActualHeight;
        window.SizeToContent = SizeToContent.Height;
        window.UpdateLayout();
        window.Height = Math.Max(height, window.ActualHeight);
        window.SizeToContent = AfterFirstLayout;
        ScreenWorkArea.KeepInside(window);
    }

    private static SizeHandover? HandoverOf(Window window) => window.GetValue(HandoverProperty) as SizeHandover;

    private static void OnFitsContentThenFreeChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        if (target is not Window window)
        {
            // Set on something that is not a window. Ignored rather than thrown: this
            // arrives from a type keyed style, and a style that throws takes the screen
            // down with it for a mistake that costs nothing to survive.
            return;
        }

        window.Loaded -= ReleaseTheSize;
        window.SizeChanged -= FollowWhileGrowing;
        window.ClearValue(HandoverProperty);

        if (change.NewValue is true)
        {
            window.SetValue(HandoverProperty, new SizeHandover());
            window.Loaded += ReleaseTheSize;
            window.SizeChanged += FollowWhileGrowing;
        }
    }

    /// <summary>
    /// Each time the window grows or shrinks to its content, it moves into the work area at once
    /// - OBS-109. Only until the size is handed over: from then on a size change is the person's.
    /// </summary>
    private static void FollowWhileGrowing(object sender, SizeChangedEventArgs e)
    {
        if (sender is Window window)
        {
            ScreenWorkArea.MoveInside(window);
        }
    }

    /// <summary>
    /// The first layout - hands the size over unless the window is still waiting for content.
    /// </summary>
    /// <remarks>
    /// ⚠️ IT UNSUBSCRIBES BEFORE IT ACTS, AND THAT IS NOT TIDINESS. Loaded runs again
    /// whenever a window is re-parented into a new tree. A second run would snap the
    /// window back to its content size, undoing a size the person had chosen - a window
    /// that resizes itself while somebody is looking at it reads as a fault in the tool,
    /// not as a feature of the layout.
    /// </remarks>
    private static void ReleaseTheSize(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.Loaded -= ReleaseTheSize;

        if (HandoverOf(window)?.LaidOut() is true)
        {
            HandOver(window);
        }
    }

    /// <summary>
    /// Hands the size over, once.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SIZE IS WRITTEN DOWN BEFORE IT IS RELEASED, AND SKIPPING THAT STEP LOOKS
    /// EXACTLY LIKE NOT SKIPPING IT. A window sizing itself to content leaves Width and
    /// Height as NaN - the size lives in the layout pass, not in the properties. Release
    /// the constraint without recording it and there is nothing left saying how big the
    /// window was, so it falls back to a default that has nothing to do with content.
    ///
    /// Measured 2026-09-12, and the measurement is what caught it rather than review:
    /// with this missing, the three screens came up at 2880x1537 pixels EACH - the same
    /// size for three different contents, where they had been 958x1725, 1067x1317 and
    /// 1067x1499. Identical numbers across different screens are the tell. One wrong
    /// number would have looked like a layout opinion.
    ///
    /// 🔴 AND IT IS THE MOMENT THE WINDOW IS SHRUNK INTO THE WORK AREA - OBS-109. Until now it was
    /// only moved there at each growth (<see cref="FollowWhileGrowing"/>), because setting a size
    /// ends sizing to content. Here the size is final and nobody but the program has placed the
    /// window yet, so this is the last moment a move or a shrink is a correction rather than a
    /// fight with the person. After it the place and the size are theirs.
    /// </remarks>
    private static void HandOver(Window window)
    {
        window.SizeChanged -= FollowWhileGrowing;
        window.Width = window.ActualWidth;
        window.Height = window.ActualHeight;
        window.SizeToContent = AfterFirstLayout;
        ScreenWorkArea.KeepInside(window);
    }
}
