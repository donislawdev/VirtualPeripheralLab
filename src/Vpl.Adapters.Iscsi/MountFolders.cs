using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Iscsi;

/// <summary>What a folder named for the device is, before anything is created in it - ADR-64.</summary>
public enum MountFolderState
{
    /// <summary>Not there, and its parent is: the run creates it and removes it afterwards.</summary>
    Missing,

    /// <summary>A plain folder with nothing in it: the device is mounted there and the folder stays.</summary>
    EmptyFolder,

    /// <summary>A plain folder holding files. Mounting would hide them, so it is refused.</summary>
    FolderWithContent,

    /// <summary>Somebody's volume is mounted there right now. Not ours to take, so it is refused.</summary>
    LiveMountPoint,

    /// <summary>A mount point whose volume is gone - what a run that never released leaves. Cleared and said.</summary>
    DeadMountPoint,

    /// <summary>A junction, a symbolic link or a file. Not a folder this tool may mount anything in.</summary>
    NotAPlainFolder,

    /// <summary>Neither the folder nor its parent exists. Only the last level is ever created.</summary>
    ParentMissing,

    /// <summary>The drive is not a local fixed NTFS drive - a share, removable media, FAT, or not ready.</summary>
    NotOnALocalNtfsDrive,
}

/// <summary>The facts about a mount folder the system gives, gathered before any decision.</summary>
/// <param name="DriveIsLocalNtfs">The drive is fixed, ready and formatted NTFS, the only kind Windows mounts a volume in a folder of.</param>
/// <param name="Exists">Something is there under that name, a link included, followed or not.</param>
/// <param name="ParentExists">The folder one level up is there.</param>
/// <param name="IsDirectory">It is a folder or a link to one rather than a file.</param>
/// <param name="IsReparsePoint">It is a junction, a link or a mount point rather than a plain folder.</param>
/// <param name="IsVolumeMountPoint">The reparse data names a volume, \??\Volume{...}, the way a volume mount point does and a junction does not.</param>
/// <param name="VolumeIsPresent">Windows lists the volume the mount point names among the volumes present now, or could not say.</param>
/// <param name="HasEntries">Listing it finds anything at all, hidden and system entries included.</param>
public readonly record struct MountFolderFacts(
    bool DriveIsLocalNtfs,
    bool Exists,
    bool ParentExists,
    bool IsDirectory,
    bool IsReparsePoint,
    bool IsVolumeMountPoint,
    bool VolumeIsPresent,
    bool HasEntries);

/// <summary>Looks at a folder named for the device and clears a dead mount point in it - ADR-64.</summary>
/// <remarks>
/// 🔴 MEASURED BEFORE IT WAS WRITTEN, tools/sondy/m1-mountpath on `test` (VHDX, 2026-11-30), the same
/// for NTFS, exFAT and FAT32 volumes: a missing folder is refused by the system with code 8, a folder
/// holding a file is refused as "already in use" and the file is untouched, and mounting works with
/// and without a trailing separator. A volume that goes away without its mount point being removed
/// leaves a mount point in the folder that cannot even be listed - and 🔴 WHEN THE SAME VOLUME COMES
/// BACK, WINDOWS MOUNTS IT THERE AGAIN BY ITSELF. Our removable device keeps its identity between runs
/// (ADR-44), so one run that never released would tie every later device to that folder. mountvol /D
/// on the dead mount point, with no disk present, cleared it and it did not come back.
///
/// 🔴 LIVE AND DEAD ARE TOLD APART BY THE LIST OF VOLUMES, NOT BY THE NAME - measured on `test`
/// (tools/sondy/m1-mountpath/sonda-zywy-martwy.ps1, 2026-11-30). Asking a dead mount point for its
/// volume name still succeeds, because the mount manager remembers volumes that have gone. What
/// changes when the volume leaves is that FindFirstVolume/FindNextVolume stop listing it (its device
/// cannot be opened and the folder cannot be listed either). When it comes back, it is listed again.
///
/// The decision is a pure function of facts, so every state can be tested without a volume. Only
/// gathering the facts and clearing a dead mount point touch the machine.
///
/// ⚠️ NEVER FOLLOWS A LINK. Every look at the folder opens the link itself rather than what it points
/// to, so a junction to somebody's documents is reported as a junction and nothing behind it is read.
/// </remarks>
internal static class MountFolders
{
    /// <summary>What the folder is, from the facts. The order of the questions is the order of the refusals.</summary>
    public static MountFolderState Classify(MountFolderFacts facts)
    {
        if (!facts.DriveIsLocalNtfs)
        {
            return MountFolderState.NotOnALocalNtfsDrive;
        }

        if (!facts.Exists)
        {
            return facts.ParentExists ? MountFolderState.Missing : MountFolderState.ParentMissing;
        }

        if (!facts.IsDirectory)
        {
            return MountFolderState.NotAPlainFolder;
        }

        if (facts.IsReparsePoint)
        {
            if (!facts.IsVolumeMountPoint)
            {
                return MountFolderState.NotAPlainFolder;
            }

            return facts.VolumeIsPresent ? MountFolderState.LiveMountPoint : MountFolderState.DeadMountPoint;
        }

        return facts.HasEntries ? MountFolderState.FolderWithContent : MountFolderState.EmptyFolder;
    }

