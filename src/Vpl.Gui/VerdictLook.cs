using System.Windows;
using Vpl.Core.Verdicts;

namespace Vpl.Gui;

/// <summary>
/// Which verdict a piece of text speaks for, so its colour and mark come from one place.
/// </summary>
/// <remarks>
/// The four verdict colours and the four marks beside them were written out by hand on the
/// gallery, once per status. The run screen shows a verdict per rule and a headline for the
/// whole run, so the same mapping would have been written a second and a third time - and
/// three copies of "failed is this red with an x" is how one of them ends up saying
/// something else. The mapping now lives in two named text styles in the appearance
/// dictionary, and an element states only WHICH verdict it is.
///
/// An attached property rather than the Tag every element already has, because a Tag says
/// nothing about what it holds, and a style reading one would accept anything at all.
///
/// The default is NotApplicable because that is the enum's zero, and the zero is what an
/// element that was never told shows. Neutral grey with a dash is the honest picture of
/// "nobody said".
/// </remarks>
public static class VerdictLook
{
    /// <summary>The verdict this element shows.</summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.RegisterAttached(
            "Status", typeof(VerdictStatus), typeof(VerdictLook),
            new PropertyMetadata(VerdictStatus.NotApplicable));

    public static VerdictStatus GetStatus(DependencyObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return (VerdictStatus)target.GetValue(StatusProperty);
    }

    public static void SetStatus(DependencyObject target, VerdictStatus value)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.SetValue(StatusProperty, value);
    }
}
