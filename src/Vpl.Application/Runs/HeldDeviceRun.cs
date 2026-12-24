using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Runs;

/// <summary>
/// One run of the application on a device that is held: lays the device out, arms it, runs the
/// application, reads what happened and releases the device.
/// </summary>
/// <remarks>
/// Made when the run has the machine to itself and no device exists yet, because that is when the
/// run's one clock starts (ADR-67 point 3). It keeps the input-output monitor for the same time, so
/// closing this closes the monitor's session on every way out.
/// </remarks>
internal sealed class HeldDeviceRun : IDisposable
{
    private readonly INarrator narrator;
    private readonly RunInterruption interruption;
    private readonly ApplicationStart applicationStart;
    private readonly IRunClock clock;
    private readonly RunMonitoring monitoring;

    public HeldDeviceRun(
        INarrator narrator,
        RunInterruption interruption,
        ApplicationStart applicationStart,
        IRunClock clock,
        IIoMonitor monitor)
    {
        this.narrator = narrator;
        this.interruption = interruption;
        this.applicationStart = applicationStart;
        this.clock = clock;
        monitoring = new RunMonitoring(monitor);
        StartedAt = clock.Start();
        monitoring.Prepare();
    }

    /// <summary>Where the run's one clock started.</summary>
    public RunClockAnchor StartedAt { get; }

    public void Dispose() => monitoring.Dispose();

    /// <summary>Carries the run out and releases the device, whatever happened on the way.</summary>
    /// <remarks>
    /// Everything that can go wrong AS A VALUE - the layout, the fault, the application - is carried in
    /// that value and answered after the release. Nothing returns before it.
    /// </remarks>
    public (DeviceHold Hold, LaunchStep Launch) Use(
        HeldDevice held,
        DeviceProperties device,
        LaunchProfile profile,
        IReadOnlyList<TimelineStep> timeline,
        FaultSchedule schedule)
    {
        // 🔴 REFUSED WHEN A REQUEST ARRIVED WHILE THE DEVICE WAS BEING CREATED - ADR-57. Creation
        // could not be stopped halfway, so it finished. Now nothing is laid out, armed or started,
        // and the run goes straight to the release with the interruption as its stop.
        StartedApplication started = interruption.TryEnter(RunPhase.HoldingDevice)
            ? PrepareAndStart(held, device, profile, schedule)
            : new(LaunchStep.StoppedAt(interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted)));

        HeldDeviceEvidence evidence = CloseTheEvidence(held, timeline, started);

        // 🔴 BETWEEN THE EVIDENCE AND THE RELEASE - ADR-75. The faults are off, so Windows can write out
        // what it still holds, and the device is still here to be dismounted and read again.
        ReconnectReading? stillThere = started.Launch.Performed
            ? held.Check.Check(held.Created.Device, interruption.StopRequested)
            : null;

        (DeviceHold hold, ReleaseOutcome released) = Release(held, evidence, schedule, started.Launch, stillThere);

        HeldDeviceNarration.VolumeFullerThanAsked(narrator, evidence.Closed, timeline);

        // 🔴 WHETHER THE APPLICATION RAN DECIDES THE SENTENCE - OBS-124. Every way here that started
        // nothing (a stop during creation, a layout or arming that failed, a program that would not
        // start) releases the device the ordinary way, and none of them may be told a program ran.
        // A release that failed has already said so, and gets neither sentence.
        if (released.Succeeded)
        {
            narrator.Say(NarratorLine.Of(started.Launch.Performed
                ? ApplicationMessageKeys.DeviceReleasedAfterApplication
                : ApplicationMessageKeys.DeviceReleasedWithoutApplication));
        }

        HeldDeviceNarration.WhatTheDeviceDid(narrator, evidence.Period);
        HeldDeviceNarration.WhatTheMonitorSaw(narrator, hold.Files.Monitor, started.Launch, evidence.Period);
        MediumNarration.Say(narrator, hold.Files.Medium);

