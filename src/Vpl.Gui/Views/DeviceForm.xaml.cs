using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Vpl.Core.Devices;

namespace Vpl.Gui.Views;

/// <summary>The device a manual session is going to create, chosen by a person.</summary>
/// <remarks>
/// Whether a choice makes a device is worked out by <see cref="ManualDeviceChoice"/> and
/// <see cref="DeviceScreenModel"/>, which run without a window.
/// </remarks>
public partial class DeviceForm : UserControl
{
    private readonly string _culture = App.Language;
    private readonly ScenarioReading _reading = new();
    private readonly SettingField _name;
    private DeviceScreenOutcome? _scenario;
    private string? _scenarioRead;

    /// <summary>A form with the usual device chosen.</summary>
    public DeviceForm()
    {
        InitializeComponent();
        Kind.Offer(
            Text(ManualStrings.KindLabel),
            [
                new Choice(DeviceSort.UsbDrive, Text(ManualStrings.KindUsb), Text(ManualStrings.KindUsbNote)),
                new Choice(DeviceSort.FixedDisk, Text(ManualStrings.KindFixed), Text(ManualStrings.KindFixedNote)),
                new Choice(DeviceSort.FromScenario, Text(ManualStrings.KindFromScenario), Text(ManualStrings.KindFromScenarioNote)),
            ],
            ManualDeviceChoice.Usual.Sort,
            "deviceKind");
        Size.Offer(
            Text(ManualStrings.SizeLabel),
            [.. ManualDeviceChoice.Sizes.Select(size => new Choice(size, SizeText.Of(size, _culture), Text(ManualStrings.SizeNote)))],
            ManualDeviceChoice.Usual.SizeBytes,
            "deviceSize");
        FileSystem.Offer(
            Text(ManualStrings.FileSystemLabel),
            [.. ManualDeviceChoice.FileSystems.Select(name => new Choice(name, name))],
            ManualDeviceChoice.Usual.FileSystem,
            "deviceFileSystem");
        _name = new SettingField("driveName", Text(ManualStrings.NameLabel), Text(ManualStrings.NameNote))
        {
            Text = ManualDeviceChoice.Usual.Label,
        };
        _name.PropertyChanged += OnNameChanged;
        DriveName.DataContext = _name;
        Refresh();
    }

    /// <summary>Something that decides about the device changed, or a scenario was read.</summary>
    public event EventHandler? Changed;

    /// <summary>What is chosen, whether or not a device can be made of it.</summary>
    public ManualDeviceChoice Choice
    {
        get => new((DeviceSort)Kind.Value!, (long)Size.Value!, (string)FileSystem.Value!, _name.Text.Trim());
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            Kind.Value = value.Sort;
            Size.Value = value.SizeBytes;
            FileSystem.Value = value.FileSystem;
            _name.Text = value.Label;
        }
    }

    /// <summary>The scenario file whose device is wanted.</summary>
    public string ScenarioPath
    {
        get => ScenarioRow.FilePath;
        set
        {
            ScenarioRow.FilePath = value;
            Dispatcher.ReportFailureOf(ReadScenarioAsync());
        }
    }

    /// <summary>The device to create, or null while what is chosen does not make one.</summary>
    public DeviceProperties? Device
    {
        get
        {
            ManualDeviceChoice choice = Choice;

            if (choice.Sort != DeviceSort.FromScenario)
            {
                return choice.LabelProblem is null ? choice.ToDevice() : null;
            }

            return !_reading.IsReading && SettledRead.StillNamed(_scenarioRead, ScenarioRow.FilePath)
                && _scenario?.Properties is { MissingForCreation.Count: 0 } device
                    ? device
                    : null;
        }
    }

    /// <summary>The window is closing, so nobody waits for a file any more.</summary>
    public void Abandon() => _reading.Abandon();

    private void OnNameChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The problem is written by the refresh itself.
        if (e.PropertyName == nameof(SettingField.Text))
        {
            Refresh();
        }
    }

    private void OnKindChosen(object? sender, EventArgs e) => Refresh();

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void OnScenarioPathEdited(object sender, RoutedEventArgs e) => Refresh();

    private async void OnScenarioPathSettled(object sender, RoutedEventArgs e) =>
        await ReadScenarioAsync().ConfigureAwait(true);

    private async Task ReadScenarioAsync()
    {
        string path = ScenarioRow.FilePath;
        Task<DeviceScreenOutcome?> pending = _reading.ReadAsync(path);
        Refresh();
        DeviceScreenOutcome? outcome = await pending.ConfigureAwait(true);

        if (outcome is not null)
        {
            _scenario = outcome;
            _scenarioRead = path;
        }

        Refresh();

        if (SettledRead.ReadAgain(outcome is not null, path, ScenarioRow.FilePath))
        {
            await ReadScenarioAsync().ConfigureAwait(true);
        }
    }

    private void Refresh()
    {
        // The rows are filled one after another while the form is being made.
        if (Kind.Value is null || Size.Value is null || FileSystem.Value is null || _name is null)
        {
            return;
        }

        ManualDeviceChoice choice = Choice;
        bool fromScenario = choice.Sort == DeviceSort.FromScenario;
        OwnDevice.Visibility = fromScenario ? Visibility.Collapsed : Visibility.Visible;
        DeviceOfAScenario.Visibility = fromScenario ? Visibility.Visible : Visibility.Collapsed;
        _name.Problem = choice.LabelProblem is { } problem
            ? UiStrings.Render(problem.Key, _culture, problem.Arguments)
            : string.Empty;
        ScenarioStatus.Text = Text(_reading.StatusKey(_scenario?.StatusKey ?? UiStrings.NothingLoadedYet));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