    /// <summary>Looks at the folder on this machine.</summary>
    public static MountFolderState Inspect(string folder) => Classify(FactsAbout(folder));

    /// <summary>The facts, asked without following any link and without opening anything on a share.</summary>
    /// <remarks>
    /// The drive is asked first and nothing else is asked when it is not a local NTFS drive: the
    /// profile has already refused a share by the shape of its path, and a mapped network letter is
    /// recognised here by its drive type before any file on it is opened (threat model 5a).
    /// </remarks>
    internal static MountFolderFacts FactsAbout(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        if (!IsALocalNtfsDrive(full))
        {
            return default;
        }

        string? parent = Path.GetDirectoryName(full);
        bool parentExists = parent is not null && Directory.Exists(parent);

        // Both ask for the attributes of the name itself, which GetFileAttributesEx answers without
        // following a reparse point - so a dead mount point and a broken link count as there.
        if (!Directory.Exists(full) && !File.Exists(full))
        {
            return new MountFolderFacts(true, false, parentExists, false, false, false, false, false);
        }

        FileAttributes attributes = File.GetAttributes(full);
        bool isDirectory = attributes.HasFlag(FileAttributes.Directory);
        bool isReparse = attributes.HasFlag(FileAttributes.ReparsePoint);

        if (!isDirectory)
        {
            return new MountFolderFacts(true, true, parentExists, false, isReparse, false, false, true);
        }

        if (isReparse)
        {
            string? volume = VolumeNamedBy(full);
            bool present = volume is not null && !IsGone(volume, PresentVolumes());
            return new MountFolderFacts(true, true, parentExists, true, true, volume is not null, present, false);
        }

        bool hasEntries = Directory.EnumerateFileSystemEntries(full).Any();
        return new MountFolderFacts(true, true, parentExists, true, false, false, false, hasEntries);
    }

