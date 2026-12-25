using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Translation keys this adapter emits. Never sentences.</summary>
public static class AdapterMessageKeys
{
    /// <summary>Asked to create a second device on an executor already holding one.</summary>
    /// <remarks>
    /// Its own key rather than a general failure, because the repair is different from
    /// every other one here: nothing is wrong with the scenario or with the machine, and
    /// the caller has to release what it holds before asking again.
    /// </remarks>
    public const string ExecutorAlreadyHolds = "error.device.executorAlreadyHolds";

    public const string AdministratorRequired = "error.device.administratorRequired";

    // PropertiesMissingForCreation moved to DeviceRefusalKeys in the core in A4a, with the same
    // value: the decision it names is the core's, and the use case that refuses before
    // creating anything has no reference to this adapter.
    public const string InitiatorServiceUnavailable = "error.device.initiatorServiceUnavailable";
    public const string PortUnavailable = "error.device.portUnavailable";
    public const string DeviceNeverAppeared = "error.device.neverAppeared";
    public const string DeviceNotHeld = "error.device.notHeldByThisRun";
    public const string DeviceStillAttached = "error.device.stillAttachedAfterRelease";

    /// <summary>The disk is gone, and Windows would not say whether its iSCSI session is too - OBS-130.</summary>
    public const string ReleaseNotConfirmed = "error.device.releaseNotConfirmed";
    public const string WriteFailed = "error.device.writeFailed";
    public const string ReadFailed = "error.device.readFailed";
    public const string FileSystemNotCreated = "error.device.fileSystemNotCreated";

    /// <summary>The letter the scenario named is held by something else.</summary>
    public const string DriveLetterAlreadyInUse = "error.device.driveLetterAlreadyInUse";

    /// <summary>The storage layer does not accept that as a letter at all.</summary>
    public const string DriveLetterNotValid = "error.device.driveLetterNotValid";

    /// <summary>This process may not assign access paths.</summary>
    public const string DriveLetterAccessDenied = "error.device.driveLetterAccessDenied";

    /// <summary>The partition to attach a letter to could not be found.</summary>
    public const string DriveLetterPartitionMissing = "error.device.driveLetterPartitionMissing";

    /// <summary>The assignment failed for a reason the provider did not name.</summary>
    public const string DriveLetterNotAssigned = "error.device.driveLetterNotAssigned";

    /// <summary>W18: Windows gave a none device a letter, and it would not come off.</summary>
    /// <remarks>A note rather than a failure - SettleTheDriveLetter says why.</remarks>
    public const string DriveLetterNotRemoved = "device.driveLetterNotRemoved";
    public const string FileSystemDiffers = "device.fileSystemDiffers";
    /// <summary>The system did not adopt the partition layout that was written.</summary>
    public const string LayoutNotAdopted = "device.layoutNotAdopted";

    /// <summary>ADR-35: backable in principle, not backable on this machine.</summary>
    public const string DeviceTooLargeForThisMachine = "error.device.tooLargeForThisMachine";

    /// <summary>Creating ended with an exception rather than an answer, and was taken down.</summary>
    /// <remarks>
    /// Not the interface's "gui.create.threw", which is the screen's own sentence for an
    /// exception that escaped this method. This one says the method caught it and undid
    /// what the attempt had built, so the person learns that the machine was looked after.
    /// </remarks>
    public const string CreationThrew = "error.device.creationThrew";

    /// <summary>The teardown after a creation that threw did not finish.</summary>
    /// <remarks>
    /// A residue rather than a failure key, because it travels beside CreationThrew and
    /// names what may still be on the machine. Nobody can say which steps of a teardown
    /// stopped halfway had happened, so it says "may" and nothing more confident.
    /// </remarks>
    public const string CreationCleanupIncomplete = "device.creationCleanupIncomplete";

    // ----- the folder the device is mounted in, ADR-64 ---------------------------------------------

