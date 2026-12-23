using System.Windows;
using System.Windows.Input;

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

    /// <summary>Reads off the interface thread, one read at a time - W18, R11.</summary>
    private readonly ScenarioReading _reading = new();

    /// <summary>What the last finished read said, for the status line between reads.</summary>
    private string _statusKey = UiStrings.NothingLoadedYet;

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

        PathRow.FilePath = scenarioPath;

        // Never blank on arrival. A screen showing an empty status area reads as one
        // that failed quietly, which is the shape inviolable rule 1 exists to prevent.
        Refresh();

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            // The plan arrives after the window opens, and the window takes its size from
            // it rather than from the status line standing in for it - OBS-98.
            WindowSizing.WaitForContent(this);
            Dispatcher.ReportFailureOf(ReadScenarioAsync(scenarioPath));
        }
    }

    private async void OnPathSettled(object sender, RoutedEventArgs e) =>
        await ReadScenarioAsync(PathRow.FilePath).ConfigureAwait(true);

    /// <summary>Reads the scenario off this thread and shows it when it arrives.</summary>
    /// <remarks>
    /// The plan of the previous file stays on screen until the answer comes, under a status
    /// line saying the read is under way. Taking it down first would make every local read,
    /// which takes milliseconds, blink the plan away and back.
    ///
    /// Every read that ends settles the window's size, whatever it answered. A read that failed
    /// still has a sentence to show, and a window left waiting would refuse every size but its
    /// content's for as long as it stays open.
    ///
    /// The field stays open while the file is read - SettledRead says why, and what happens to
    /// an answer the field has moved on from.
    /// </remarks>
    private async Task ReadScenarioAsync(string? path)
    {
        IInputElement? focused = FocusReturn.Take(this);
        Task<DeviceScreenOutcome?> pending = _reading.ReadAsync(path);
        Refresh();

        DeviceScreenOutcome? outcome = null;

        try
        {
            outcome = await pending.ConfigureAwait(true);

            if (outcome is not null && SettledRead.StillNamed(path, PathRow.FilePath))
            {
                _statusKey = outcome.StatusKey;
                Plan.Show(outcome.Properties);
            }

            Refresh();
            FocusReturn.GiveBack(focused, this);
        }
        finally
        {
            WindowSizing.ContentSettled(this);
        }

        if (SettledRead.ReadAgain(outcome is not null, path, PathRow.FilePath))
        {
            await ReadScenarioAsync(PathRow.FilePath).ConfigureAwait(true);
        }
    }

    /// <summary>Makes the status line and the pointer say what the read says.</summary>
    private void Refresh()
    {
        Status.Text = Text(_reading.StatusKey(_statusKey));
        Cursor = _reading.IsReading ? Cursors.Wait : null;
    }

    /// <summary>A read still under way has no screen left to answer on.</summary>
    protected override void OnClosed(EventArgs e)
    {
        _reading.Abandon();
        base.OnClosed(e);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
