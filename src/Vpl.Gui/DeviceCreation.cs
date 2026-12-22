using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>What one press of the create button came to.</summary>
/// <param name="Created">The executor's answer, or a failure naming the run lock when the executor was never asked.</param>
/// <param name="LockRefused">The run lock's answer when it refused, or null when the executor was asked.</param>
public sealed record DeviceCreationAnswer(CreateOutcome Created, RunLockTaking? LockRefused);

/// <summary>Creates the device of the create screen and hands it to the custody, on the thread that asks.</summary>
/// <remarks>
/// Beside the custody rather than in the window, because it touches no WPF type: the window waits for
/// this on another thread, and a test calls it without one.
/// </remarks>
public static class DeviceCreation
{
    /// <summary>Takes the run lock, asks for the device, and hands both to the custody when it was made.</summary>
    public static DeviceCreationAnswer Make(
        DeviceProperties device, IDeviceExecutor executor, IRunLock runLock, DeviceCustody custody)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(runLock);
        ArgumentNullException.ThrowIfNull(custody);

        // 🔴 THE RUN LOCK, BEFORE ANYTHING IS BUILT - ADR-67 point 4. Another run on this
        // machine holding a device is a refusal with a sentence, not a collision on the
        // port halfway through creation.
        RunLockTaking taking = runLock.TryTake();

        if (taking.Hold is not { } lockHeld)
        {
            string reason = taking.Answer == RunLockAnswer.CouldNotAsk
                ? ApplicationMessageKeys.RunLockUnavailable
                : ApplicationMessageKeys.RunLockHeldByAnotherRun;
            return new DeviceCreationAnswer(CreateOutcome.Failed(reason, ExitCode.Runtime), taking);
        }

        // 🔴 INSIDE A CREATION THE LAST RESORT WAITS FOR - OBS-108. A process ending
        // while this runs (logging off, the application shutting down) waits for the
        // executor to answer and then releases what it made. Nothing follows the
        // creation on this thread, so there is nothing to stop.
        using IDisposable underWay = LastResort.CreationUnderWay();
        bool held = false;

        try
        {
            CreateOutcome created = executor.Create(device);

            // 🔴 HELD ON THIS THREAD, THE MOMENT THE EXECUTOR ANSWERS. Waiting for the
            // continuation on the interface thread left a gap with a device attached
            // and no last resort registered - DeviceCustody says why that matters.
            if (created.Succeeded)
            {
                custody.Hold(() => ReleaseAndLetGo(executor, created.Device, lockHeld));
                held = true;
            }

            return new DeviceCreationAnswer(created, null);
        }
        finally
        {
            // Nothing held, nothing for the lock to guard any more - a failed creation
            // and one that threw both let it go here.
            if (!held)
            {
                lockHeld.Dispose();
            }
        }
    }

    /// <summary>
    /// Releases the device and then the run lock. The lock goes with the device: whichever way the
    /// release comes, it lets go of the lock once the release has answered.
    /// </summary>
    private static ReleaseOutcome ReleaseAndLetGo(IDeviceExecutor executor, DeviceId device, IDisposable runLockHeld)
    {
        try
        {
            return executor.Release(device);
        }
        finally
        {
            runLockHeld.Dispose();
        }
    }
}
