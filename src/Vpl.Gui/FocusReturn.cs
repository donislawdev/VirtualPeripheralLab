using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Vpl.Gui;

/// <summary>
/// Gives keyboard focus back to the control that had it before a wait put it out of reach.
/// </summary>
/// <remarks>
/// 🔴 MEASURED IN W12, REPAIRED IN W18 (lesson C4). A button disabled for the length of a
/// wait loses keyboard focus, and nothing gave it back afterwards - so the next Space press
/// went nowhere and the screen looked exactly as it would after a press that worked. R11 made
/// the same happen on every load, because the path row goes inert while the file is read.
///
/// 🔴 WPF DOES NOT HAND IT TO NOBODY - measured on the live screen 2026-11-03, OBS-97. It moves
/// focus up the tree to the nearest ancestor that can take it, which in these windows is the
/// window's own scroller. The first version of this class counted only "nobody" and the window
/// as a void, read the scroller as somebody's choice, and so gave nothing back on any load.
///
/// TAKEN BEFORE THE WAIT, NOT WATCHED FOR. The window knows the moment it is about to put its
/// inputs out of reach, so it asks then. Catching the loss as it happens would depend on the
/// order in which WPF raises the change of IsEnabled and moves focus, which is not ours.
///
/// GIVEN BACK ONLY INTO A VOID. When something else holds focus by the time the wait ends -
/// the person clicked into another field, or another window - this leaves it there. Taking it
/// back would be this tool deciding where somebody's keyboard goes. What counts as a void is
/// <see cref="IsLeftWithNobody"/>.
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
        if (!IsLeftWithNobody(current, control))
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

    /// <summary>
    /// Whether focus resting where it is now was left there by WPF rather than chosen by a person.
    /// </summary>
    /// <param name="holder">What holds focus now, or null.</param>
    /// <param name="control">The control that held it before the wait.</param>
    /// <remarks>
    /// Nobody, the control itself, or one of the control's visual ancestors - the window being the
    /// outermost of them. An ancestor is where WPF puts focus that a disabled control had to give
    /// up, walking the same visual parents this walks (OBS-97). A person can put it there too, by
    /// clicking the empty part of a window, and that is not a place anybody types into, so giving
    /// the control back costs nothing.
    ///
    /// ⚠️ SOMETHING THAT IS NOT A VISUAL - a hyperlink inside a line of text - is somebody's choice.
    /// It has no visual parents to compare, and asking would throw.
    ///
    /// No window and no keyboard here, so it can be decided on a tree that is never shown.
    /// </remarks>
    public static bool IsLeftWithNobody(IInputElement? holder, UIElement control)
    {
        ArgumentNullException.ThrowIfNull(control);

        return holder is null
            || ReferenceEquals(holder, control)
            || (holder is Visual ancestor && control.IsDescendantOf(ancestor));
    }
}
