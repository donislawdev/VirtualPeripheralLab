using System.Windows;
using Vpl.Gui.Views;

namespace Vpl.Gui;

/// <summary>The screens a person can go between.</summary>
public enum ToolScreen
{
    /// <summary>A scenario runs by itself and gives a verdict.</summary>
    RunScenario,

    /// <summary>The person switches the faults on and off.</summary>
    FaultsByHand,
}

/// <summary>Goes from one screen to the other, in the same place on the desktop.</summary>
/// <remarks>
/// The screen that is left is hidden and not closed, so whoever comes back finds everything they typed. The one
/// that is shown is the main window, and closing it ends the program together with the hidden one. Neither can be
/// left while it holds a device: its switch is off then.
/// </remarks>
public static class ScreenNavigator
{
    private static readonly Dictionary<ToolScreen, Window> Opened = [];

    /// <summary>Shows the first screen of the program.</summary>
    /// <param name="screen">Which one it is.</param>
    /// <param name="window">The window.</param>
    public static void Begin(ToolScreen screen, Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        Opened[screen] = window;
        System.Windows.Application.Current.MainWindow = window;
        window.Show();
    }

    /// <summary>Shows a screen in place of the one in sight.</summary>
    /// <param name="screen">Where to go.</param>
    /// <param name="from">The window in sight.</param>
    public static void GoTo(ToolScreen screen, Window from)
    {
        ArgumentNullException.ThrowIfNull(from);

        if (!Opened.TryGetValue(screen, out Window? next))
        {
            next = screen == ToolScreen.FaultsByHand
                ? new ManualSessionWindow(ManualDeviceChoice.Usual, string.Empty, null)
                : new RunScenarioWindow(string.Empty);
            next.WindowStartupLocation = WindowStartupLocation.Manual;
        }

        next.Left = from.Left;
        next.Top = from.Top;
        Begin(screen, next);
        _ = next.Activate();
        from.Hide();
    }
}
