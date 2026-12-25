namespace Vpl.Core.Devices;

/// <summary>What a manual session may do to its device: switch a fault on, call off one that waits, make it healthy - ADR-78.</summary>
/// <remarks>
/// Beside the device executor and not part of it. A run arms one schedule and never takes anything back, while a
/// session does nothing else, and a run must have no way to heal its device halfway through the evidence.
///
/// One caller at a time. The session carries requests out one after another, and the device underneath changes
/// only between them.
/// </remarks>
public interface IManualControl
{
    /// <summary>How the device is at this moment. Cheap enough to ask several times a second.</summary>
    /// <param name="target">The device.</param>
    ControlReading Read(DeviceId target);

    /// <summary>
    /// Switches a fault on, in the place of whatever waited before it. What acts now goes on acting until the new
    /// fault takes effect. Only a protected or a full medium is put right first, because nothing can be written
    /// to it and so nothing after it could ever begin.
    /// </summary>
    /// <param name="target">The device.</param>
    /// <param name="fault">
    /// The fault. Its threshold is counted from the making of the device, like every threshold, and one already
    /// passed means at once.
    /// </param>
    ControlOutcome SwitchOn(DeviceId target, FaultScheduleEntry fault);

    /// <summary>Calls off the fault that waits. What acts now goes on acting.</summary>
    /// <param name="target">The device.</param>
    ControlOutcome CallOff(DeviceId target);

    /// <summary>
    /// Takes back what the faults did: plugs the device in again, lets it be written to, gives the space back, and
    /// writes down what the device was holding. Bytes a fault lost or altered before that stay lost or altered.
    /// </summary>
    /// <param name="target">The device.</param>
    ControlOutcome MakeHealthy(DeviceId target);

    /// <summary>
    /// Which of these files Windows does not find on the device, or cannot open because the file system is damaged
    /// there. Nothing is said about what is in the others.
    /// </summary>
    /// <param name="target">The device.</param>
    /// <param name="files">The files, from the root of the device.</param>
    /// <returns>The ones that are gone, or null when nobody could look, because the device has no volume now.</returns>
    IReadOnlyList<string>? GoneFrom(DeviceId target, IReadOnlyList<string> files);
}

/// <summary>How a device under manual control is.</summary>
/// <param name="Acting">The fault that acts now, or none.</param>
/// <param name="Waiting">The fault that waits for its bytes, with the threshold it waits for.</param>
/// <param name="IsPulledOut">Whether the device is away. Only making it healthy can be asked for then.</param>
/// <param name="Problem">Why a fault that waited could not take effect when its moment came.</param>
public sealed record ControlReading(FaultKind Acting, FaultScheduleEntry? Waiting, bool IsPulledOut, string? Problem)
{
    /// <summary>A device with nothing wrong with it.</summary>
    public static ControlReading Healthy { get; } = new(FaultKind.None, null, IsPulledOut: false, null);
}

/// <summary>Whether a request was carried out.</summary>
/// <param name="Succeeded">Whether it was.</param>
/// <param name="MessageKey">Why not.</param>
public sealed record ControlOutcome(bool Succeeded, string? MessageKey)
{
    /// <summary>Carried out.</summary>
    public static ControlOutcome Success { get; } = new(true, null);

    /// <summary>Not carried out.</summary>
    /// <param name="messageKey">Why.</param>
    public static ControlOutcome Failed(string messageKey) => new(false, messageKey);
}

/// <summary>The same, for the devices this session made and no other - inviolable rule 17.</summary>
/// <param name="inner">What carries the requests out.</param>
/// <param name="currentRun">This session.</param>
/// <param name="claims">What it made.</param>
public sealed class GuardedManualControl(
    IManualControl inner, RunId currentRun, IReadOnlyCollection<DeviceClaim> claims) : IManualControl
{
    /// <inheritdoc/>
    public ControlReading Read(DeviceId target) => Ours(target).Read(target);

    /// <inheritdoc/>
    public ControlOutcome SwitchOn(DeviceId target, FaultScheduleEntry fault) => Ours(target).SwitchOn(target, fault);

    /// <inheritdoc/>
    public ControlOutcome CallOff(DeviceId target) => Ours(target).CallOff(target);

    /// <inheritdoc/>
    public ControlOutcome MakeHealthy(DeviceId target) => Ours(target).MakeHealthy(target);

    /// <inheritdoc/>
    public IReadOnlyList<string>? GoneFrom(DeviceId target, IReadOnlyList<string> files) =>
        Ours(target).GoneFrom(target, files);

    private IManualControl Ours(DeviceId target) =>
        TargetGuard.Evaluate(target, currentRun, claims).IsAllowed
            ? inner
            : throw new InvalidOperationException("A device this session did not create was asked to change.");
}
