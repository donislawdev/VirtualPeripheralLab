using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Carries out the check after reconnecting on one device of ours - ADR-75.</summary>
/// <remarks>
/// 🔴 A DISMOUNT STANDS FOR PULLING THE DEVICE OUT AND PUTTING IT BACK. Windows then reads the volume from
/// the medium again and shows what is really on it, which its own cache hides until then. Measured
/// 2026-12-23: the method agreed with the content of every file read before and after on 33 arms of 33, and
/// the device was let go of after it every time.
///
/// 🔴 NOTHING IS DISMOUNTED WHEN NOTHING COULD HAVE BEEN LOST. A healthy device holds what it was given, so
/// the step costs a flush there and nothing else.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class ReconnectCheck
{
    public static ReconnectReading Of(IscsiDevice device, CancellationToken stop)
    {
        MediumDivergence? divergence = null;

        try
        {
            stop.ThrowIfCancellationRequested();

            if (device.Target is { Presence.IsGone: true } gone)
            {
                return PulledDevice.PutBackAndRead(device, gone, stop);
            }

            // The last fault went with the evidence, and what it did to the disk itself goes here.
            bool faultsAreOff = device.Arming.LetTheMediumTakeWrites(device.Target);
            string? volume = device.Volume;
            bool written = volume is null || WindowsVolume.Flush(volume, device.Drive.Serial);
            divergence = device.Divergence;

            if (divergence is null)
            {
                return ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack);
            }

            if (written && !SomethingMayBeLost(device, divergence))
            {
                return ReconnectReading.NotNeeded;
            }

            if (volume is null)
            {
                return ReconnectReading.NotMade(MediumCheckReason.NoFileSystem, divergence);
            }

            return faultsAreOff
                ? Compare(device, volume, divergence, stop)
                : ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack, divergence);
        }
        catch (OperationCanceledException)
        {
            // Said in the log and in the report as the reason the check was not made.
            return ReconnectReading.NotMade(MediumCheckReason.RunInterrupted, divergence);
        }
    }

    /// <summary>
    /// Whether the device gave anything up. A volume that could not be written out is asked about before this:
    /// what is still in Windows' memory then is known to nobody.
    /// </summary>
    /// <remarks>
    /// 🔴 A REFUSED WRITE IS ENOUGH, even when the register is empty. Windows gives up on what depended on it
    /// without sending it, so the device never hears about that loss - measured 2026-12-23, a FAT32 folder
    /// unreadable with nothing in the register.
    /// </remarks>
    private static bool SomethingMayBeLost(IscsiDevice device, MediumDivergence divergence) =>
        divergence.Sectors.Count > 0
        || !divergence.Complete
        || device.Target is { RefusedOperations: > 0 }
        || device.Arming.MediumMayBeProtected;

    private static ReconnectReading Compare(
        IscsiDevice device, string volume, MediumDivergence divergence, CancellationToken stop)
    {
        string serial = device.Drive.Serial;

        if (WindowsVolume.PlacementOf(volume, serial, divergence.BytesPerSector, out _) is not { } placement)
        {
            return ReconnectReading.NotMade(MediumCheckReason.NoFileSystem, divergence);
        }

        FileMap before = VolumeFiles.Read(volume, placement, stop);

        // 🔴 AFTER THE FIRST MAP AND BEFORE THE DISMOUNT. The first map is what a person saw with the device
        // plugged in, held bytes included. From here on the medium is all there is.
        device.Disk?.LoseWhatWasGivenUp();

        if (!WindowsVolume.Dismount(volume, serial))
        {
            return ReconnectReading.NotMade(MediumCheckReason.VolumeDidNotComeBack, divergence);
        }

        // Read again: what Windows wrote out on the way to the dismount may have mended a place, or lost one.
        divergence = device.Divergence ?? divergence;

        // Asked again as well: the volume that comes back is the one on the medium now.
        ClusterPlacement? now = WindowsVolume.PlacementOf(volume, serial, divergence.BytesPerSector, out int error);
        FileMap? damaged = VolumeFiles.IsDamage(error) ? new FileMap([], Damaged: true, []) : null;
        FileMap? after = now is { } known ? VolumeFiles.Read(volume, known, stop) : damaged;

        return new ReconnectReading(
            Needed: true, divergence, before, after, after is null ? [MediumCheckReason.VolumeDidNotComeBack] : []);
    }
}
