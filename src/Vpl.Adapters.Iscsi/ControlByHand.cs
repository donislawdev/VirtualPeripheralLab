using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Takes the requests of a manual session, and refuses those about a device this executor does not hold.</summary>
/// <param name="current">The device of the latest attempt, asked for each time because every attempt has its own.</param>
[SupportedOSPlatform("windows")]
internal sealed class ControlByHand(Func<IscsiDevice> current) : IManualControl
{
    /// <inheritdoc/>
    public ControlReading Read(DeviceId target)
    {
        IscsiDevice device = current();
        return HeldBy(device, target) is { } held ? ManualControl.Read(device, held) : ControlReading.Healthy;
    }

    /// <inheritdoc/>
    public ControlOutcome SwitchOn(DeviceId target, FaultScheduleEntry fault) =>
        Changed(target, (device, held) => ManualControl.SwitchOn(device, held, fault));

    /// <inheritdoc/>
    public ControlOutcome CallOff(DeviceId target) => Changed(target, ManualControl.CallOff);

    /// <inheritdoc/>
    public ControlOutcome MakeHealthy(DeviceId target) => Changed(target, ManualControl.MakeHealthy);

    /// <inheritdoc/>
    public IReadOnlyList<string>? GoneFrom(DeviceId target, IReadOnlyList<string> files)
    {
        IscsiDevice device = current();
        return HeldBy(device, target) is not null && device.Volume is { } volume ? VolumeFiles.GoneFrom(volume, files) : null;
    }

    private ControlOutcome Changed(DeviceId target, Func<IscsiDevice, VplScsiTarget, ControlOutcome> change)
    {
        IscsiDevice device = current();
        return HeldBy(device, target) is { } held
            ? change(device, held)
            : ControlOutcome.Failed(AdapterMessageKeys.NoDeviceToFault);
    }

    private static VplScsiTarget? HeldBy(IscsiDevice device, DeviceId target) =>
        string.Equals(target.Value, device.Serial, StringComparison.Ordinal) ? device.Target : null;
}
