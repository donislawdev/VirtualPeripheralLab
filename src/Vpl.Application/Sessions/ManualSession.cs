using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Application.Sessions;

/// <summary>Creates a device for a person to use, and changes it when they ask - ADR-78.</summary>
/// <remarks>
/// 🔴 A PERSON ASKED FOR THIS DEVICE. That is what stands in the place of the launch profile (ADR-33): nothing is
/// started here, so there is nothing to consent to, and nothing but an explicit request comes this way.
///
/// The device lives through DeviceLifetime like every other one, so the run lock, the release on every way out and
/// the last resort are the same code as in a run.
/// </remarks>
public sealed class ManualSession(
    INarrator narrator, RunInterruption interruption, Func<ExecutorHandle> executors, SessionInstruments instruments)
{
    /// <summary>Holds the device until the session is over, and answers with the code a command ends with.</summary>
    /// <param name="device">The device to create.</param>
    /// <param name="inbox">Where the requests come from. The caller closes it when no more can come.</param>
    /// <param name="show">
    /// Told how the device is, several times a second, on the thread this method runs on. It must not wait.
    /// </param>
    public ExitCode Run(DeviceProperties device, ISessionInbox inbox, Action<SessionState>? show = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(inbox);

        // 🔴 FROM THE BEGINNING, NOT WHEN THE FAULT IS SWITCHED ON - ADR-78 point 8. Windows asks about the cache
        // once, when the device is attached. A device that said no would never be asked to flush, and a program
        // that does flush would be shown losing data it had saved properly.
        DeviceProperties made = device with { AdvertisesWriteCache = true };

        if (CreationNarration.PropertiesMissing(made, narrator))
        {
            return ExitCode.Config;
        }

        ExitCode code = new DeviceLifetime(narrator, interruption, executors, instruments.MachineLock).Hold(
            made,
            openBeside: () =>
            {
                instruments.Watcher.Prepare();
                return new KeptBeside<IDeviceWatch>();
            },
            use: (held, watch) => Use(held, watch, made, inbox, show),
            stopped: static code => code);

        return ExitCodePrecedence.WithInterruption(code, interruption.ExitCode);
    }

    private ExitCode Use(
        HeldDevice held, KeptBeside<IDeviceWatch> watch, DeviceProperties device, ISessionInbox inbox, Action<SessionState>? show)
    {
        ExitCode code = ExitCode.Ok;

        // A request to stop may have come while the device was being made. Then it is only taken away again.
        if (interruption.TryEnter(RunPhase.HoldingDevice))
        {
            WriteOutcome cleared = LayoutClearing.ClearLayout(held.Guarded, held.Created.Device, device);

            if (cleared.Succeeded)
            {
                // From here on, so that what the tool itself did to lay the device out is nobody's use of it.
                IDeviceWatch? watching = watch.Open(() => instruments.Watcher.Watch(held.Readings.VolumeDeviceName));
                code = new SessionWork(narrator, held, watching, device, instruments, show)
                    .Carry(inbox, interruption.StopRequested);
            }
            else
            {
                narrator.Say(NarratorLine.Of(cleared.MessageKey ?? string.Empty));
                code = cleared.ExitCode;
            }
        }

        // What waits is silenced and what acts is switched off before the device goes, as at the end of a run.
        _ = held.Guarded.CloseEvidence();
        ReleaseOutcome released = Release(held);
        return released.Succeeded ? code : released.ExitCode;
    }

    private ReleaseOutcome Release(HeldDevice held)
    {
        _ = interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = held.Release.Release();

        foreach (NarratorLine line in DeviceRelease.LinesAbout(released, held.Release.FailureDetail))
        {
            narrator.Say(line);
        }

        if (released.Succeeded)
        {
            narrator.Say(NarratorLine.Of(SessionMessageKeys.DeviceReleased));
        }

        return released;
    }
}
