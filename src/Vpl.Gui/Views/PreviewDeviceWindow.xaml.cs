using System.Windows;

namespace Vpl.Gui.Views;

/// <summary>
/// The screen half of "device preview". Reads a scenario, shows the device, creates
/// nothing.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on
/// screen is a translation key and a view cannot hold one.
///
/// The window holds no reading logic and no plan layout. Everything between a path and
/// a plan lives in DeviceScreenModel and DevicePlanView, both shared with the create
/// screen, so the two surfaces cannot reach different conclusions about one file.
/// </remarks>
public partial class PreviewDeviceWindow : Window
{
    private readonly string _culture = App.Language;

    /// <summary>Dark chrome, asked for as soon as the window manager can hear it.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public PreviewDeviceWindow()
        : this(string.Empty)
    {
    }

    /// <summary>
    /// Opens with a path already filled in, which is how this surface is reached with a
    /// scenario in hand rather than typed from nothing.
    /// </summary>
    public PreviewDeviceWindow(string scenarioPath)
    {
        InitializeComponent();

        // The title names THIS screen - see UiStrings.WindowTitleFor for why that is a
        // repair rather than a nicety. This is the screen a run once photographed the
        // gallery instead of, and reported success.
        Title = UiStrings.WindowTitleFor(UiStrings.PreviewHeading, _culture);
        Heading.Text = Text(UiStrings.PreviewHeading);
        Explanation.Text = Text(UiStrings.PreviewExplanation);
        ScenarioLabel.Text = Text(UiStrings.ScenarioFileLabel);
        LoadButton.Content = Text(UiStrings.ActionLoad);

        ScenarioPath.Text = scenarioPath;

        // Never blank on arrival. A screen showing an empty status area reads as one
        // that failed quietly, which is the shape inviolable rule 1 exists to prevent.
        Status.Text = Text(UiStrings.NothingLoadedYet);

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            Show(DeviceScreenModel.Read(scenarioPath));
        }
    }

    private void OnLoad(object sender, RoutedEventArgs e) =>
        Show(DeviceScreenModel.Read(ScenarioPath.Text));

    private void Show(DeviceScreenOutcome outcome)
    {
        Status.Text = Text(outcome.StatusKey);
        Plan.Show(outcome.Properties);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
