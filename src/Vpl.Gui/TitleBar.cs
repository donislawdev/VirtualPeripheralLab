using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vpl.Gui;

/// <summary>
/// The bar above the window, which is the one surface no dictionary can style.
/// </summary>
/// <remarks>
/// WHY IT HAS TO BE ASKED FOR AT ALL. Merging the control library's dark dictionaries styles
/// everything INSIDE the window and says nothing about the frame, which belongs to the window
/// manager rather than to the application. Measured here on 2026-08-20 and 2026-08-21 by
/// sampling the pixel: before the merge the caption was 76,74,72, after it 243,243,243 - light
/// chrome over a dark window on a machine whose system theme is dark.
///
/// TRIED FIRST AND REJECTED WITH A MEASUREMENT. The library's own
/// ApplicationThemeManager.Apply changes the caption by nothing at all: with a theme in
/// OnStartup, with the window itself, and with both together. Three runs, pixel unchanged at
/// 243,243,243. Its ApplySystemTheme does darken the caption to 32,32,32 and charges twice for
/// it - the client area drops to 0,0,0, meaning our own named value is overwritten, and the
/// window title text disappears. That is a trade rather than a fix, and it loses the thing rule
/// 13 exists to protect.
///
/// The same two findings were reached independently in a neighbouring project of the same
/// owner, which is cited rather than relied on: two implementations by one hand prove a
/// consistent reading, never a correct one. The measurements above are ours.
///
/// NO NEW DEPENDENCY. The neighbouring solution calls this through a generated interop package
/// and an unsafe block. Neither is needed: dwmapi.dll ships with the system, the same way
/// virtdisk.dll does, and a plain declaration reaches it without adding anything that would
/// have to pass the licence sieve.
/// </remarks>
public static class TitleBar
{
    /// <summary>Ask the window manager for dark chrome. Windows 10 build 18985 and later.</summary>
    private const int UseImmersiveDarkMode = 20;

    /// <summary>Set the caption colour outright. Windows 11 only.</summary>
    private const int CaptionColour = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>
    /// Tells the window manager that this window's bar is a dark one, and which dark.
    /// </summary>
    /// <remarks>
    /// ONLY ONCE THE WINDOW HAS A HANDLE. The attribute is set against a handle, and a WPF
    /// window has none until its source is initialised - so the same call one step earlier is a
    /// call about a window that does not exist yet, and it fails in the quietest way there is,
    /// by succeeding.
    ///
    /// EVERY FAILURE IS DELIBERATELY IGNORED. A pale title bar is a blemish. Taking the window
    /// down over one would be a far worse answer than the blemish, and this runs on machines
    /// whose build we do not choose.
    ///
    /// THE DARK FLAG ALONE IS NOT ENOUGH, and that is measured rather than assumed. It moves the
    /// caption off the light default and stops short of the window's own colour, so the window
    /// still reads as two programs stacked. The colour has to be stated as well.
    /// </remarks>
    public static void Darken(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int dark = 1;
        _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int));

        // THE COLOUR COMES FROM THE WINDOW'S OWN BACKGROUND rather than from a number here, and
        // that is the closed scale reaching the one surface it otherwise could not. The frame
        // cannot be styled, but it can be handed the brush the dictionary already chose. A
        // literal here would be a second copy of the background, and the two would drift the
        // first time anybody touched the theme.
        if (window.Background is SolidColorBrush brush)
        {
            int colour = ToColorRef(brush.Color);
            _ = DwmSetWindowAttribute(handle, CaptionColour, ref colour, sizeof(int));
        }
    }

    /// <summary>
    /// Packs a colour the way the window manager wants it, which is not the way everything else
    /// in this product wants it.
    /// </summary>
    /// <remarks>
    /// COLORREF is 0x00BBGGRR - blue high, red low - the opposite order from every other colour
    /// here. Getting it backwards produces a PLAUSIBLE WRONG COLOUR rather than an error, which
    /// is why this is a named function with a test rather than one expression inline. The test
    /// uses three different bytes on purpose: a grey would pass whichever way round it went.
    /// </remarks>
    public static int ToColorRef(Color colour) =>
        colour.R | (colour.G << 8) | (colour.B << 16);
}
