using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Gui;

/// <summary>When a fault chosen on the manual screen is to start.</summary>
public enum FaultStart
{
    /// <summary>The moment the button is pressed.</summary>
    Now,

    /// <summary>After a few seconds, so that the person can get back to the application they test.</summary>
    InSeconds,

    /// <summary>After more has been written to the device.</summary>
    AfterBytes,
}

/// <summary>The fault being put together on the manual screen, without the window around it.</summary>
/// <remarks>
/// What was typed for one fault stays when another is chosen and comes back with it, because a person who compares
/// two faults goes back and forth between them.
/// </remarks>
public sealed class ManualFaultForm
{
    private readonly string culture;
    private readonly Dictionary<string, SettingField> fields = new(StringComparer.Ordinal);

    /// <summary>A form with the first fault of the catalogue chosen, to start at once.</summary>
    /// <param name="culture">The language of the window.</param>
    public ManualFaultForm(string culture)
    {
        this.culture = culture;
        Seconds = new SettingField(FaultMoment.Seconds, FaultMoment.Seconds, UiStrings.Render(ManualStrings.SecondsHint, culture, FaultMoment.LargestSeconds)) { Text = "5" };
        Amount = new SettingField(FaultMoment.BytesWritten, FaultMoment.BytesWritten, UiStrings.Render(ManualStrings.AmountHint, culture)) { Text = "5 MB" };
    }

    /// <summary>The name of the chosen fault.</summary>
    public string Fault { get; set; } = FaultNames.All[0];

    /// <summary>When it is to start.</summary>
    public FaultStart Start { get; set; }

    /// <summary>How many seconds to wait.</summary>
    public SettingField Seconds { get; }

    /// <summary>How much more has to be written first.</summary>
    public SettingField Amount { get; }

    /// <summary>The field that belongs to the chosen moment, or null for one that needs none.</summary>
    public SettingField? StartField => Start switch
    {
        FaultStart.InSeconds => Seconds,
        FaultStart.AfterBytes => Amount,
        _ => null,
    };

    /// <summary>The fields of the chosen fault on this device.</summary>
    /// <param name="device">The device the fault is for.</param>
    public IReadOnlyList<SettingField> FieldsFor(DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return FaultNames.TryResolve(Fault, out FaultKind kind)
            ? [.. FaultSettings.Of(kind, device.SizeBytes).Select(FieldOf)]
            : [];
    }

    /// <summary>Reads the form through the one reader both surfaces and scenarios share.</summary>
    /// <param name="device">The device the fault is for.</param>
    public FaultByHandReading Read(DeviceProperties device) => FaultByHand.Read(
        Fault,
        [
            .. FieldsFor(device).Append(StartField).OfType<SettingField>()
                .Where(field => !string.IsNullOrWhiteSpace(field.Text) || field == StartField)
                .Select(field => KeyValuePair.Create(field.Id, field.Text.Trim())),
        ],
        device);

    private SettingField FieldOf(FaultSetting setting)
    {
        if (!fields.TryGetValue(setting.Name, out SettingField? field))
        {
            field = new SettingField(
                setting.Name,
                setting.Name,
                UiStrings.Render(ManualStrings.HintOf(setting.Name), culture, setting.Smallest, setting.Largest))
            {
                // A second is felt by every program and by the person waiting. The one setting that has to be
                // given begins with a value that works, so switching a fault on never starts with a refusal.
                Text = setting.Name == FaultSettings.DelayMs ? "1000" : string.Empty,
            };
            fields.Add(setting.Name, field);
        }

        return field;
    }
}
