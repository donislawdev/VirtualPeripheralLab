using System.Windows;
using System.Windows.Controls;
using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Gui.Views;

/// <summary>Shows a <see cref="ManualFaultForm"/> and hands over the fault it makes.</summary>
public partial class FaultForm : UserControl
{
    private readonly string _culture = App.Language;
    private readonly ManualFaultForm _form;
    private DeviceProperties _device = SessionDevice.Usual;

    /// <summary>A form for the usual device, until <see cref="Device"/> names another.</summary>
    public FaultForm()
    {
        _form = new ManualFaultForm(_culture);
        InitializeComponent();
        Fault.Offer(
            Text(ManualStrings.FaultLabel),
            [.. FaultNames.All.Select(name => new Choice(name, name, Text(ManualStrings.EffectOf(name))))],
            _form.Fault,
            "fault");
        Start.Offer(
            Text(ManualStrings.StartLabel),
            [
                new Choice(FaultStart.Now, Text(ManualStrings.StartNow), Text(ManualStrings.StartNowNote)),
                new Choice(FaultStart.InSeconds, Text(ManualStrings.StartInSeconds), Text(ManualStrings.StartInSecondsNote)),
                new Choice(FaultStart.AfterBytes, Text(ManualStrings.StartAfterBytes), Text(ManualStrings.StartAfterBytesNote)),
            ],
            _form.Start,
            "faultStart");
        SwitchOnButton.Content = Text(ManualStrings.ActionSwitchOn);
        Note.Text = Text(ManualStrings.OneAtATime);
        ShowFields();
    }

    /// <summary>A fault was put together and the button pressed.</summary>
    public event EventHandler<FaultChosenEventArgs>? SwitchOnRequested;

    /// <summary>The device the fault is for. Its size limits how much space can stay free.</summary>
    public DeviceProperties Device
    {
        get => _device;
        set
        {
            _device = value;
            ShowFields();
        }
    }

    /// <summary>Whether a fault can be asked for now.</summary>
    public bool CanSwitchOn
    {
        get => SwitchOnButton.IsEnabled;
        set => SwitchOnButton.IsEnabled = value;
    }

    /// <summary>Whether the device is away, which is why nothing can be asked for.</summary>
    public bool DeviceIsOut
    {
        get;
        set
        {
            field = value;
            Note.Text = Text(value ? ManualStrings.WhilePulledOut : ManualStrings.OneAtATime);
        }
    }

    /// <summary>Says what is wrong with the form, or takes the sentence away.</summary>
    /// <param name="sentence">The sentence, or null.</param>
    public void Refuse(string? sentence) => Refusal.Text = sentence ?? string.Empty;

    private void OnFaultChosen(object? sender, EventArgs e)
    {
        _form.Fault = (string)Fault.Value!;
        ShowFields();
    }

    private void OnStartChosen(object? sender, EventArgs e)
    {
        _form.Start = (FaultStart)Start.Value!;
        ShowFields();
    }

    private void OnSwitchOn(object sender, RoutedEventArgs e)
    {
        FaultByHandReading read = _form.Read(_device);

        if (read.Refusal is { } refusal)
        {
            Refuse(UiStrings.Render(refusal.MessageKey, _culture, [.. refusal.Arguments]));
            return;
        }

        Refuse(null);
        SwitchOnRequested?.Invoke(this, new FaultChosenEventArgs(read.Fault!));
    }

    private void ShowFields()
    {
        Settings.ItemsSource = _form.FieldsFor(_device);
        StartField.DataContext = _form.StartField;
        StartField.Visibility = _form.StartField is null ? Visibility.Collapsed : Visibility.Visible;
        Refuse(null);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}

/// <summary>The fault a person put together.</summary>
/// <param name="fault">The fault, with its settings and its moment.</param>
public sealed class FaultChosenEventArgs(FaultByHand fault) : EventArgs
{
    /// <summary>The fault, with its settings and its moment.</summary>
    public FaultByHand Fault { get; } = fault;
}
