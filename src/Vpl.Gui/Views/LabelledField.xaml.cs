using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>One field of a form, showing the <see cref="SettingField"/> it was given as its data.</summary>
public partial class LabelledField : UserControl
{
    /// <summary>A field without data yet.</summary>
    public LabelledField() => InitializeComponent();
}
