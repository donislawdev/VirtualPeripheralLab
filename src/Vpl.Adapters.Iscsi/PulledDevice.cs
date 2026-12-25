using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Puts back a device the scenario pulled out and reads what is on it, once the application has ended - ADR-76.</summary>
/// <remarks>
/// 🔴 ONE MAP OF THE FILES, NOT TWO. The first of the usual two is what a person saw while the device was
/// plugged in, and there was no moment to read it: the device goes in the middle of a write. No dismount
/// either, because Windows has just mounted the volume from the medium.
///
/// The release gains from it too: a device that is there is put down the ordinary way, its volume and its
/// read only attribute included. One that does not come back stays gone, and the release goes the way it
/// goes for one.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class PulledDevice
{
    /// <summary>What the medium holds after the pull, or why nobody could read it.</summary>
    /// <param name="device">This run's device.</param>
    /// <param name="target">What answers for it.</param>
    /// <param name="stop">Set when somebody stops the run.</param>
    public static ReconnectReading PutBackAndRead(IscsiDevice device, VplScsiTarget target, CancellationToken stop)
    {
        // Read before the return: what Windows writes once it finds the volume again is not the run's.
        if (device.Divergence is not { } divergence)
        {
            return ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack);
        }

        if (device.CreatedFileSystem is null)
        {
            return ReconnectReading.NotMade(MediumCheckReason.NoFileSystem, divergence);
        }

        if (!PutBack(device, target)
            || AttachWait.ForOurVolume(device.Drive, AttachWait.ReturnTimeout) is not { } volume
            || !device.Arming.LetTheMediumTakeWrites(target))
        {
            return ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack, divergence);
        }

        if (WindowsVolume.PlacementOf(volume, device.Drive.Serial, divergence.BytesPerSector, out int error) is { } placement)
        {
            return ReconnectReading.AfterThePull(divergence, VolumeFiles.Read(volume, placement, stop));
        }

        return VolumeFiles.IsDamage(error)
            ? ReconnectReading.AfterThePull(divergence, new FileMap([], Damaged: true, []))
            : ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack, divergence);
    }

    /// <summary>Makes the device answer again, and waits until Windows shows its disk.</summary>
    /// <returns>False when Windows does not show it. The device is away again then, and can be put back once more.</returns>
    public static bool PutBack(IscsiDevice device, VplScsiTarget target)
    {
        // The thread that asked Windows whether the device had gone must not be asking while it comes back.
        target.Disarm();

        if (!device.Arming.WaitUntilStopped())
        {
            return false;
        }

        // A device that lost its power lost whatever it had not written down.
        device.Disk?.LoseWhatWasGivenUp();
        target.Presence.Return();

        int number = StorageRescan.Ask() ? AttachWait.ForOurDrive(device.Drive.Serial, AttachWait.ReturnTimeout) : -1;

        if (number < 0)
        {
            target.Presence.Leave();
            return false;
        }

        device.FoundAgainAt(number);
        return true;
    }
}
