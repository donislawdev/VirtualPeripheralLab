using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>The "virtual device" badge. It owns its text, so a screen only puts it down.</summary>
public partial class VirtualDeviceBadge : UserControl
{
    public VirtualDeviceBadge()
    {
        InitializeComponent();
        Label.Text = UiStrings.Render(UiStrings.VirtualDeviceBadge, App.Language);
    }
}
