using System.Windows;

namespace Vpl.Gui;

/// <summary>
/// Where a window has to stand so that all of it is inside the work area - the screen less the
/// taskbar - OBS-109.
/// </summary>
/// <remarks>
/// 🔴 WHY THIS EXISTS. Measured 2026-11-30 on a 1024x768 screen with a 48 pixel taskbar: the run
/// window stood at 52,52 and was 736 pixels tall, so its bottom 61 pixels lay under the taskbar,
/// and the consent window stood at 0,161 with 170 pixels under it - both of its buttons among
/// them. The window's maximum kept it no taller than a maximised window, which is taller than the
/// work area by its frame, and nothing kept it where it could be seen: Windows picks where a new
/// window stands, and the consent window is centred on its owner.
///
/// ⚠️ IT MOVES A WINDOW AS LITTLE AS IT CAN. A window that already fits stays exactly where it
/// stands, and one that does not is moved only as far as it overhangs. Centring it instead would
/// throw away the place Windows chose, including the monitor the person started it from.
///
/// 🔴 WHEN THE SMALLEST THE WINDOW MAY BE IS STILL BIGGER THAN THE WORK AREA, THE TOP LEFT CORNER
/// WINS. The window keeps its minimum - below it the content clips at the right edge, where
/// nothing scrolls sideways - and stands at the work area's top left corner, so the title bar,
/// the one thing a person needs to move it, is always on the screen.
///
/// It touches no window and no screen, so the rule is tested as a table rather than on a shown
/// window. <see cref="ScreenWorkArea"/> reads the real rectangles and applies the answer.
/// </remarks>
public static class WorkAreaFit
{
    /// <summary>
    /// The rectangle the window should have, in the same units as the two it was given.
    /// </summary>
    /// <param name="window">Where the window stands now and how big it is.</param>
    /// <param name="workArea">The work area of the monitor the window stands on.</param>
    /// <param name="minimum">The smallest the window may be.</param>
    /// <returns>
    /// The window unchanged when it fits, or when either rectangle is empty and there is nothing
    /// to fit it into.
    /// </returns>
    public static Rect Within(Rect window, Rect workArea, Size minimum)
    {
        if (window.IsEmpty || workArea.IsEmpty || workArea.Width <= 0 || workArea.Height <= 0)
        {
            return window;
        }

        double width = Math.Max(minimum.Width, Math.Min(window.Width, workArea.Width));
        double height = Math.Max(minimum.Height, Math.Min(window.Height, workArea.Height));

        // Min first and Max last, so that a window wider than the work area - only possible
        // through its minimum - lands on the work area's left edge instead of past it.
        double left = Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - width));
        double top = Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - height));

        return new Rect(left, top, width, height);
    }
}
