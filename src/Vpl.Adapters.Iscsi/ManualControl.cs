using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Carries out what a manual session asks of the device - ADR-78.</summary>
/// <remarks>
/// 🔴 A FAULT IS SWITCHED ON THE WAY A RUN DOES IT, as a schedule of one step, so everything measured about the
/// faults holds here as well, the byte a threshold falls on included. Only taking a fault back is new.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class ManualControl
{
    /// <summary>How the device is.</summary>
    public static ControlReading Read(IscsiDevice device, VplScsiTarget target) => new(
        target.ActingFault, target.Schedule.WaitingEntry, target.Presence.IsGone, device.Arming.DeferredArmingProblem);

    /// <summary>Switches a fault on in the place of what waited, and in the end of what acted.</summary>
    public static ControlOutcome SwitchOn(IscsiDevice device, VplScsiTarget target, FaultScheduleEntry fault)
    {
        if (CallOff(device, target) is { Succeeded: false } refused)
        {
            return refused;
        }

        // Pulled out as it is, a full device goes away full. Given its space back first, it would let a program
        // that is writing at this moment succeed, and that is not what happens to a full drive somebody pulls out.
        bool leavesAtOnce = FaultBehaviour.TakesTheDeviceAway(fault.Kind) && fault.ThresholdBytes <= target.MediumBytesWritten;

        if (FaultBehaviour.EndsTheSchedule(target.ActingFault) && !leavesAtOnce)
        {
            _ = target.Arm(FaultKind.None, FaultParameters.None);

            if (!PutTheMediumRight(device))
            {
                return ControlOutcome.Failed(AdapterMessageKeys.MediumStayedProtected);
            }
        }

        // The file that fills the volume is a write like any other, and this device would refuse it.
        if (fault.Kind == FaultKind.NoSpace && FaultBehaviour.RefusesWrites(target.ActingFault))
        {
            _ = target.Arm(FaultKind.None, FaultParameters.None);
        }

        device.Arming.ForgetTheLastSchedule();
        InjectOutcome armed = device.Arming.ArmSchedule(target, FaultSchedule.Of([fault]));

        if (armed.Armed)
        {
            return ControlOutcome.Success;
        }

        // Half of a fault is no fault anybody asked for, so what it did manage to do is taken back.
        _ = target.Presence.IsGone || PutTheMediumRight(device);
        return ControlOutcome.Failed(armed.MessageKey ?? AdapterMessageKeys.FaultNotSupported);
    }

    /// <summary>Calls off what waits, with whatever a system call already under way had done for it.</summary>
    public static ControlOutcome CallOff(IscsiDevice device, VplScsiTarget target)
    {
        target.Schedule.CallOff();

        if (!device.Arming.WaitUntilStopped())
        {
            return ControlOutcome.Failed(AdapterMessageKeys.LastChangeStillUnderWay);
        }

        if (target.Presence.IsGone)
        {
            return ControlOutcome.Failed(AdapterMessageKeys.DeviceIsPulledOut);
        }

        return FaultBehaviour.EndsTheSchedule(target.ActingFault) || PutTheMediumRight(device)
            ? ControlOutcome.Success
            : ControlOutcome.Failed(AdapterMessageKeys.MediumStayedProtected);
    }

    /// <summary>Takes back what the faults did to the device.</summary>
    public static ControlOutcome MakeHealthy(IscsiDevice device, VplScsiTarget target)
    {
        target.Schedule.CallOff();

        if (!device.Arming.WaitUntilStopped())
        {
            return ControlOutcome.Failed(AdapterMessageKeys.LastChangeStillUnderWay);
        }

        if (target.Presence.IsGone)
        {
            // Its handle points at a volume that is no longer there, and the file itself waits on the medium.
            device.Ballast.LeaveOnTheMedium();

            if (!PulledDevice.PutBack(device, target) || !VolumeIsBack(device))
            {
                return ControlOutcome.Failed(AdapterMessageKeys.DeviceDidNotComeBack);
            }
        }
        else
        {
            // 🔴 WRITTEN DOWN BEFORE THE FAULT ENDS, NOT GIVEN UP WITH IT. Measured 2026-12-24 on NTFS: with the fault
            // only switched off, a pull that came later took away even a file saved after the repair, because
            // the records of the file system it stood on had never reached the medium.
            target.WriteDownWhatIsHeld();
            _ = target.Arm(FaultKind.None, FaultParameters.None);
        }

        if (!PutTheMediumRight(device))
        {
            return ControlOutcome.Failed(AdapterMessageKeys.MediumStayedProtected);
        }

        device.Arming.ForgetTheLastSchedule();
        return ControlOutcome.Success;
    }

    /// <summary>Whether the volume is there again, on a device that had one.</summary>
    /// <remarks>
    /// The letter comes a moment after the volume, measured 0.16 to 0.22 seconds on 2026-12-24, and it is what a
    /// person looks for. A letter that does not come is said by the session and is no reason to call the return failed.
    /// </remarks>
    private static bool VolumeIsBack(IscsiDevice device)
    {
        if (device.CreatedFileSystem is null)
        {
            return true;
        }

        if (AttachWait.ForOurVolume(device.Drive, AttachWait.ReturnTimeout) is null)
        {
            return false;
        }

        if (device.Letter.WasAskedFor)
        {
            _ = AttachWait.ForALetter(device.Drive, AttachWait.ReturnTimeout);
        }

        return true;
    }

    /// <summary>Lets the medium be written to and gives its space back. Does nothing to a medium nothing was done to.</summary>
    private static bool PutTheMediumRight(IscsiDevice device)
    {
        bool takesWrites = device.Arming.TakeTheProtectionOff();
        device.Ballast.PutRight(device.Volume);
        return takesWrites;
    }
}
