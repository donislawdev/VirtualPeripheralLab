using System.Windows;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;

namespace Vpl.Gui.Views;

/// <summary>
/// The screen half of "device create". Reads a scenario and builds the device it
/// describes.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, and the reading logic and
/// plan layout are shared with the preview screen so the two cannot disagree about one
/// file.
///
/// THIS WINDOW OWNS A DEVICE while it is open, which the preview screen never does.
/// That is the whole difference between the two and it is the reason for the release
/// on close below: a window that goes away while its device stays attached leaves the
/// user with a disk nothing will tidy up, and says nothing about it. Inviolable rule 1
/// covers what a run leaves behind as much as what it returns.
/// </remarks>
public partial class CreateDeviceWindow : Window
{
    private readonly string _culture = App.Language;

    /// <summary>
    /// The executor, alive for as long as the window is.
    /// </summary>
    /// <remarks>
    /// Created lazily rather than in the constructor. Opening this screen is not the
    /// same as asking for a device, and constructing an executor before anybody has
    /// pressed anything would start doing work at the moment somebody merely looked.
    /// </remarks>
    private IscsiDeviceExecutor? _executor;

    /// <summary>The device this window made, while it still holds it.</summary>
    private DeviceId? _created;

    /// <summary>The device the loaded scenario describes, or null when there is not one.</summary>
    private DeviceProperties? _device;

    /// <summary>Dark chrome, asked for as soon as the window manager can hear it.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public CreateDeviceWindow()
        : this(string.Empty)
    {
    }

    /// <summary>Opens with a path already filled in.</summary>
    public CreateDeviceWindow(string scenarioPath)
    {
        InitializeComponent();

        Title = Text(UiStrings.WindowTitle);
        VirtualBadge.Text = Text(UiStrings.VirtualDeviceBadge);
        Heading.Text = Text(UiStrings.CreateHeading);
        Explanation.Text = Text(UiStrings.CreateExplanation);
        ScenarioLabel.Text = Text(UiStrings.ScenarioFileLabel);
        LoadButton.Content = Text(UiStrings.ActionLoad);
        CreateButton.Content = Text(UiStrings.ActionCreate);

        ScenarioPath.Text = scenarioPath;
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

        _device = outcome.Properties;

        // Enabled only when the core says every property a device needs is stated. The
        // same list the command refuses over, read from the same record, so the button
        // and the command cannot come to different conclusions.
        CreateButton.IsEnabled = _device is not null && _device.MissingForCreation.Count == 0;

        // A result from an earlier attempt is cleared rather than left standing beside a
        // newly loaded scenario, where it would read as belonging to it.
        CreateResult.Visibility = Visibility.Collapsed;
        CreateResult.Text = string.Empty;
        LeftoverMessages.ItemsSource = null;
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_device is not { } device)
        {
            return;
        }

        _executor ??= new IscsiDeviceExecutor();
        CreateOutcome created = _executor.Create(device);

        // Everything the executor could not tidy up, said out loud. These arrive whether
        // the attempt succeeded or not, so they are shown before the verdict rather than
        // only on the unhappy path.
        LeftoverMessages.ItemsSource = created.LeftoverMessageKeys.Select(Text).ToList();

        var lines = new List<string>();
        if (created.Succeeded)
        {
            _created = created.Device;
            lines.Add(Text(UiStrings.CreateSucceeded));

            // What was really made, rather than what was asked for. The two can differ
            // even on a success, because FAT12 and FAT16 share one name in the
            // formatting API and the width follows the volume size.
            if (device.FileSystem is not null && _executor.CreatedFileSystem is { } made)
            {
                lines.Add(made);
            }
        }
        else
        {
            lines.Add(Text(UiStrings.CreateFailed));
            if (created.MessageKey is { } key)
            {
                lines.Add(Text(key));
            }
        }

        CreateResult.Text = string.Join(Environment.NewLine, lines);
        CreateResult.Visibility = Visibility.Visible;

        // One device at a time. A second press would otherwise replace the field holding
        // the first one, and the first would stay attached with nothing left pointing at
        // it to release it.
        CreateButton.IsEnabled = false;
    }

    /// <summary>
    /// Releases whatever this window still holds, and says what it could not release.
    /// </summary>
    /// <remarks>
    /// The residue is reported to the diagnostic channel rather than to the screen,
    /// because by this point the screen is going away. A message written to a closing
    /// window is the silence inviolable rule 1 forbids, dressed up as an attempt.
    /// </remarks>
    protected override void OnClosed(EventArgs e)
    {
        if (_executor is { } executor)
        {
            if (_created is { } device)
            {
                ReleaseOutcome released = executor.Release(device);

                foreach (string key in released.ResidueMessageKeys)
                {
                    Console.Error.WriteLine(Text(key));
                }

                if (!released.Succeeded && released.MessageKey is { } failure)
                {
                    Console.Error.WriteLine(Text(failure));
                }

                _created = null;
            }

            executor.Dispose();
            _executor = null;
        }

        base.OnClosed(e);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
