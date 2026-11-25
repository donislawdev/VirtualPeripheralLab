using System.Windows;
using System.Windows.Media;

namespace Vpl.Gui;

/// <summary>
/// The brushes a button wears while it is hovered and while it is pressed.
/// </summary>
/// <remarks>
/// 🔴 WHY THESE ARE PROPERTIES AND NOT VALUES INSIDE THE TEMPLATE. The button template in
/// the appearance dictionary answers hover and press with triggers of its own, and a Setter
/// in a style cannot outrank a trigger inside the template it is handed to - the same
/// precedence that turned a disabled button white on 2026-08-18. With the state brushes
/// written into the template, a second kind of button would need a second template, and two
/// copies of one template drift apart.
///
/// So the template asks these properties what to paint, and a variant only changes the
/// values. The primary button is the first variant: its fill is the accent, so the hover
/// border the ordinary button uses would be invisible on it and the pressed background
/// would put dark text on a dark surface. One template, two sets of values, both in the
/// dictionary.
///
/// The defaults are null on purpose. The type keyed style sets every one of them, so a
/// button that somehow escapes the style shows the template's own fallback rather than a
/// colour chosen here, where the literal guard cannot see it.
/// </remarks>
public static class ButtonLook
{
    /// <summary>The fill while the pointer is over the button.</summary>
    public static readonly DependencyProperty HoverBackgroundProperty =
        DependencyProperty.RegisterAttached(
            "HoverBackground", typeof(Brush), typeof(ButtonLook), new PropertyMetadata(null));

    /// <summary>The outline while the pointer is over the button.</summary>
    public static readonly DependencyProperty HoverBorderBrushProperty =
        DependencyProperty.RegisterAttached(
            "HoverBorderBrush", typeof(Brush), typeof(ButtonLook), new PropertyMetadata(null));

    /// <summary>The fill while the button is held down.</summary>
    public static readonly DependencyProperty PressedBackgroundProperty =
        DependencyProperty.RegisterAttached(
            "PressedBackground", typeof(Brush), typeof(ButtonLook), new PropertyMetadata(null));

    public static Brush? GetHoverBackground(DependencyObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (Brush?)target.GetValue(HoverBackgroundProperty);
    }

    public static void SetHoverBackground(DependencyObject target, Brush? value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(HoverBackgroundProperty, value);
    }

    public static Brush? GetHoverBorderBrush(DependencyObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (Brush?)target.GetValue(HoverBorderBrushProperty);
    }

    public static void SetHoverBorderBrush(DependencyObject target, Brush? value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(HoverBorderBrushProperty, value);
    }

    public static Brush? GetPressedBackground(DependencyObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (Brush?)target.GetValue(PressedBackgroundProperty);
    }

    public static void SetPressedBackground(DependencyObject target, Brush? value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(PressedBackgroundProperty, value);
    }
}
