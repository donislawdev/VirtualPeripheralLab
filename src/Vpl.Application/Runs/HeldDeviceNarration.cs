using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Runs;

/// <summary>What a run says about the device it holds: where it stands, and what reached it.</summary>
internal static class HeldDeviceNarration
{
    /// <summary>Warns, before the device exists, that a program saving files will not find it.</summary>
    /// <remarks>
    /// 🔴 SAID, NOT REFUSED. Such a program goes on working somewhere else, and the run then reads as an
    /// application that coped with every fault. A program writing to the disk directly is a real target,
    /// so the run goes on.
    /// </remarks>
    public static void DeviceNoProgramWillFind(INarrator narrator, DeviceProperties device)
    {
        string? unreachable = device.VolumeReach switch
        {
            VolumeReach.NoVolume => ApplicationMessageKeys.DeviceWithoutVolume,
            VolumeReach.NoPath => ApplicationMessageKeys.DeviceWithoutPath,
            _ => null,
        };

        if (unreachable is not null)
        {
            narrator.Say(NarratorLine.Of(unreachable));
        }
    }

    /// <summary>Where the held device stands, as the sentence a person points their application by.</summary>
    /// <remarks>
    /// 🔴 READ FROM THE PARTITION, NEVER ECHOED FROM THE REQUEST. With "auto" nobody knows the letter
    /// before creation, and a named one or a folder can have failed - and this is the one sentence a
    /// person acts on while the run goes on. It costs a system query each, once per run, before the
    /// application starts.
    ///
    /// Nothing when nothing was asked: a device without a volume, or a volume without a letter or a
    /// folder, was named a moment ago, before the device existed. A letter or a folder that was asked
    /// for and is not there is said, because it is a surprise.
    /// </remarks>
    public static NarratorLine? WhereTheDeviceStands(DeviceProperties device, DevicePlace place) =>
        (place.DriveLetter, place.MountPath) switch
        {
            ({ } drive, { } path) => NarratorLine.Of(
                ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder, drive, path),
            ({ } drive, null) => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundAtLetter, drive),
            (null, { } path) => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundInFolder, path),
            _ when device.VolumeReach == VolumeReach.ByPath => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundNowhere),
            _ => null,
        };

    /// <summary>Which sentence says how long the application has the device for.</summary>
    /// <remarks>
    /// "It stays as long as the application does" is what every scenario promises except one that pulls
    /// the device out - ADR-76. There the sentence has to come before the errors do, or a person
    /// watching the run takes them for a fault of the tool.
    /// </remarks>
    /// <param name="schedule">What the scenario does to the device.</param>
    /// <param name="alreadyGone">Whether it was pulled out before the application starts.</param>
    public static string HowLongTheDeviceStays(FaultSchedule schedule, bool alreadyGone)
    {
        if (alreadyGone)
        {
            return ApplicationMessageKeys.DeviceGoneBeforeApplication;
        }

        return schedule.Entries.Any(entry => FaultBehaviour.TakesTheDeviceAway(entry.Kind))
            ? ApplicationMessageKeys.DeviceHeldUntilPulledOut
            : ApplicationMessageKeys.DeviceHeldForApplication;
    }

    /// <summary>Says that the volume was already fuller than the scenario asked - ADR-65 point 5.</summary>
    /// <remarks>
    /// The fault is armed with no ballast at all then, which is the state the scenario wanted, and a
    /// reader comparing freeBytes with faultFreeBytes would otherwise have to guess whether the tool
    /// filled too much or found it that way. A ballast leaves the requested amount rounded UP to a
    /// cluster, so a read back below the request can only mean the volume was already past it.
    /// </remarks>
    public static void VolumeFullerThanAsked(
        INarrator narrator, ClosedEvidence closed, IReadOnlyList<TimelineStep> timeline)
    {
        if (closed.FaultState.FreeBytes is { } free
            && timeline.LastOrDefault(step => step.IsCarriable && step.Kind == FaultKind.NoSpace) is { } noSpace
            && free < noSpace.Parameters.FreeBytes)
        {
            narrator.Say(NarratorLine.Of(
                RunMessageKeys.VolumeWasAlreadyFuller,
                free.ToString(CultureInfo.InvariantCulture),
                noSpace.Parameters.FreeBytes.ToString(CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Says what the application's own processes did on the device, or why the monitor cannot say - ADR-62.</summary>
    /// <remarks>
    /// 🔴 THE ANSWER THE DEVICE'S COUNTERS COULD NOT GIVE (OBS-117). Those count every program, Windows
    /// included, and these count the application's tree alone. So "the application's processes did
    /// nothing here" is said even while the device was busy, and is not repeated when the device itself
    /// saw nothing, which the sentence before already said.
    ///
    /// A monitor that saw less than everything says so first, with the reasons as the report spells
    /// them and the system's own words, and the numbers after it are then the least that happened.
    /// Nothing is said about an application the monitor never saw start: nothing is its.
    /// </remarks>
    public static void WhatTheMonitorSaw(
        INarrator narrator, MonitorEvidence? watched, LaunchStep launch, ApplicationPeriod? period)
    {
        if (watched is null)
        {
            return;
        }

        string reasons = string.Join(", ", watched.CoverageReasons.Select(MonitorWords.Of));

        if (watched.Coverage != MonitorCoverage.Complete)
        {
            narrator.Say(NarratorLine.Of(
                watched.Coverage == MonitorCoverage.NotStarted
                    ? ApplicationMessageKeys.MonitorNotStarted
                    : ApplicationMessageKeys.MonitorIncomplete,
                reasons));

            if (watched.Problem.Length > 0)
            {
                narrator.Say(NarratorLine.Verbatim(watched.Problem));
            }

            if (watched.Coverage == MonitorCoverage.NotStarted)
            {
                return;
            }
        }

        if (!launch.Performed || watched.CoverageReasons.Contains(MonitorCoverageReason.RootNotSeen))
        {
            return;
        }

        ApplicationOnDevice onDevice = watched.OnDevice;

        if (onDevice.DeviceLeftAlone)
        {
            if (period is not { DeviceUntouched: true })
            {
                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MonitorApplicationNothingOnDevice));
            }

            return;
        }

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.MonitorApplicationOnDevice,
            onDevice.BytesWritten.ToString(CultureInfo.InvariantCulture),
            onDevice.FilesWritten.ToString(CultureInfo.InvariantCulture),
            onDevice.BytesRead.ToString(CultureInfo.InvariantCulture),
            onDevice.FailedOperations.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Says what the device did while the application ran, or that nothing reached it - ADR-66.</summary>
    /// <remarks>
    /// 🔴 THE NUMBERS ARE SAID WITH WHAT THEY CANNOT SHOW. The device counts every program, and
    /// Windows reads and writes on it by itself (OBS-117), so a person reading "7 operations" next
    /// to an application that saved elsewhere must not take them for the application's. No
    /// threshold decides between the two sentences: zero is the one number that needs none.
    ///
    /// Nothing at all is the finding that tells "the fault did not bite" apart from "the
    /// application was saving somewhere else", and the two send a person to opposite repairs.
    /// It is asked of the application's period, not of the whole run: the whole run holds the
    /// formatting and the mount, so on a device with a file system it never comes down to zero.
    /// </remarks>
    public static void WhatTheDeviceDid(INarrator narrator, ApplicationPeriod? period)
    {
        if (period is not { } measured)
        {
            return;
        }

        if (measured.DeviceUntouched)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceNeverUsedByApplication));
            return;
        }

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.DeviceUsedWhileApplicationRan,
            measured.Counters.ServedOperations.ToString(CultureInfo.InvariantCulture),
            measured.Counters.RefusedOperations.ToString(CultureInfo.InvariantCulture),
            measured.MediumBytesWritten.ToString(CultureInfo.InvariantCulture)));
    }
}
