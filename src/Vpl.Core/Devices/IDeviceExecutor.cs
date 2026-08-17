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
/// Only the write role exists so far. The rest arrives with the slices that need
/// it, rather than being sketched ahead of a confirmed consumer.
/// </remarks>
public interface IDeviceExecutor
{
    /// <summary>Writes a range of bytes to a device.</summary>
    /// <returns>What actually happened, including the error code the system delivered.</returns>
    WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data);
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
