using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Devices;

/// <summary>A device a use case created and holds, with everything it needs to work on it.</summary>
/// <param name="Created">What the creation answered. It succeeded, or there would be nothing held.</param>
/// <param name="Guarded">The executor behind the guard that lets this run touch this device and no other.</param>
/// <param name="Readings">What the executor measured, and what it can still be asked while the device is up.</param>
/// <param name="Check">The look at what is still on the device once it is plugged in again, behind the same guard.</param>
/// <param name="Control">What a manual session may do to the device, behind the same guard. A run never asks it for anything.</param>
/// <param name="Release">The one release of this device, whoever asks for it first.</param>
internal sealed record HeldDevice(
    CreateOutcome Created,
    GuardedDeviceExecutor Guarded,
    IDeviceReadings Readings,
    GuardedReconnectCheck Check,
    GuardedManualControl Control,
    SingleRelease Release);
