using System.Windows;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>The offer to start the window again as administrator, with Windows' answer under it.</summary>
/// <remarks>
/// The card says and shows. The window decides when it stands and does the restart - the press
/// arrives as <see cref="RestartRequested"/>. <see cref="AnswerText"/> is settable so that the
/// gallery can show each answer standing still.
/// </remarks>
public partial class ElevationOffer : UserControl
{
    private readonly string _culture = App.Language;

    public ElevationOffer()
    {
        InitializeComponent();

        ExplanationKey = UiStrings.ElevationOffer;
        RestartButton.Content = UiStrings.Render(UiStrings.ActionRestartAsAdministrator, _culture);
    }

    /// <summary>Raised when the person presses the button.</summary>
    public event EventHandler? RestartRequested;

    /// <summary>Why the rights are needed, in the words of the screen that offers the restart.</summary>
    public string ExplanationKey
    {
        get;
        set
        {
            field = value;
            Explanation.Text = UiStrings.Render(value, _culture);
        }
    } = string.Empty;

    /// <summary>Whether the button can be pressed - not while a run is going.</summary>
    public bool CanRestart
    {
        get => RestartButton.IsEnabled;
        set => RestartButton.IsEnabled = value;
    }

    /// <summary>What Windows answered, already in words, or null when there is nothing to say.</summary>
    public string? AnswerText
    {
        get => Answer.Visibility == Visibility.Visible ? Answer.Text : null;
        set
        {
            Answer.Text = value ?? string.Empty;
            Answer.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void OnRestart(object sender, RoutedEventArgs e) => RestartRequested?.Invoke(this, EventArgs.Empty);
}
