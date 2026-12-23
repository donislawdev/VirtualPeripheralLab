using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Vpl.Adapters.Iscsi;

/// <summary>Finds the volume on this run's disk, and acts on it as a whole: writes it out, dismounts it, names it.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsVolume
{
    /// <summary>The error that means an enumeration finished normally.</summary>
    private const int ErrorNoMoreFiles = 18;

    /// <summary>Characters reserved for one volume name.</summary>
    private const int VolumeNameCapacity = 260;

    /// <summary>
    /// Where the first extent begins inside VOLUME_DISK_EXTENTS.
    /// </summary>
    /// <remarks>
    /// 🔴 EIGHT, NOT FOUR, AND THE DIFFERENCE COST A LIVE RUN. The header is one
    /// DWORD, but an extent begins with a DWORD followed by two 64 bit values, so it
    /// aligns to eight and the array starts there. Reading from four returns the
    /// padding, every volume answers zero, and that looks exactly like "no volume is
    /// on our disk".
    /// </remarks>
    private const int FirstExtentOffset = 8;

    /// <summary>Where a single extent keeps the byte of the disk it begins at, counted from its own start.</summary>
    private const int ExtentStartOffset = 8;

    /// <summary>Where a single extent keeps its length, counted from its own start.</summary>
    private const int ExtentLengthOffset = 16;

    /// <summary>Header plus one extent, which is all this asks for.</summary>
    private const int ExtentsBufferBytes = 32;

    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;
    private const uint FsctlDismountVolume = 0x00090020;
    private const uint FsctlGetRetrievalPointerBase = 0x00090234;

    /// <summary>
    /// The volume path for a partition on this physical drive, if there is one.
    /// </summary>
    /// <remarks>
    /// 🔴 A VOLUME PATH RATHER THAN A DRIVE LETTER, and that is measured rather than
    /// stylistic. Windows does NOT give a drive letter to a partition with no file
    /// system on REMOVABLE media - measured 2026-08-23 on the test machine, where the
    /// identical scenario with removable set to false was formatted successfully and
    /// the removable one waited for a letter that never came. Since this product is
    /// about removable media, a letter is not something creation can wait for.
    ///
    /// The volume itself does exist. The same measurement showed the partition
    /// carrying an access path of the form \\?\Volume{...}\ with an empty file
    /// system - so there is something to format, and only the naming was missing.
    ///
    /// Volumes are enumerated and matched by DISK NUMBER through the storage stack,
    /// so a volume belonging to somebody else's disk answers with their number and is
    /// skipped. Nothing here trusts a name, a size or a shape.
    ///
    /// 🔴 AND THE NUMBER ALONE IS NOT ENOUGH - W16. A number our device let go of passes to
    /// the next disk attached, measured 2026-10-28, so a volume is ours only when its own
    /// handle also reports this run's serial (<see cref="DriveIdentity"/>).
    /// </remarks>
    public static string? FindPath(OurDrive drive) =>
        FindPath(drive, out _);

    /// <summary>
    /// The volume path on this drive, and whether looking for it failed outright.
    /// </summary>
    /// <remarks>
    /// 🔴 "NO VOLUME HERE" AND "COULD NOT LOOK" ARE DIFFERENT ANSWERS AND THEY SEND THE
    /// READER SOMEWHERE DIFFERENT. The loop ends the same way for both, so without the
    /// second answer a person whose volume enumeration broke is told the file system was
    /// not created, and goes looking at their scenario.
    ///
    /// The caller that waits also needs it: waiting thirty seconds for a volume to appear
    /// makes sense while volumes can be listed at all, and is pure delay once they cannot.
    /// </remarks>
    public static string? FindPath(OurDrive drive, out bool enumerationFailed)
    {
        enumerationFailed = false;

        // Long enough for the guid form this enumeration returns plus room to spare.
        // A name that does not fit comes back as ERROR_FILENAME_EXCED_RANGE, which the
        // check below reports as a failed enumeration rather than as an absent volume.
        var name = new StringBuilder(VolumeNameCapacity);
        IntPtr search = FindFirstVolumeW(name, name.Capacity);

        // 🔴 BOTH INVALID FORMS, NOT ONLY MINUS ONE. The documented failure value is
        // INVALID_HANDLE_VALUE, and a zero here would have been walked with as if it
        // were a live enumeration.
        if (search == new IntPtr(-1) || search == IntPtr.Zero)
        {
            enumerationFailed = true;
            return null;
        }

        try
        {
            do
            {
                string path = name.ToString();
                if (SitsOnDisk(path, drive))
                {
                    return path;
                }
            }
            while (FindNextVolumeW(search, name, name.Capacity));

            // 🔴 RUNNING OUT OF VOLUMES AND FAILING TO LOOK LOOK IDENTICAL FROM HERE, and
            // they call for opposite repairs. The loop ends the same way for both, so
            // without this the person is told the file system was not created when what
            // really happened is that enumerating volumes broke - and they go looking at
            // their scenario. Anything other than "no more files" is a failure.
            // ⚠️ REPORTED, NEVER THROWN. This method is called by the teardown, and an
            // exception from there abandons the steps that follow - which is the exact
            // defect the teardown was rewritten to remove. A failed enumeration is an
            // answer the caller can act on. A thrown one is a device left attached.
            enumerationFailed = Marshal.GetLastWin32Error() != ErrorNoMoreFiles;
        }
        finally
        {
            FindVolumeClose(search);
        }

        return null;
    }

    /// <summary>The kernel's name of a volume, from the path FindPath gives, or null when the system does not say.</summary>
    /// <remarks>
    /// QueryDosDevice takes the volume's guid name without the \\?\ prefix and the trailing
    /// separator, and answers with the device the kernel names its files by.
    /// </remarks>
    public static string? DeviceNameOf(string volumePath)
    {
        ArgumentNullException.ThrowIfNull(volumePath);

        const string Prefix = @"\\?\";
        string name = volumePath.StartsWith(Prefix, StringComparison.Ordinal) ? volumePath[Prefix.Length..] : volumePath;
        name = name.TrimEnd('\\');

        var target = new char[VolumeNameCapacity];
        uint written = QueryDosDeviceW(name, target, (uint)target.Length);

        if (written == 0)
        {
            return null;
        }

        // A list of strings, each ended by a zero. The first is the device.
        int end = Array.IndexOf(target, '\0');
        return end > 0 ? new string(target, 0, end) : null;
    }

    /// <summary>
    /// Dismounts a volume so the device under it can be released.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED, NOT PRECAUTIONARY. The first live run that successfully created a
    /// file system then reported "released": false - Windows had mounted the new
    /// volume and would not let the device go while it held it. Creating a file
    /// system is exactly what makes releasing harder, so the two belong together.
    ///
    /// A failure here is not fatal and is not reported as a separate complaint: the
    /// release that follows VERIFIES whether the device actually went away, and that
    /// check is the one that tells the truth. Reporting a failed dismount as well
    /// would name the same fact twice.
    ///
    /// 🔴 A FORCED DISMOUNT INVALIDATES EVERY HANDLE OPEN ON THE VOLUME, which makes this the
    /// most dangerous call in the teardown if it lands on the wrong disk - and the teardown
    /// runs after the application, which is the longest a number has to pass to another disk.
    /// So the serial is asked of the handle the dismount then goes through (W16).
    /// </remarks>
    public static bool Dismount(string volumePath, string expectedSerial)
    {
        using SafeFileHandle? handle = OpenOurs(volumePath, expectedSerial);

        return handle is not null
            && DeviceHandle.Control(handle, FsctlDismountVolume, input: null, output: null, out _);
    }

    /// <summary>
    /// Writes everything the file system holds in memory for a volume of ours to the device, now.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED, NOT PRECAUTIONARY - 2026-12-01, the no-space proof on NTFS. Deleting the ballast
    /// right before the teardown left NTFS metadata dirty in the cache, and two releases out of three
    /// failed: the volume vetoed the device's removal on behalf of the System process (Kernel-PnP 225,
    /// MSiSCSI 116), and a minute later the system reported a delayed write of $Mft as lost (Ntfs 50).
    /// FlushFileBuffers on a VOLUME handle writes every file's data and the file system's metadata,
    /// so nothing is left for the lazy writer to hold the volume for.
    ///
    /// 🔴 THE SERIAL IS ASKED OF THE HANDLE THE FLUSH GOES THROUGH, as for the dismount above (W16).
    /// A flush destroys nothing, and it still makes somebody else's disk do work this tool was never
    /// pointed at - inviolable rule 17.
    ///
    /// Reported, never thrown: it runs on the way to a release, and an exception there abandons the
    /// steps that follow.
    /// </remarks>
    /// <returns>Whether the flush reached the volume, false also when the volume is not ours.</returns>
    public static bool Flush(string volumePath, string expectedSerial)
    {
        using SafeFileHandle? handle = OpenOurs(volumePath, expectedSerial);

        return handle is not null && FlushFileBuffers(handle);
    }

    /// <summary>Where the clusters of a volume of ours lie on its device, or null when Windows does not say.</summary>
    /// <remarks>
    /// Asked through documented codes and never read from the volume's own first sector, which each file
    /// system lays out in another way. Compared with that sector 2026-12-23 on exFAT, FAT32 and NTFS: the
    /// same answer every time.
    /// </remarks>
    /// <param name="error">The system's error when the answer is null, zero when the volume is not ours.</param>
    public static ClusterPlacement? PlacementOf(string volumePath, string expectedSerial, int sectorBytes, out int error)
    {
        using SafeFileHandle? handle = OpenOurs(volumePath, expectedSerial, DeviceHandle.Read);
        error = 0;

        if (handle is null)
        {
            return null;
        }

        var extents = new byte[ExtentsBufferBytes];
        var firstCluster = new byte[sizeof(long)];

        // The cluster size first: it makes Windows mount the volume, and says so when there is nothing to mount.
        if (TryReadCluster(volumePath, out long clusterBytes, out long volumeSectorBytes)
            && DeviceHandle.Control(handle, IoctlVolumeGetVolumeDiskExtents, input: null, extents, out _)
            && DeviceHandle.Control(handle, FsctlGetRetrievalPointerBase, input: null, firstCluster, out _))
        {
            return new ClusterPlacement(
                BitConverter.ToInt64(extents, FirstExtentOffset + ExtentStartOffset)
                    + (BitConverter.ToInt64(firstCluster) * volumeSectorBytes),
                clusterBytes,
                sectorBytes);
        }

        error = Marshal.GetLastWin32Error();
        return null;
    }

    /// <summary>How big a cluster and a sector of this volume are, or false when it has no file system Windows can read.</summary>
    /// <param name="volumeRoot">The volume with its trailing separator.</param>
    public static bool TryReadCluster(string volumeRoot, out long clusterBytes, out long sectorBytes)
    {
        bool answered = GetDiskFreeSpaceW(volumeRoot, out uint sectorsPerCluster, out uint bytesPerSector, out _, out _);

        clusterBytes = (long)sectorsPerCluster * bytesPerSector;
        sectorBytes = bytesPerSector;
        return answered && clusterBytes > 0;
    }

    /// <summary>Opens a volume for an operation on the whole of it, or null when it is not ours or will not open.</summary>
    /// <remarks>The serial is asked of the very handle that is returned - W16.</remarks>
    private static SafeFileHandle? OpenOurs(
        string volumePath, string expectedSerial, uint access = DeviceHandle.Read | DeviceHandle.Write)
    {
        string device = volumePath.TrimEnd('\\');
        SafeFileHandle handle = DeviceHandle.Open(device, access);

        if (!handle.IsInvalid && DriveIdentity.IsOurs(DeviceHandle.SerialOf(handle), expectedSerial))
        {
            return handle;
        }

        handle.Dispose();
        return null;
    }

    /// <summary>Whether this volume's storage lives on the given physical drive, and that drive is ours.</summary>
    /// <remarks>
    /// The trailing separator has to come off before opening: the path with it is a
    /// directory, the path without it is the device. Opening the wrong one fails in a
    /// way that reads as "no such volume".
    ///
    /// The serial is asked last and only of a volume that already matched by number, so a
    /// lookup costs one more query rather than one per volume on the machine.
    /// </remarks>
    private static bool SitsOnDisk(string volumePath, OurDrive drive)
    {
        string device = volumePath.TrimEnd('\\');

        using SafeFileHandle handle = DeviceHandle.Open(device, 0);
        if (handle.IsInvalid)
        {
            return false;
        }

        // Room for the header and one extent. One is enough for our devices, which
        // carry a single partition, and asking about the first is the honest limit of
        // the question being asked.
        var buffer = new byte[ExtentsBufferBytes];

        if (!DeviceHandle.Control(handle, IoctlVolumeGetVolumeDiskExtents, input: null, buffer, out _))
        {
            return false;
        }

        uint extentCount = BitConverter.ToUInt32(buffer, 0);
        uint diskNumber = BitConverter.ToUInt32(buffer, FirstExtentOffset);
        long extentLength = BitConverter.ToInt64(buffer, FirstExtentOffset + ExtentLengthOffset);

        // 🔴 A LENGTH OF ZERO IS NOT A VOLUME YET. Measured 2026-08-23: the first
        // volume the system registers for a freshly attached removable device answers
        // with our disk number and an extent of zero bytes at offset zero. The real
        // volume, with the partition's offset and size, appears about a second later.
        // Taking the first answer means formatting something that is not there.
        return extentCount > 0 && diskNumber == drive.Number && extentLength > 0
            && DriveIdentity.IsOurs(DeviceHandle.SerialOf(handle), drive.Serial);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolumeW(StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextVolumeW(IntPtr search, StringBuilder volumeName, int bufferLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindVolumeClose(IntPtr search);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern uint QueryDosDeviceW(string deviceName, [Out] char[] targetPath, uint max);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushFileBuffers(SafeFileHandle handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceW(
        string root, out uint sectorsPerCluster, out uint bytesPerSector, out uint freeClusters, out uint totalClusters);
}
