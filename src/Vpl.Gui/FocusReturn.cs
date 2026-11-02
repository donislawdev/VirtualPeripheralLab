using System.Windows;
using System.Windows.Input;

namespace Vpl.Gui;

/// <summary>
/// Gives keyboard focus back to the control that had it before a wait put it out of reach.
/// </summary>
/// <remarks>
/// 🔴 MEASURED IN W12, REPAIRED IN W18 (lesson C4). A button disabled for the length of a
/// wait loses keyboard focus, WPF hands it to nobody, and nothing gives it back afterwards -
/// so the next Space press went nowhere and the screen looked exactly as it would after a
/// press that worked. R11 made the same happen on every load, because the path row goes inert
/// while the file is read.
///
/// TAKEN BEFORE THE WAIT, NOT WATCHED FOR. The window knows the moment it is about to put its
/// inputs out of reach, so it asks then. Catching the loss as it happens would depend on the
/// order in which WPF raises the change of IsEnabled and moves focus, which is not ours.
///
/// GIVEN BACK ONLY INTO A VOID. When something else holds focus by the time the wait ends -
/// the person clicked into another field, or another window - this leaves it there. Taking it
/// back would be this tool deciding where somebody's keyboard goes.
///
/// ⚠️ NEVER ACROSS WINDOWS. Only a control inside the window that asks is remembered, so a
/// screen opened from another one cannot pull focus back into its opener.
/// </remarks>
public static class FocusReturn
{
    /// <summary>The control inside this window that holds keyboard focus now, or null.</summary>
    public static IInputElement? Take(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        return Keyboard.FocusedElement is DependencyObject focused
            && !ReferenceEquals(focused, window)
            && ReferenceEquals(Window.GetWindow(focused), window)
                ? (IInputElement)focused
                : null;
    }

    /// <summary>Puts focus back on what <see cref="Take"/> found, when nothing else has it.</summary>
    /// <remarks>
    /// Keyboard focus only while the window is active, so a wait ending behind another
    /// application never activates this one. Otherwise the control becomes the window's logical
    /// focus, which WPF hands keyboard focus to when the window is next activated.
    /// </remarks>
    public static void GiveBack(IInputElement? taken, Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (taken is not UIElement control || !control.IsEnabled || !control.IsVisible || !control.Focusable)
        {
            return;
        }

        // Behind another application the keyboard belongs to nobody in this process, so what
        // the person last chose inside this window is its logical focus.
        IInputElement? current = window.IsActive ? Keyboard.FocusedElement : FocusManager.GetFocusedElement(window);
        bool nobodyHasIt = current is null || ReferenceEquals(current, window) || ReferenceEquals(current, control);
        if (!nobodyHasIt)
        {
            return;
        }

        if (window.IsActive)
        {
            control.Focus();
        }
        else
        {
            FocusManager.SetFocusedElement(window, control);
        }
    }
}