    /// <summary>The folder is not on a local fixed NTFS drive, the only kind Windows mounts a volume in a folder of.</summary>
    public const string MountFolderNotOnALocalNtfsDrive = "error.device.mountFolderNotLocalNtfs";

    /// <summary>The folder holds files, and mounting would hide them.</summary>
    public const string MountFolderNotEmpty = "error.device.mountFolderNotEmpty";

    /// <summary>Another volume is mounted in the folder right now.</summary>
    public const string MountFolderInUse = "error.device.mountFolderInUse";

    /// <summary>Neither the folder nor its parent exists, and only the last level is ever created.</summary>
    public const string MountFolderParentMissing = "error.device.mountFolderParentMissing";

    /// <summary>The name is a junction, a link or a file rather than a plain folder.</summary>
    public const string MountFolderNotAPlainFolder = "error.device.mountFolderNotAPlainFolder";

    /// <summary>The missing folder could not be created.</summary>
    public const string MountFolderNotCreated = "error.device.mountFolderNotCreated";

    /// <summary>A dead mount point was in the folder and could not be cleared.</summary>
    public const string MountFolderLeftoverNotCleared = "error.device.mountFolderLeftoverNotCleared";

    /// <summary>A dead mount point left by an earlier run was cleared before mounting. A note, not a failure.</summary>
    public const string MountFolderLeftoverCleared = "device.mountFolderLeftoverCleared";

    /// <summary>The system would not mount the device in the folder.</summary>
    public const string MountPathNotAdded = "error.device.mountPathNotAdded";

    /// <summary>After the release a mount point is still in the folder.</summary>
    public const string MountPointLeftInFolder = "device.mountPointLeftInFolder";

    /// <summary>The folder this run created was not removed, because something is in it or it would not go.</summary>
    public const string MountFolderNotRemoved = "device.mountFolderNotRemoved";

    public const string LeftoverDeviceFound = "device.leftoverFound";

    /// <summary>An interrupted run had left its device behind, and it is gone now - ADR-69.</summary>
    public const string EarlierDeviceRemoved = "device.earlierDeviceRemoved";
    public const string TargetEntryRemains = "device.targetEntryRemains";
    public const string InitiatorServiceLeftRunning = "device.initiatorServiceLeftRunning";

    /// <summary>The disk stayed read only, which breaks every device created afterwards.</summary>
    /// <remarks>
    /// 🔴 THE ONLY RESIDUE HERE THAT OUTLIVES THE MACHINE'S NEXT REBOOT. The other two
    /// go away when the initiator service restarts. This one is remembered by Windows
    /// against a registry key built from the vendor and product strings, which are
    /// constants, so it is handed to every device this product creates from then on.
    /// Measured as the cause of OBS-49.
    /// </remarks>
    public const string MediumLeftProtected = "device.mediumLeftProtected";

    /// <summary>The scenario asked for a fault this version cannot inject.</summary>
    /// <remarks>
    /// Its own key rather than a general failure, because the two read differently to
    /// the person holding the report: this one says the tool is not there yet, and
    /// saying it plainly is the difference between an honest gap and a broken run.
    /// </remarks>
    public const string FaultNotSupported = "error.device.faultNotSupported";

    /// <summary>Asked to inject a fault before any device existed.</summary>
    public const string NoDeviceToFault = "error.device.noDeviceToFault";

    /// <summary>The fault is one this version injects, and this device gives it nowhere to act.</summary>
    /// <remarks>
    /// Separate from FaultNotSupported, because the two send the reader somewhere
    /// different: that one says the tool cannot do it at all, this one says the tool
    /// can and this particular device is too small to hold the range it would touch.
    /// One message for both would be true and useless.
    /// </remarks>
    public const string FaultHasNowhereToBite = "error.device.faultHasNowhereToBite";

