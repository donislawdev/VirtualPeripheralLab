using Vpl.Core.Devices;

namespace Vpl.Application.Devices;

/// <summary>One device executor for one use case: what it does, what it measured, and how to let it go.</summary>
/// <remarks>
/// Five views of what is, on the command line, one object - the iSCSI executor - and a fake in
/// the tests. Handed in through a factory because the use case decides WHEN an executor exists:
/// after consent, after every refusal, never before (ADR-33). Disposed by the use case that
/// asked for it, on every way out.
/// </remarks>
public sealed record ExecutorHandle(
    IDeviceExecutor Executor,
    IDeviceReadings Readings,
    IReconnectCheck Check,
    IManualControl Control,
    IDisposable Lifetime);