        // 🔴 A RELEASE THAT FAILED WINS THE CODE, AND THE FACTS STAY - OBS-74. Reporting a successful
        // run would be the tool leaving a device on somebody's machine and saying it did not. Whether
        // the application ran and how it ended are still true, so only the stop is replaced.
        return released.Succeeded
            ? (hold, started.Launch)
            : (hold, started.Launch with { Stop = released.ExitCode });
    }

    /// <summary>Lays the device out, arms it and runs the application, or says why the application was not started.</summary>
    private StartedApplication PrepareAndStart(
        HeldDevice held, DeviceProperties device, LaunchProfile profile, FaultSchedule schedule)
    {
        WriteOutcome cleared = LayoutClearing.ClearLayout(held.Guarded, held.Created.Device, device);

        if (!cleared.Succeeded)
        {
            narrator.Say(NarratorLine.Of(cleared.MessageKey ?? string.Empty));
            return new(LaunchStep.StoppedAt(cleared.ExitCode));
        }

        // 🔴 THE MONITOR STARTS ONCE THE VOLUME EXISTS AND BEFORE ANY FAULT IS ARMED - architecture 5e.
        // It recognises our files by the volume's kernel name, which the layout creates, and an
        // operation the application makes after the first switch must not be missed. The start waits
        // for the session's first delivery, about a second (probe a4b2, 2026-12-09).
        monitoring.Start(new IoMonitorTarget(held.Readings.VolumeDeviceName, Environment.ProcessId));

        // 🔴 A SCHEDULE THAT WOULD NOT ARM STOPS THE RUN BEFORE THE APPLICATION - B04. Started anyway,
        // the application would be watched against a device the scenario had not made, and a schedule
        // refused halfway would leave its other steps biting an application whose report said nothing
        // was armed. The code is the refusal's own: 12 for a fault that cannot be carried out here, as
        // the create command answers it, 20 for the guard.
        // Before the arming: a scenario may pull the device out at once, and it has no letter after that.
        var place = DevicePlace.ReadFrom(held.Readings);

        if (!schedule.IsEmpty)
        {
            InjectOutcome injected = held.Guarded.ArmSchedule(held.Created.Device, schedule);

            if (!injected.Armed)
            {
                narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
                narrator.Say(NarratorLine.Of(RunMessageKeys.ApplicationNotStartedArmingFailed));
                return new(LaunchStep.StoppedAt(injected.ExitCode));
            }
        }

        narrator.Say(NarratorLine.Of(
            HeldDeviceNarration.HowLongTheDeviceStays(schedule, held.Guarded.FaultState.DiskGone),
            held.Created.Device.Value));

        if (HeldDeviceNarration.WhereTheDeviceStands(device, place) is { } where)
        {
            narrator.Say(where);
        }

        // 🔴 THE LAST THING BEFORE THE APPLICATION - ADR-66. Formatting, the mount, arming and the
        // readings above all happened already, so the period holds the application and whatever the
        // system does beside it, and nothing this run did itself.
        var countersAtStart = FaultCounters.ReadFrom(held.Guarded);
        long bytesAtStart = held.Guarded.MediumBytesWritten;

        return new(applicationStart.Start(profile), countersAtStart, bytesAtStart, place);
    }

    /// <summary>Copies every number the report needs, in one moment, while the device is still there to ask.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE CLOSES IN ONE CALL - ADR-59, R09. The application has ended, so from now on the
    /// device serves only the system: lazy writes, encryption, the dismount. The call stops the
    /// schedule, so none of that can switch a step, and no two numbers can come from two moments.
    ///
    /// ⚠️ BEFORE THE RELEASE. Afterwards there is no target left to ask and every number answers zero,
    /// which reads as an application that never came near the device (OBS-62). The letter and the
    /// folder go with the partition, so this is the last moment for them too, and they are what the
    /// application was pointed at. A device the scenario pulled out has no partition by now, so there
    /// it is what was read before the arming.
    /// </remarks>
    private HeldDeviceEvidence CloseTheEvidence(
        HeldDevice held, IReadOnlyList<TimelineStep> timeline, StartedApplication started)
    {
        ClosedEvidence closed = held.Guarded.CloseEvidence();
        DevicePlace place = closed.FaultState.DiskGone ? started.PlaceAtStart : DevicePlace.ReadFrom(held.Readings);

        return new HeldDeviceEvidence(
            closed,
            ClosedAt: clock.Now(),
            Steps: FaultStepEvidence.Judge(timeline, closed),
            Period: started.PeriodUntil(closed),
            place);
    }

    /// <summary>Releases the device, stops the monitor, says what the release left, and writes the hold down.</summary>
    private (DeviceHold Hold, ReleaseOutcome Released) Release(
        HeldDevice held,
        HeldDeviceEvidence evidence,
        FaultSchedule schedule,
        LaunchStep launch,
        ReconnectReading? stillThere)
    {
        _ = interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = held.Release.Release();
        RunInstant releasedAt = clock.Now();

        // 🔴 THE MONITOR LISTENS UNTIL THE DEVICE IS GONE - ADR-62. The system writes an application's
        // cached data seconds after the application ended (M2c), and only the release says nothing more
        // can reach the device. The stop waits for the session's last delivery, about a second and a
        // half (probe a4b2).
        MonitorEvidence? watched = monitoring.Stop(new MonitorConclusion(launch.Process, evidence.ClosedAt, releasedAt));

        foreach (NarratorLine line in DeviceRelease.LinesAbout(released, held.Release.FailureDetail))
        {
            narrator.Say(line);
        }

        // 🔴 WHAT STOPPED A SWITCH THAT OWED A SYSTEM CALL. Arming answered long before this, so a
        // switch that failed at its threshold has no return value left to travel on, and silence here
        // would leave a step that never fired with no reason anywhere.
        if (evidence.Closed.DeferredArmingProblem is { } deferredProblem)
        {
            narrator.Say(NarratorLine.Of(deferredProblem));
        }

        DeviceHold hold = evidence.ToHold(held.Created.Device, schedule) with
        {
            Released = released.Succeeded,
            ReleasedAt = releasedAt,

            // Only now is it known whose files they were: the monitor listened until the device was gone.
            Files = new FilesOnDevice(
                watched, stillThere is null ? null : MediumComparison.Conclude(stillThere, watched)),
        };

        return (hold, released);
    }

    /// <summary>How the application was started, and what the device's counters said just before it.</summary>
    /// <param name="CountersAtStart">Null when the application was never started, so it has no period - ADR-66.</param>
    /// <param name="PlaceAtStart">Where the device stood before the first fault was armed.</param>
    private readonly record struct StartedApplication(
        LaunchStep Launch,
        FaultCounters? CountersAtStart = null,
        long BytesAtStart = 0,
        DevicePlace PlaceAtStart = default)
    {
        /// <summary>What the device did while the application ran, or null when no application ran.</summary>
        /// <remarks>
        /// One refused, stopped before it or unable to start has no period, and a zero here would say
        /// it ran and left the device alone.
        /// </remarks>
        public ApplicationPeriod? PeriodUntil(ClosedEvidence closed) =>
            Launch.Performed && CountersAtStart is { } atStart
                ? ApplicationPeriod.Between(atStart, BytesAtStart, closed)
                : null;
    }
}
