using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>The folder of the person's own disk that one device is mounted in, from settling it to putting it back - ADR-64.</summary>
/// <remarks>
/// One per attempt to create a device. It remembers what THIS attempt did - made the folder, mounted
/// the device in it - because that is the only thing it may undo.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class DeviceMountFolder
{
    /// <summary>The folder, full and without a trailing separator, or null while there is none.</summary>
    private string? _folder;

    /// <summary>Whether this attempt created the folder, which is the only reason it may remove it.</summary>
    private bool _created;

    /// <summary>Whether this attempt mounted the device in the folder, which is the only reason it unmounts.</summary>
    private bool _mounted;

    /// <summary>The storage provider's status for mounting in the folder, or null when nothing was asked.</summary>
    public uint? LastStatus { get; private set; }

    /// <summary>Where the device is mounted, read back from the partition, or null.</summary>
    /// <remarks>Never echoed from the profile: the mount can have failed.</remarks>
    public string? ReadBack(OurDrive drive) =>
        _folder is { } folder && drive.Appeared && WindowsStorage.CarriesMountPath(drive, folder)
            ? folder
            : null;

    /// <summary>Makes the named folder ready for the device, or says why it cannot be - ADR-64.</summary>
    /// <remarks>
    /// The owner's decisions of 2026-11-30, one per state. A missing folder is created (its parent
    /// must exist, so a typo cannot grow a tree) and removed afterwards. A dead mount point - what a
    /// run that never released leaves, which Windows would otherwise fill with the next device of the
    /// same identity - is cleared and said. Everything else that is not an empty plain folder is
    /// refused, because each of them belongs to something this run did not make.
    /// </remarks>
    /// <param name="notes">Where a leftover that was cleared on the way is named.</param>
    /// <returns>A refusal key, or null when the folder is ready.</returns>
    public string? Settle(string wanted, List<string> notes)
    {
        string folder;

        try
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(wanted));
        }
        catch (Exception unreadable) when (unreadable is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive;
        }

        if (RefusalOf(folder, notes) is { } refusal)
        {
            return refusal;
        }

        _folder = folder;
        return null;
    }

    /// <summary>Why this folder cannot take the device, or null once it is an empty plain folder.</summary>
    private string? RefusalOf(string folder, List<string> notes) => MountFolders.Inspect(folder) switch
    {
        MountFolderState.EmptyFolder => null,
        MountFolderState.Missing => Create(folder),
        MountFolderState.DeadMountPoint => ClearTheLeftover(folder, notes),
        MountFolderState.FolderWithContent => AdapterMessageKeys.MountFolderNotEmpty,
        MountFolderState.LiveMountPoint => AdapterMessageKeys.MountFolderInUse,
        MountFolderState.ParentMissing => AdapterMessageKeys.MountFolderParentMissing,
        MountFolderState.NotAPlainFolder => AdapterMessageKeys.MountFolderNotAPlainFolder,
        _ => AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive,
    };

    private string? Create(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            _created = true;
            return null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return AdapterMessageKeys.MountFolderNotCreated;
        }
    }

    private static string? ClearTheLeftover(string folder, List<string> notes)
    {
        if (!MountFolders.ClearDeadMountPoint(folder) || MountFolders.Inspect(folder) != MountFolderState.EmptyFolder)
        {
            return AdapterMessageKeys.MountFolderLeftoverNotCleared;
        }

        notes.Add(AdapterMessageKeys.MountFolderLeftoverCleared);
        return null;
    }

    /// <summary>Mounts the device in the settled folder. True as well when no folder was asked for.</summary>
    public bool Mount(OurDrive drive)
    {
        if (_folder is not { } folder)
        {
            return true;
        }

        LastStatus = WindowsStorage.AddMountPath(drive, folder);
        _mounted = LastStatus == 0;
        return _mounted;
    }

    /// <summary>Takes the mount away while the partition is still there to ask.</summary>
    /// <remarks>
    /// Measured in tools/sondy/m1-mountpath: a volume that leaves with its mount point in place leaves
    /// a dead mount point in the folder, and Windows mounts the same volume there again when it returns
    /// - which for our removable device, whose identity Windows remembers (ADR-44), is the next run. A
    /// removal that fails here is caught again after the logout, in <see cref="PutBack"/>.
    /// </remarks>
    public void Unmount(OurDrive drive)
    {
        if (_mounted && _folder is { } folder && drive.Appeared)
        {
            WindowsStorage.RemoveMountPath(drive, folder);
            _mounted = false;
        }
    }

    /// <summary>Leaves the folder as the run found it, or says what is still there - ADR-64.</summary>
    /// <remarks>
    /// Runs after the session is logged out, so a mount the partition could not take back has become
    /// a dead mount point by now and is cleared the way a leftover from an earlier run is. The folder
    /// is removed only when this run created it and it is empty and plain again. Anything written
    /// into it in the meantime stays where it is, and that is said rather than deleted.
    /// </remarks>
    /// <returns>What is still there, by key. Empty when no folder was settled.</returns>
    public IReadOnlyList<string> PutBack()
    {
        if (_folder is not { } folder)
        {
            return [];
        }

        _folder = null;

        // A folder this attempt did not make stays. One that is already gone has nothing to say.
        return MountFolders.Inspect(folder) switch
        {
            MountFolderState.LiveMountPoint => [AdapterMessageKeys.MountPointLeftInFolder],
            MountFolderState.DeadMountPoint when !MountFolders.ClearDeadMountPoint(folder) =>
                [AdapterMessageKeys.MountPointLeftInFolder],
            _ => _created && !RemovedOrGone(folder) ? [AdapterMessageKeys.MountFolderNotRemoved] : [],
        };
    }

    /// <summary>Removes the folder this attempt made, if it is empty and plain again.</summary>
    private static bool RemovedOrGone(string folder)
    {
        MountFolderState state = MountFolders.Inspect(folder);

        if (state != MountFolderState.EmptyFolder)
        {
            return state == MountFolderState.Missing;
        }

        try
        {
            Directory.Delete(folder);
            return true;
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
