using System.Windows;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>
/// The caption, path field and load button both device screens ask for a scenario with.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on screen
/// is a translation key. Both screens used the same two keys, so the control owns them -
/// the same arrangement DevicePlanView uses for its heading.
///
/// IT READS NOTHING. Loading belongs to the screen, which hands the path to
/// DeviceScreenModel, so this control only says that somebody asked. Going inert is the
/// ordinary IsEnabled of the control itself: WPF carries it down to the field and the
/// button, which is what the create screen needs while a device is being built.
/// </remarks>
public partial class ScenarioPathRow : UserControl
{
    private readonly string _culture = App.Language;

    public ScenarioPathRow()
    {
        InitializeComponent();
        Caption.Text = UiStrings.Render(UiStrings.ScenarioFileLabel, _culture);
        LoadAction.Content = UiStrings.Render(UiStrings.ActionLoad, _culture);
    }

    /// <summary>Raised when the person asks for the scenario in the field to be read.</summary>
    public event RoutedEventHandler? LoadRequested;

    /// <summary>The path as it stands in the field.</summary>
    public string ScenarioPath
    {
        get => PathInput.Text;
        set => PathInput.Text = value;
    }

    private void OnLoadClick(object sender, RoutedEventArgs e) => LoadRequested?.Invoke(this, e);
}
