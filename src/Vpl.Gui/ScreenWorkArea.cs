using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vpl.Gui;

/// <summary>
/// Moves a window into the work area of the monitor it stands on - OBS-109. Where exactly is
/// decided by <see cref="WorkAreaFit"/>, which this only feeds and obeys.
/// </summary>
/// <remarks>
/// 🔴 THE MONITOR THE WINDOW STANDS ON, NOT THE PRIMARY ONE. The window style bounds the size by
/// the primary screen because a style can say nothing else, and a window on a smaller second
/// monitor would still hang off it. MonitorFromWindow names the monitor that holds most of the
/// window, and GetMonitorInfo gives that monitor's work area (Win32 documentation, read
/// 2026-11-30: rcWork, in virtual screen coordinates, negative for a monitor left of or above the
/// primary one).
///
/// ⚠️ BOTH RECTANGLES ARE READ IN SCREEN PIXELS AND TURNED INTO WINDOW UNITS BY THE SAME MATRIX,
/// the one WPF uses for this window's own pixels. Mixing a rectangle in pixels with one in units
/// would be right at 100 percent scaling and wrong at every other.
///
/// ⚠️ THE WINDOW'S RECTANGLE INCLUDES ITS INVISIBLE RESIZE BORDER, so a window moved to the
/// bottom of the work area stands that border's width above the taskbar - measured 2026-11-30 at
/// 100 percent scaling: 7 pixels at the left, right and bottom, none at the top. Fitting the
/// visible frame instead would need a second question to the window manager for a gap nobody
/// notices.
///
/// EVERY FAILURE LEAVES THE WINDOW WHERE IT IS, the place Windows chose for it - a window that
/// cannot be moved is a blemish, and taking the screen down over it would be the worse answer. The same choice as <see cref="TitleBar"/>, for the same reason.
/// </remarks>
public static class ScreenWorkArea
{
    /// <summary>MONITOR_DEFAULTTONEAREST - a window off every monitor still gets the nearest one.</summary>
    private const uint NearestMonitor = 2;

    /// <summary>
    /// Moves the window, and shrinks it if it must, so that all of it is inside the work area.
    /// </summary>
    /// <remarks>
    /// ONLY A WINDOW THAT IS SHOWN AND IN ITS NORMAL STATE. Without a handle there is no place to
    /// read, and a maximised or minimised window has a place that belongs to the window manager.
    /// </remarks>
    public static void KeepInside(Window window) => Fit(window, resize: true);

    /// <summary>
    /// Moves the window to where <see cref="KeepInside"/> would put it, and leaves its size alone.
    /// For a window still sizing itself to its content.
    /// </summary>
    /// <remarks>
    /// 🔴 WHY A SECOND, SMALLER ANSWER EXISTS - measured 2026-11-30 on the guest: the run window
    /// grew to its content 172 pixels under the taskbar and stood there 320 milliseconds before the
    /// size was handed over and the window moved, a jump anybody would see. Moving it at each
    /// growth puts it in place before the screen shows it anywhere else. The size cannot follow:
    /// setting Width or Height switches sizing to content off on the spot, so it waits for the
    /// hand over, and until then a window can only overhang by the frame a maximised window has
    /// over the work area.
    /// </remarks>
    public static void MoveInside(Window window) => Fit(window, resize: false);

    private static void Fit(Window window, bool resize)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (window.WindowState != WindowState.Normal)
        {
            return;
        }

        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target)
        {
            return;
        }

        IntPtr monitor = MonitorFromWindow(handle, NearestMonitor);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info) || !GetWindowRect(handle, out Bounds bounds))
        {
            return;
        }

        Matrix toUnits = target.TransformFromDevice;
        Rect current = Rect.Transform(bounds.ToRect(), toUnits);
        Rect workArea = Rect.Transform(info.Work.ToRect(), toUnits);
        Rect fitted = WorkAreaFit.Within(current, workArea, new Size(window.MinWidth, window.MinHeight));

        if (fitted.Location != current.Location)
        {
            window.Left = fitted.Left;
            window.Top = fitted.Top;
        }

        if (resize && fitted.Size != current.Size)
        {
            window.Width = fitted.Width;
            window.Height = fitted.Height;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly Rect ToRect() => new(this.Left, this.Top, Math.Max(0, this.Right - this.Left), Math.Max(0, this.Bottom - this.Top));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Bounds Monitor;
        public Bounds Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
}