    /// <summary>Removes the mount point in a folder whose volume is gone, the way mountvol /D does.</summary>
    /// <returns>Whether the folder is a plain folder afterwards.</returns>
    public static bool ClearDeadMountPoint(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        if (!DeleteVolumeMountPointW(full + Path.DirectorySeparatorChar))
        {
            return false;
        }

        return !File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint);
    }

    /// <summary>Whether the volume is certainly gone: the list of volumes present was read in full and it is not on it.</summary>
    /// <remarks>
    /// 🔴 A LIST THAT COULD NOT BE READ COUNTS AS "STILL THERE". Gone leads to clearing the mount point,
    /// and clearing a live one would take somebody's volume out of their folder. Not knowing leads to
    /// a refusal that names the folder, which costs the person one look.
    /// </remarks>
    internal static bool IsGone(string volume, IReadOnlyCollection<string>? present) =>
        present is not null && !present.Contains(WithTrailingSeparator(volume), StringComparer.OrdinalIgnoreCase);

    /// <summary>The volume name a mount point's substitute name gives, \\?\Volume{...}\, or null for anything else.</summary>
    /// <remarks>
    /// A junction and a volume mount point share the reparse tag. What tells them apart is the
    /// substitute name: \??\Volume{...}\ for a volume, \??\C:\... for a junction.
    /// </remarks>
    internal static string? VolumeFromSubstitute(string substitute)
    {
        const string NtPrefix = @"\??\";

        if (!substitute.StartsWith(NtPrefix + "Volume{", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return WithTrailingSeparator(@"\\?\" + substitute[NtPrefix.Length..]);
    }

    private static string WithTrailingSeparator(string volume) =>
        volume.EndsWith('\\') ? volume : volume + '\\';

    /// <summary>Every volume Windows lists as present now, or null when the list could not be read in full.</summary>
    /// <remarks>Reads the list only - no volume, live or gone, is opened to decide.</remarks>
    internal static List<string>? PresentVolumes()
    {
        var name = new StringBuilder(MaxVolumeName);
        IntPtr search = FindFirstVolumeW(name, name.Capacity);

        if (search == InvalidHandle)
        {
            return null;
        }

        try
        {
            var volumes = new List<string>();

            while (true)
            {
                volumes.Add(name.ToString());
                name.Clear();

                if (!FindNextVolumeW(search, name, name.Capacity))
                {
                    return Marshal.GetLastWin32Error() == NoMoreFiles ? volumes : null;
                }
            }
        }
        finally
        {
            FindVolumeClose(search);
        }
    }

    private static bool IsALocalNtfsDrive(string full)
    {
        string? root = Path.GetPathRoot(full);

        if (root is null || root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var drive = new DriveInfo(root);

            // DriveType first: it is answered without touching the drive, and a network letter
            // stops here before anything on it is asked.
            return drive.DriveType == DriveType.Fixed
                && drive.IsReady
                && string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception unreadable) when (unreadable is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The volume the reparse data of this folder names, or null when it names a folder or nothing.</summary>
    /// <remarks>
    /// Read with the link opened as itself (FILE_FLAG_OPEN_REPARSE_POINT), so nothing behind it is
    /// touched. The volume comes from the reparse data rather than from asking the mount manager,
    /// which answers for a volume that has gone as readily as for one that is there.
    /// </remarks>
    private static string? VolumeNamedBy(string folder)
    {
        using SafeFileHandle handle = CreateFileW(
            folder, 0, FileShareAll, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);

        if (handle.IsInvalid)
        {
            return null;
        }

        byte[] buffer = new byte[16 * 1024];

        if (!DeviceIoControl(handle, GetReparsePoint, IntPtr.Zero, 0, buffer, buffer.Length, out int returned, IntPtr.Zero)
            || returned < 16)
        {
            return null;
        }

        uint tag = BitConverter.ToUInt32(buffer, 0);
        if (tag != MountPointTag)
        {
            return null;
        }

        int offset = BitConverter.ToUInt16(buffer, 8);
        int length = BitConverter.ToUInt16(buffer, 10);

        if (16 + offset + length > returned)
        {
            return null;
        }

        return VolumeFromSubstitute(Encoding.Unicode.GetString(buffer, 16 + offset, length));
    }

    private const uint FileShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint GetReparsePoint = 0x000900A8;
    private const uint MountPointTag = 0xA0000003;
    private const int MaxVolumeName = 64;
    private const int NoMoreFiles = 18;
    private static readonly IntPtr InvalidHandle = new(-1);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint controlCode, IntPtr inBuffer, int inBufferSize,
        byte[] outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolumeW(StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextVolumeW(IntPtr findVolume, StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindVolumeClose(IntPtr findVolume);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteVolumeMountPointW(string mountPoint);
}
