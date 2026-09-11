using System.Windows;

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
/// HOW IT BEHAVES, IN ORDER: the window measures its content and sizes to it; the
/// dictionary's maximum keeps that below the screen's working area; this releases the
/// constraint once the first layout is done, so the size becomes an ordinary window size
/// that can be dragged, maximised and restored.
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

        if (change.NewValue is true)
        {
            window.Loaded += ReleaseTheSize;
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
    /// 1067x1499. Identical numbers across different screens are the tell; one wrong
    /// number would have looked like a layout opinion.
    ///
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

        window.Width = window.ActualWidth;
        window.Height = window.ActualHeight;
        window.SizeToContent = AfterFirstLayout;
    }
}
