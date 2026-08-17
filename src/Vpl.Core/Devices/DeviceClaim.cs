namespace Vpl.Core.Devices;

/// <summary>
/// The tool's own record that a given device was created by a given run.
/// </summary>
/// <remarks>
/// Held by the tool, never asked of the target. A device is not a claim: the device
/// is a thing, the claim is a statement about where that thing came from. Confusing
/// the two leads to asking the target whether it belongs to us, which is exactly
/// what the guard exists to reject.
///
/// A claim is valid only inside one run. A device left behind by a previous run is
/// not our target - otherwise an interrupted run would leave a target that the next
/// run would adopt as its own.
/// </remarks>
/// <param name="RunId">The run that created the device.</param>
/// <param name="DeviceId">
/// Canonical identity of the device, as resolved by an adapter. The core never
/// interprets this value - it only compares it.
/// </param>
public sealed record DeviceClaim(RunId RunId, DeviceId DeviceId);

/// <summary>Identifies a single run of the tool.</summary>
public readonly record struct RunId(Guid Value)
{
    public override string ToString() => Value.ToString("N");
}

/// <summary>
/// Canonical identity of a storage device, produced by an adapter after it has
/// resolved whatever the user pointed at.
/// </summary>
/// <remarks>
/// The core treats this as an opaque token. Producing it correctly - following
/// links, reparse points and drive letter mappings down to the actual device - is
/// the adapter's responsibility, and it is the one place where getting it wrong
/// defeats the guard. That boundary is stated here on purpose so that the next
/// reader knows where the risk actually sits.
/// </remarks>
public readonly record struct DeviceId(string Value)
{
    public override string ToString() => Value;
}
