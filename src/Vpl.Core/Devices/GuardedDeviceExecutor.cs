namespace Vpl.Core.Devices;

/// <summary>
/// Wraps a device executor so that no write can reach a target this run did not
/// create.
/// </summary>
/// <remarks>
/// This type is the reason the guard is a mechanism rather than good intentions.
/// The check does not sit next to the write - it sits BETWEEN the caller and the
/// write, so that a caller who forgets about it still cannot get through.
///
/// The test that protects this class does not assert that a boolean came back
/// false. It asserts that the wrapped executor NEVER RECEIVED the call, because
/// that is the only claim worth making: the bytes did not reach the device.
/// </remarks>
public sealed class GuardedDeviceExecutor : IDeviceExecutor
{
    private readonly IDeviceExecutor _inner;
    private readonly RunId _currentRun;
    private readonly IReadOnlyCollection<DeviceClaim> _claims;

    public GuardedDeviceExecutor(
        IDeviceExecutor inner,
        RunId currentRun,
        IReadOnlyCollection<DeviceClaim> claimsHeldByThisRun)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _currentRun = currentRun;
        _claims = claimsHeldByThisRun ?? throw new ArgumentNullException(nameof(claimsHeldByThisRun));
    }

    public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        if (!decision.IsAllowed)
        {
            // Refused before delegating. Nothing below this line may run.
            return WriteOutcome.RefusedByGuard(decision);
        }

        return _inner.Write(target, offset, data);
    }
}