    /// <summary>The write back cache the schedule needs could not be allocated.</summary>
    /// <remarks>
    /// A third reason beside the two above, and again a different repair: the tool can
    /// inject the fault and the device is not too small - the MACHINE is, because the
    /// cache is a shadow the size of the medium. Reported before anybody is handed the
    /// device, which is the whole reason it is allocated when the schedule arrives.
    /// </remarks>
    public const string WriteBackCacheNotAllocatable = "error.device.writeBackCacheNotAllocatable";

    /// <summary>The flush request the proof sent could not be delivered.</summary>
    public const string FlushFailed = "error.device.flushFailed";

    /// <summary>The system would not hold the medium as read only, so the fault is not armed.</summary>
    /// <remarks>
    /// 🔴 REPORTED RATHER THAN ASSUMED, and the whole point of the key is that arming
    /// write-protect is the one injection with a step that can fail on its own. Setting
    /// the disk attribute talks to the storage service, which can refuse or be
    /// unreachable - and a run that went on to say the fault was armed would be
    /// describing the request rather than the result.
    ///
    /// Its own key rather than reusing the one about having nowhere to bite: that one
    /// says the device is too small for the fault, this one says the system declined.
    /// They send a reader to opposite places.
    /// </remarks>
    public const string MediumCouldNotBeProtected = "error.device.mediumCouldNotBeProtected";

    /// <summary>no-space found no volume on this run's device to fill, so it is not armed.</summary>
    /// <remarks>
    /// The timeline refuses no-space on a device without a file system, so reaching this means
    /// the volume went away or could not be found by this run's serial - a different repair
    /// from the one below, which is why it is its own sentence.
    /// </remarks>
    public const string VolumeToFillNotFound = "error.device.volumeToFillNotFound";

    /// <summary>The ballast could not be laid or the volume would not stay full, so no-space is not armed.</summary>
    /// <remarks>
    /// ADR-65: the free space could not be read, the ballast file could not be created (one of
    /// that name was already there), the allocation was refused for a reason other than the
    /// volume filling up, or the volume kept changing faster than the allocation could follow.
    /// </remarks>
    public const string VolumeCouldNotBeFilled = "error.device.volumeCouldNotBeFilled";

    /// <summary>The device went away and Windows still listed its disk, so abrupt-disconnect did not take place.</summary>
    /// <remarks>
    /// ADR-76. Windows could not be asked to look at its disks again, or it was asked and kept the disk
    /// longer than <see cref="DiskRemoval"/> waits. The device answers nothing by then, so an
    /// application may have met errors a pulled out device does not give.
    /// </remarks>
    public const string DiskStayedAfterTheDeviceWent = "error.device.diskStayedAfterTheDeviceWent";

    /// <summary>A fault was asked for while the device was pulled out.</summary>
    public const string DeviceIsPulledOut = "error.device.deviceIsPulledOut";

    /// <summary>The device answers again and Windows does not show it, so it was taken away once more.</summary>
    public const string DeviceDidNotComeBack = "error.device.deviceDidNotComeBack";

    /// <summary>The last request is still inside a call to Windows, so nothing else was started on top of it.</summary>
    public const string LastChangeStillUnderWay = "error.device.lastChangeStillUnderWay";

    /// <summary>Windows would not take the read only state off the disk, so nothing can be written to it yet.</summary>
    public const string MediumStayedProtected = "error.device.mediumStayedProtected";

    /// <summary>The sentence for a deferred switch whose system call threw, by the fault it owed.</summary>
    /// <remarks>
    /// Asked by the fault rather than fixed, because the loop that catches the throw serves several
    /// faults and a write-protect sentence about a volume that would not fill sends the reader to
    /// the wrong place.
    /// </remarks>
    public static string DeferredArmingFailed(FaultKind owed) => owed switch
    {
        FaultKind.NoSpace => VolumeCouldNotBeFilled,
        FaultKind.AbruptDisconnect => DiskStayedAfterTheDeviceWent,
        _ => MediumCouldNotBeProtected,
    };
}
