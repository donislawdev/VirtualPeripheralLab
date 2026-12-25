namespace Vpl.Core.Devices;

/// <summary>
/// What a device executor measured about the device it built and holds.
/// </summary>
/// <remarks>
/// 🔴 A PORT OF ITS OWN BESIDE IDeviceExecutor, NOT A WIDER IDeviceExecutor - A4a,
/// architecture 1d. Everything on the executor port goes through GuardedDeviceExecutor,
/// which is where inviolable rule 17 is enforced, and widening that port would make the
/// guard forward a dozen readings it has nothing to judge. A reading writes nothing, so it
/// needs no guard, and ADR-17 keeps the executor port exactly as it was.
///
/// ⚠️ EVERY ONE OF THESE IS READ BEFORE THE RELEASE, and the reason is the same one the
/// fault counters give. Releasing tears the device down, after which the letter is gone,
/// the volume is gone and the highest sector answers -1 - which reads as "nothing was ever
/// written" about a device that was written to all run.
///
/// ⚠️ ONE EXCEPTION, <see cref="MediumDivergence"/>, which is worth most after the release and says so itself.
///
/// NAMED WITHOUT A TECHNOLOGY on purpose, as the executor port is. What the iSCSI adapter
/// calls its initiator transcript is, to a use case, simply what the system said while the
/// device was being created.
/// </remarks>
public interface IDeviceReadings
{
    /// <summary>The letter the partition carries, read from the partition, or null.</summary>
    char? AssignedDriveLetter { get; }

    /// <summary>The folder the partition is mounted in, read from the partition, or null - ADR-64.</summary>
    string? MountPath { get; }

    /// <summary>The kernel's name of the volume (\Device\HarddiskVolumeN), or null when the device has none.</summary>
    /// <remarks>
    /// What the input-output monitor recognises our files by (ADR-62). The kernel names a file by
    /// its volume, so one opened through the letter and one opened through the folder carry the
    /// same name - measured by probe a4b2 on 2026-12-09.
    /// </remarks>
    string? VolumeDeviceName { get; }

    /// <summary>The highest sector a write landed in, or -1 when none did.</summary>
    long HighestSectorWritten { get; }

    /// <summary>Where the medium does not hold the last bytes it was sent, or null when there never was a device.</summary>
    /// <remarks>
    /// 🔴 READ IT AFTER THE RELEASE. While the volume is mounted Windows still holds writes of its own to
    /// send, and one of them may put back what a fault refused. The dismount sends all of them, and what
    /// differs after it is lost for good. Until then the answer is the state right now.
    /// </remarks>
    MediumDivergence? MediumDivergence { get; }

    /// <summary>The file system read back from the volume, never echoed from the request.</summary>
    string? CreatedFileSystem { get; }

    /// <summary>The layout as the system reports it, measured once while the device was up.</summary>
    ObservedLayout ObservedLayout { get; }

    /// <summary>
    /// Whether the system adopted the layout planned for these properties, or null when it
    /// could not be asked.
    /// </summary>
    /// <remarks>
    /// A method rather than a value because the plan it is compared with belongs to the caller,
    /// and the comparison belongs to the code that wrote the partition table.
    /// </remarks>
    bool? LayoutAdopted(DeviceProperties planned);

    /// <summary>The storage provider's status for the last letter assignment, or null.</summary>
    uint? LastDriveLetterStatus { get; }

    /// <summary>The storage provider's status for the last letter removal, or null.</summary>
    uint? LastDriveLetterRemovalStatus { get; }

    /// <summary>What the system itself said while the device was being created. Empty when nothing.</summary>
    string CreationTranscript { get; }

    /// <summary>The exception creation caught and undid, or null - with its stack, for a report.</summary>
    Exception? CreationFailure { get; }

    /// <summary>
    /// How many bytes have been read from the device since it was made, Windows' own reading included. For a person
    /// watching a session: no scenario depends on it.
    /// </summary>
    long MediumBytesRead { get; }
}
