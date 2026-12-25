using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Vpl.Gui.Views;

/// <summary>Shows a <see cref="ManualStatus"/> and says which of its buttons was pressed.</summary>
public partial class DeviceStatusCard : UserControl
{
    private readonly string _culture = App.Language;
    private ManualStatus? _shown;

    /// <summary>A card with its buttons named and nothing to say yet.</summary>
    public DeviceStatusCard()
    {
        InitializeComponent();
        CancelButton.Content = UiStrings.Render(ManualStrings.ActionCancelWaiting, _culture);
        ReleaseButton.Content = UiStrings.Render(ManualStrings.ActionRelease, _culture);
    }

    /// <summary>The device is to work properly again, or to be plugged back in.</summary>
    public event EventHandler? RepairRequested;

    /// <summary>The fault that waits is not to start.</summary>
    public event EventHandler? CancelRequested;

    /// <summary>The device is to go.</summary>
    public event EventHandler? ReleaseRequested;

    /// <summary>Shows how the device is.</summary>
    /// <param name="status">What to say.</param>
    /// <param name="trouble">Why the last request failed, a sentence a line, or nothing.</param>
    public void Show(ManualStatus status, IReadOnlyList<string> trouble)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(trouble);

        if (Trouble.ItemsSource is not IEnumerable<string> shown || !shown.SequenceEqual(trouble))
        {
            Trouble.ItemsSource = trouble;
        }

        // Told four times a second, and a screen reader would read the same words out every time.
        if (status == _shown)
        {
            return;
        }

        _shown = status;
        Mark.SetResourceReference(Shape.FillProperty, ColourOf(status.Tone));
        Headline.Text = status.Headline;
        Note.Text = status.Note;
        ShowOrHide(Drive, status.Drive);
        ShowOrHide(Waiting, status.Waiting);
        RepairButton.Content = UiStrings.Render(
            status.IsPulledOut ? ManualStrings.ActionPlugIn : ManualStrings.ActionRepair, _culture);
        RepairButton.SetResourceReference(StyleProperty, status.IsPulledOut ? "ButtonPrimary" : typeof(Button));
        RepairButton.IsEnabled = status.CanRepair;
        CancelButton.Visibility = status.Waiting is null ? Visibility.Collapsed : Visibility.Visible;
        ReleaseButton.IsEnabled = status.CanRelease;
    }

    private static string ColourOf(DeviceTone tone) => tone switch
    {
        DeviceTone.Healthy => "ActivityWorking",
        DeviceTone.Faulty => "VerdictFailed",
        _ => "ActivityChanging",
    };

    private static void ShowOrHide(TextBlock line, string? text)
    {
        line.Text = text ?? string.Empty;
        line.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnRepair(object sender, RoutedEventArgs e) => RepairRequested?.Invoke(this, EventArgs.Empty);

    private void OnCancel(object sender, RoutedEventArgs e) => CancelRequested?.Invoke(this, EventArgs.Empty);

    private void OnRelease(object sender, RoutedEventArgs e) => ReleaseRequested?.Invoke(this, EventArgs.Empty);
}
