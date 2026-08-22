namespace Vpl.Core.Devices;

/// <summary>
/// The component that actually creates a virtual device, serves every operation on
/// it and applies injected faults.
/// </summary>
/// <remarks>
/// Defined by the core, implemented by an adapter, so the dependency points
/// downwards. The port describes ROLES and never protocol commands, because the
/// same port has to accept a hardware bridge and the v2 device classes without the
/// core being rewritten.
///
/// The executor performs and never decides. Choosing which fault to apply belongs
/// to the core and to the plan - an executor that picks for itself breaks the
/// determinism promise and makes the seed meaningless.
///
/// Three of the four roles exist now. Applying and lifting a fault arrives with the
/// slice that needs it, rather than being sketched ahead of a confirmed consumer.
/// </remarks>
public interface IDeviceExecutor
{
    /// <summary>
    /// Creates a virtual device and returns the identity the system now sees.
    /// </summary>
    /// <remarks>
    /// Takes properties and never a target, which is the whole reason this role has
    /// nothing to guard: it cannot name a disk that already exists, so it cannot name
    /// the user's. The claim that later protects everything else is minted by the
    /// CALLER out of what this returns, because a claim binds a device to a RUN and
    /// the executor has no business knowing about runs.
    ///
    /// The device it produces is EMPTY of structure: no partition table, no file
    /// system. It is not empty of writes - see the outcome type.
    /// </remarks>
    CreateOutcome Create(DeviceProperties properties);

    /// <summary>Writes a range of bytes to a device.</summary>
    /// <returns>What actually happened, including the error code the system delivered.</returns>
    WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data);

    /// <summary>Tears down a device this run created.</summary>
    /// <remarks>
    /// GUARDED, and the reason is not symmetry with writing. Releasing a target we did
    /// not create means logging out somebody else's session - on a QA machine that can
    /// disconnect storage holding real data. It is inviolable rule 17 pointing the
    /// other way, and it earns the same mechanism.
    /// </remarks>
    ReleaseOutcome Release(DeviceId target);
}

/// <summary>What a create attempt produced.</summary>
/// <remarks>
/// Carries the RESOLVED identity rather than a name we chose, because the guard
/// compares what the system reports and not what we asked for. An identity that
/// could not be resolved comes back empty, and empty is refused by the guard rather
/// than matched - saying "I do not know" is a required answer here, not a failure to
/// produce one. A previous run's abandoned device has an unreadable identity, and
/// guessing at it is the one mistake that defeats the whole guard.
/// </remarks>
public sealed record CreateOutcome
{
    private CreateOutcome(
        bool succeeded,
        DeviceId device,
        string? messageKey,
        ExitCode exitCode,
        IReadOnlyList<string> leftoverMessageKeys)
    {
        Succeeded = succeeded;
        Device = device;
        MessageKey = messageKey;
        ExitCode = exitCode;
        LeftoverMessageKeys = leftoverMessageKeys;
    }

    public bool Succeeded { get; }

    /// <summary>Identity the system reports for the new device. Empty when unresolved.</summary>
    public DeviceId Device { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    /// <summary>
    /// What an earlier interrupted run left behind, found before this one started.
    /// </summary>
    /// <remarks>
    /// Reported rather than silently stepped over. Measured: an interrupted run leaves
    /// a phantom disk and a live session, and a run that counts "disks that appeared
    /// after I logged in" would adopt that debris as its own.
    /// </remarks>
    public IReadOnlyList<string> LeftoverMessageKeys { get; }

    public static CreateOutcome Success(DeviceId device, IReadOnlyList<string>? leftovers = null) =>
        new(true, device, null, ExitCode.Ok, leftovers ?? []);

    public static CreateOutcome Failed(
        string messageKey,
        ExitCode exitCode,
        IReadOnlyList<string>? leftovers = null) =>
        new(false, new DeviceId(string.Empty), messageKey, exitCode, leftovers ?? []);
}

/// <summary>What a release attempt produced, including what it could NOT clean.</summary>
/// <remarks>
/// The residue list is a structural expression of inviolable rule 1 rather than a
/// courtesy. Cleanup here is incomplete BY NATURE and that was measured: removing the
/// target portal does not remove the target entry from the initiator, and the entry
/// only disappears when the iSCSI service restarts. The owner's decision is to name
/// the limitation rather than restart a system service other people share. A type
/// with nowhere to put that fact would push it into prose, and prose gets dropped.
/// </remarks>
public sealed record ReleaseOutcome
{
    private ReleaseOutcome(
        bool succeeded,
        string? messageKey,
        ExitCode exitCode,
        IReadOnlyList<string> residueMessageKeys)
    {
        Succeeded = succeeded;
        MessageKey = messageKey;
        ExitCode = exitCode;
        ResidueMessageKeys = residueMessageKeys;
    }

    public bool Succeeded { get; }

    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    /// <summary>Everything this release left behind, named. Empty only when nothing was.</summary>
    public IReadOnlyList<string> ResidueMessageKeys { get; }

    public static ReleaseOutcome Success(IReadOnlyList<string>? residue = null) =>
        new(true, null, ExitCode.Ok, residue ?? []);

    public static ReleaseOutcome Failed(
        string messageKey,
        ExitCode exitCode,
        IReadOnlyList<string>? residue = null) =>
        new(false, messageKey, exitCode, residue ?? []);

    public static ReleaseOutcome RefusedByGuard(TargetDecision decision) =>
        new(false, decision.RefusalMessageKey, decision.ExitCode, []);
}

/// <summary>What a write attempt produced.</summary>
/// <remarks>
/// The outcome is a returned value, not a side effect, so the whole path can be
/// tested without a real device.
///
/// It carries the error code that was ACTUALLY delivered by the system. The ability
/// to ORDER a specific code was removed from the scenario format, because the
/// storage stack collapses sense data into one code. Removing the ability to ask
/// for a code did not remove the obligation to see the one that arrived.
/// </remarks>
public sealed record WriteOutcome
{
    private WriteOutcome(bool succeeded, int deliveredErrorCode, string? messageKey, ExitCode exitCode)
    {
        Succeeded = succeeded;
        DeliveredErrorCode = deliveredErrorCode;
        MessageKey = messageKey;
        ExitCode = exitCode;
    }

    public bool Succeeded { get; }

    /// <summary>The error code the system delivered. Zero when the write succeeded.</summary>
    public int DeliveredErrorCode { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    public static WriteOutcome Success() =>
        new(succeeded: true, deliveredErrorCode: 0, messageKey: null, ExitCode.Ok);

    public static WriteOutcome Failed(int deliveredErrorCode, string messageKey, ExitCode exitCode) =>
        new(succeeded: false, deliveredErrorCode, messageKey, exitCode);

    public static WriteOutcome RefusedByGuard(TargetDecision decision) =>
        new(succeeded: false,
            deliveredErrorCode: 0,
            messageKey: decision.RefusalMessageKey,
            decision.ExitCode);
}
