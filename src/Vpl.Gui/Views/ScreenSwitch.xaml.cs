using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>Shows which screen this is and asks for the other one.</summary>
public partial class ScreenSwitch : UserControl
{
    private readonly string _culture = App.Language;
    private ToolScreen _current;

    /// <summary>A switch that stands on the first screen until <see cref="Current"/> says otherwise.</summary>
    public ScreenSwitch()
    {
        InitializeComponent();
        AutomationProperties.SetName(Screens, UiStrings.Render(ManualStrings.ScreenSwitch, _culture));
        Screens.ItemsSource = new[]
        {
            new Choice(ToolScreen.RunScenario, UiStrings.Render(UiStrings.RunHeading, _culture)),
            new Choice(ToolScreen.FaultsByHand, UiStrings.Render(ManualStrings.Heading, _culture)),
        };
        SelectCurrent();
    }

    /// <summary>The other screen was chosen.</summary>
    public event EventHandler<ScreenChosenEventArgs>? ScreenChosen;

    /// <summary>The screen this switch stands on.</summary>
    public ToolScreen Current
    {
        get => _current;
        set
        {
            _current = value;
            SelectCurrent();
        }
    }

    /// <summary>The key of the sentence that says why the other screen has to wait, or null when it does not.</summary>
    public string? HeldBecause
    {
        get;
        set
        {
            field = value;
            Screens.IsEnabled = value is null;
            Held.Text = value is null ? string.Empty : UiStrings.Render(value, _culture);
            Held.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Screens.SelectedItem is not Choice { Value: ToolScreen chosen } || chosen == _current)
        {
            return;
        }

        // This window keeps standing on its own screen. The other window has its own switch.
        SelectCurrent();
        ScreenChosen?.Invoke(this, new ScreenChosenEventArgs(chosen));
    }

    private void SelectCurrent() =>
        Screens.SelectedItem = Screens.Items.OfType<Choice>().First(choice => choice.Value is ToolScreen screen && screen == _current);
}

/// <summary>The screen a person chose.</summary>
/// <param name="screen">The screen.</param>
public sealed class ScreenChosenEventArgs(ToolScreen screen) : EventArgs
{
    /// <summary>The screen.</summary>
    public ToolScreen Screen { get; } = screen;
}
