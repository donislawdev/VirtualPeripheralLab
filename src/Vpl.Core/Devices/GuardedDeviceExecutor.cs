namespace Vpl.Core.Devices;

/// <summary>
/// Wraps a device executor so that no operation can reach a target this run did not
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

    /// <summary>
    /// Passes straight through, and that is a decision rather than an omission.
    /// </summary>
    /// <remarks>
    /// A reader arriving here will ask why the most dangerous looking verb is the one
    /// that is not checked. The answer is that there is nothing to check: creating
    /// takes PROPERTIES and never a target, so it cannot name a device that already
    /// exists and therefore cannot name the user's. The guard asks "is this target
    /// mine", and before this call returns there is no target to ask about.
    ///
    /// What it produces is the input to every later check. The claim minted from this
    /// result is the only reason the write and release below can say yes to anything,
    /// so getting the identity wrong here defeats the guard without ever touching it.
    /// </remarks>
    public CreateOutcome Create(DeviceProperties properties) => _inner.Create(properties);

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

    public ReadOutcome Read(DeviceId target, long offset, int length)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        if (!decision.IsAllowed)
        {
            // 🔴 GUARDED THOUGH IT DESTROYS NOTHING, and that is the point worth
            // writing down. The other three verbs are refused because they would change
            // somebody else's device. This one is refused because it would READ it.
            // Inviolable rule 17 says the tool never touches a physical device, and a
            // raw sector read of the user's disk is a touch - it hands us the contents
            // of storage we were never pointed at. Refused before delegating, so
            // nothing below this line runs.
            return ReadOutcome.RefusedByGuard(decision);
        }

        return _inner.Read(target, offset, length);
    }

    public FlushOutcome Flush(DeviceId target)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        if (!decision.IsAllowed)
        {
            // Guarded for the reason Read is. A flush of a disk this run did not create
            // makes somebody else's device do work it was never asked for, and the test
            // that protects this branch asserts the inner executor never saw the call.
            return FlushOutcome.RefusedByGuard(decision);
        }

        return _inner.Flush(target);
    }

    /// <inheritdoc/>
    public ReadOutcome ReadAfterLoss(DeviceId target, long offset, int length)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        return decision.IsAllowed
            ? _inner.ReadAfterLoss(target, offset, length)
            : ReadOutcome.RefusedByGuard(decision);
    }

    /// <summary>Reported straight through - a count is not an action to refuse.</summary>
    public long RefusedOperations => _inner.RefusedOperations;

    /// <inheritdoc/>
    public long ServedOperations => _inner.ServedOperations;

    /// <inheritdoc/>
    public long AlteredBytes => _inner.AlteredBytes;

    /// <inheritdoc />
    public bool MediumReportedProtected => _inner.MediumReportedProtected;

    /// <inheritdoc />
    public long? FaultFreeBytes => _inner.FaultFreeBytes;

    /// <inheritdoc />
    public long DelayedOperations => _inner.DelayedOperations;

    public long FrequencyCandidates => _inner.FrequencyCandidates;

    public long FrequencyStrikes => _inner.FrequencyStrikes;

    /// <inheritdoc />
    public long UnflushedBytes => _inner.UnflushedBytes;

    /// <inheritdoc />
    public long FlushedBytes => _inner.FlushedBytes;

    /// <inheritdoc />
    public long FlushRequests => _inner.FlushRequests;

    /// <inheritdoc />
    public long MediumBytesWritten => _inner.MediumBytesWritten;

    /// <inheritdoc />
    public IReadOnlyList<long> FaultFiredAtBytes => _inner.FaultFiredAtBytes;

    /// <inheritdoc />
    public ClosedEvidence CloseEvidence() => _inner.CloseEvidence();

    /// <inheritdoc />
    public string? DeferredArmingProblem => _inner.DeferredArmingProblem;

    public InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        if (!decision.IsAllowed)
        {
            // 🔴 The sharpest of the three. A write that got through would put our bytes
            // on somebody else's disk. A fault that got through would make that disk
            // START REFUSING THEIR WRITES, and keep doing it after this run ends. The
            // refusal happens before delegating, so nothing below this line runs.
            //
            // ⚠️ A SCHEDULE MAKES THIS WORSE, NOT MILDER, WHICH IS WHY THE CHECK DID NOT
            // MOVE WHEN THE SHAPE CHANGED. One fault reaching somebody else's disk refuses
            // their writes. A schedule reaching it keeps changing what it does to them as
            // they work.
            return InjectOutcome.RefusedByGuard(decision);
        }

        return _inner.ArmSchedule(target, schedule);
    }

    public ReleaseOutcome Release(DeviceId target)
    {
        TargetDecision decision = TargetGuard.Evaluate(target, _currentRun, _claims);

        if (!decision.IsAllowed)
        {
            // Refused before delegating, for the same reason as the write above and a
            // sharper consequence: a release that got through would log out a session
            // this run never opened.
            return ReleaseOutcome.RefusedByGuard(decision);
        }

        return _inner.Release(target);
    }
}
