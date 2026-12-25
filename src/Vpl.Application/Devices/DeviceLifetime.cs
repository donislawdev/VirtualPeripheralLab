using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Devices;

/// <summary>Creates a device for one use case, hands it over, and puts it down on every way out.</summary>
/// <remarks>
/// The one place in this layer that asks for an executor. Both use cases that create a device go
/// through it, so the order below exists once: the gate for a request to end, the run lock, the
/// executor, the creation, the use, the release.
///
/// 🔴 EVERY WAY OUT AFTER CREATION RELEASES THE DEVICE - W11, ADR-57. The ordinary path releases
/// inside the use. An exception releases in the `finally` before the entry point reports it. A
/// failure on another thread, or the process ending, releases through the last resort. All three go
/// through one <see cref="SingleRelease"/>, so whichever comes second waits for the first and
/// nothing is torn down twice.
/// </remarks>
internal sealed class DeviceLifetime(
    INarrator narrator, RunInterruption interruption, Func<ExecutorHandle> executors, IRunLock runLock)
{
    /// <summary>Creates the device, lets <paramref name="use"/> work on it, and releases it.</summary>
    /// <param name="device">The device to create. The caller has already refused one with a property missing.</param>
    /// <param name="openBeside">
    /// Opens what the use case keeps for as long as the device lives. Called with the run lock held and
    /// no device yet, and closed after the release, before the executor and the lock.
    /// </param>
    /// <param name="use">Works on the device. It releases the device itself when it gets to its end.</param>
    /// <param name="stopped">What the use case answers when there is no device to use, given the code.</param>
    public T Hold<TBeside, T>(
        DeviceProperties device,
        Func<TBeside> openBeside,
        Func<HeldDevice, TBeside, T> use,
        Func<ExitCode, T> stopped)
        where TBeside : IDisposable
    {
        // 🔴 REFUSED ONCE A REQUEST TO END HAS ARRIVED - ADR-57. The handler decided there was nothing
        // to undo and is ending the process, so starting to create something now would race it with a
        // device half made.
        if (!interruption.TryEnter(RunPhase.CreatingDevice))
        {
            return stopped(interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }

        // 🔴 THE RUN LOCK, BEFORE ANYTHING IS BUILT - ADR-67 point 4. A second run on this machine is
        // refused here, with a sentence, instead of colliding on the port halfway through creation.
        // Declared before everything else, so it is let go of last - after the release.
        RunLockTaking taking = runLock.TryTake();

        if (taking.Hold is not { } lockHeld)
        {
            RunLockRefusal.Say(narrator, taking);
            return stopped(ExitCode.Runtime);
        }

        using IDisposable runLockHeld = lockHeld;
        ExecutorHandle handle = executors();
        using IDisposable lifetime = handle.Lifetime;
        using TBeside beside = openBeside();

        CreateOutcome created = Create(device, handle, beside, out HeldDevice? held);
        CreationNarration.Leftovers(created, handle.Readings, narrator);

        if (held is null)
        {
            // The names of the missing properties travel with every failure, because one of the
            // sentences behind these keys asks for them and the others ignore them.
            narrator.Say(NarratorLine.Of(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            CreationNarration.EvidenceOfAFailedCreation(handle.Readings, narrator);
            return stopped(created.ExitCode);
        }

        try
        {
            return use(held, beside);
        }
        finally
        {
            DeviceRelease.ReleaseIfStillHeld(held.Release, interruption, narrator);
        }
    }

    /// <summary>The same without anything kept beside the device.</summary>
    public T Hold<T>(DeviceProperties device, Func<HeldDevice, T> use, Func<ExitCode, T> stopped) =>
        Hold(device, static () => new NothingBeside(), (held, _) => use(held), stopped);

    /// <summary>Asks for the device, and registers its release the moment the executor answers.</summary>
    /// <remarks>
    /// 🔴 REGISTERED INSIDE THE CREATION - OBS-108. A process ending while the device is being created
    /// waits for this scope, takes the release registered in it and asks the run to go no further than
    /// that, so the run itself goes straight to its own release.
    /// </remarks>
    private CreateOutcome Create(DeviceProperties device, ExecutorHandle handle, IDisposable beside, out HeldDevice? held)
    {
        using (LastResort.CreationUnderWay(() => interruption.Request(InterruptionSource.System)))
        {
            CreateOutcome created = handle.Executor.Create(device);

            if (!created.Succeeded)
            {
                held = null;
                return created;
            }

            // The claim is minted HERE, from what the system reported, and the guard is built around
            // it. Everything the use case does is checked against it.
            var runId = new RunId(Guid.NewGuid());
            var claim = new DeviceClaim(runId, created.Device);
            var guarded = new GuardedDeviceExecutor(handle.Executor, runId, [claim]);
            var release = new SingleRelease(() => guarded.Release(created.Device));

            // The device goes first: it is the one thing a person cannot put right by hand. What the
            // use case kept beside it closes after that.
            LastResort.Register(() =>
            {
                IReadOnlyList<string> said = DeviceRelease.SentencesAbout(release, narrator);
                beside.Dispose();
                return said;
            });

            var check = new GuardedReconnectCheck(handle.Check, runId, [claim]);
            var control = new GuardedManualControl(handle.Control, runId, [claim]);
            held = new HeldDevice(created, guarded, handle.Readings, check, control, release);
            return created;
        }
    }

    private sealed class NothingBeside : IDisposable
    {
        public void Dispose()
        {
            // The use case keeps nothing beside the device.
        }
    }
}
