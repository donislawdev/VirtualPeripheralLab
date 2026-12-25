using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The file that takes a volume's free space while no-space is armed - the glossary's ballast.
/// </summary>
/// <remarks>
/// 🔴 EVERY CHOICE HERE IS A MEASUREMENT - catalogue 3k and 3k.2, probes n1 and n3, ADR-65 point 2.
///
/// THE END OF FILE COVERS EVERY CLUSTER IT TAKES. Clusters allocated past the end of file are
/// only a reservation: on exFAT and FAT32 the first program that opened the volume for reading -
/// Get-Volume, a monitoring agent - made the file system give all of them back, and the
/// application wrote to a drive this tool called full (measured 2026-12-23).
///
/// HELD OPEN FOR THE WHOLE PERIOD, DELETED ON CLOSE, SHARED WITH NOBODY. The handle is the
/// ballast's lifetime: closing it deletes the file, and so does the system when this process
/// dies with it open, so a crash cannot leave a full volume on a device that is torn down anyway
/// - or a hidden file on one that somehow is not. No sharing means no other program can open the
/// file and keep it alive after us.
///
/// ⚠️ DELETE ON CLOSE IS WHAT KEEPS THIS CHEAP. The same file closed without being deleted is
/// zero filled over its whole length on exFAT and FAT32 - 536 MB written in 6.8 s on a 512 MB
/// device. Deleted, it costs metadata only.
///
/// HIDDEN AND SYSTEM, IN THE ROOT. An application enumerating the root with hidden files will
/// still see it, as large as the space it takes, and that is written down in ADR-65.
///
/// ⚠️ NEVER ON THE HOT PATH. Creating it writes to the very device whose commands the library
/// serves on one thread, so it is only ever laid on the deferred arming thread or on the run's
/// own thread before the device is handed over (ADR-65 point 3).
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class NoSpaceBallast : IDisposable
{
    /// <summary>The ballast's name in the volume's root. Fixed, so a person can recognise it.</summary>
    internal const string FileName = "vpl-no-space.ballast";

    /// <summary>How many times the allocation is recomputed when the volume moves under it.</summary>
    /// <remarks>
    /// ADR-65 point 3: an application writing between the reading of the free space and the
    /// allocation makes the allocation fail with ERROR_DISK_FULL, and one deleting a file makes
    /// the read back show more free space than asked for. Both are answered by reading again and
    /// allocating the difference. Bounded, because a volume something keeps changing faster than
    /// this can follow is a sentence, not a loop. Not measured - the race itself was out of the
    /// probe's reach, ADR-65 says so.
    /// </remarks>
    private const int MostAttempts = 4;

    private readonly SafeFileHandle _handle;

    private NoSpaceBallast(SafeFileHandle handle) => _handle = handle;

    /// <summary>Fills the volume until only the wanted free space is left, and reads it back.</summary>
    /// <param name="volumeRoot">
    /// The volume's own path with its trailing separator, as WindowsVolume.FindPath gives
    /// it - found by this run's disk number and serial, never by a letter (inviolable rule 17).
    /// </param>
    /// <param name="wantedFreeBytes">How many bytes the scenario asked to stay free.</param>
    public static BallastLaying Lay(string volumeRoot, long wantedFreeBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(volumeRoot);

        if (!TryReadSpace(volumeRoot, out long free, out long cluster))
        {
            return BallastLaying.Failed;
        }

        // 🔴 ALREADY AS FULL AS ASKED - ADR-65 point 5. The volume is in the state the scenario
        // wants, so the fault is armed without a ballast and the free space read is the evidence.
        // Within one cluster counts as there: allocation goes by clusters, so that is as close as
        // any ballast could have come.
        if (free - wantedFreeBytes < cluster)
        {
            return BallastLaying.WithoutBallast(free);
        }

        SafeFileHandle handle = CreateFileW(
            volumeRoot + FileName,
            GenericWrite | Delete,
            ShareNone,
            IntPtr.Zero,
            CreateNew,
            FileAttributeHidden | FileAttributeSystem | FileFlagDeleteOnClose,
            IntPtr.Zero);

        // ⚠️ CREATE_NEW, SO A FILE OF THIS NAME ALREADY THERE REFUSES THE ARMING rather than being
        // overwritten - inviolable rule 2: this run deletes only what it made. Delete on close
        // means no earlier run of ours can have left one.
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return BallastLaying.Failed;
        }

        long taken = 0;

        for (int attempt = 0; attempt < MostAttempts; attempt++)
        {
            // Down to whole clusters: a length that is not a whole number of them is
            // rounded UP by the file system and would take more than the scenario gave away.
            // What stays free is therefore the wanted amount rounded up to a cluster - measured.
            long wanted = taken + ((free - wantedFreeBytes) / cluster * cluster);

            if (TryTake(handle, wanted))
            {
                taken = wanted;
            }
            else if (Marshal.GetLastWin32Error() != FaultBehaviour.DiskFullErrorCode)
            {
                handle.Dispose();
                return BallastLaying.Failed;
            }

            // A refusal with ERROR_DISK_FULL means somebody took space between the reading and
            // the allocation. Read again and ask for what is left - the same question as when
            // the read back shows space somebody gave back.
            if (!TryReadSpace(volumeRoot, out free, out _))
            {
                handle.Dispose();
                return BallastLaying.Failed;
            }

            if (free - wantedFreeBytes < cluster)
            {
#pragma warning disable CA2000 // the answer carries it to the executor, which releases it with the device
                return BallastLaying.Laid(new NoSpaceBallast(handle), free);
#pragma warning restore CA2000
            }
        }

        handle.Dispose();
        return BallastLaying.Failed;
    }

    /// <summary>Makes the open file take this many bytes of its volume, and keep them.</summary>
    /// <remarks>
    /// By its END OF FILE and not by its allocation - the type's remarks say what the difference
    /// cost. Apart from Lay so that a test can hold a small file to it: laying a real ballast fills
    /// the volume it is laid on.
    /// </remarks>
    /// <returns>False with the reason in the last error, as Windows leaves it.</returns>
    internal static bool TryTake(SafeFileHandle handle, long bytes) =>
        SetFileInformationByHandle(handle, FileEndOfFileInfo, ref bytes, sizeof(long));

    /// <summary>Deletes a ballast that a pulled out device kept, once the volume is there again.</summary>
    /// <remarks>Only for a volume this process laid one on. The caller remembers that, because the name alone does not say whose it is.</remarks>
    /// <param name="volumeRoot">The volume, with its trailing separator.</param>
    /// <returns>False when the file is still there.</returns>
    public static bool DeleteLeftBehind(string volumeRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(volumeRoot);

        try
        {
            // A file that is not there is no error: the medium may never have learnt of it.
            File.Delete(volumeRoot + FileName);
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Closes the handle, which deletes the ballast and gives the space back.</summary>
    /// <remarks>
    /// ⚠️ IT WRITES TO THE DEVICE - about 1 MB on FAT32 for a 512 MB ballast, measured - so it is
    /// called before the volume is dismounted and never on the hot path. Closing twice is
    /// harmless: SafeHandle closes once.
    /// </remarks>
    public void Dispose() => _handle.Dispose();

    /// <summary>The free space and the cluster size of a volume, or false when it cannot be asked.</summary>
    /// <remarks>
    /// The free space AVAILABLE TO THE CALLER, which is what an application meets - the same
    /// number the probe read. Without quotas on our volume it equals the total free.
    /// </remarks>
    private static bool TryReadSpace(string volumeRoot, out long free, out long cluster)
    {
        free = 0;
        cluster = 0;

        if (!GetDiskFreeSpaceExW(volumeRoot, out ulong available, out _, out _)
            || !WindowsVolume.TryReadCluster(volumeRoot, out cluster, out _))
        {
            return false;
        }

        free = (long)available;
        return true;
    }

    private const uint GenericWrite = 0x40000000;
    private const uint Delete = 0x00010000;
    private const uint ShareNone = 0;
    private const uint CreateNew = 1;
    private const uint FileAttributeHidden = 0x2;
    private const uint FileAttributeSystem = 0x4;
    private const uint FileFlagDeleteOnClose = 0x04000000;

    /// <summary>FILE_INFO_BY_HANDLE_CLASS.FileEndOfFileInfo.</summary>
    private const int FileEndOfFileInfo = 6;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle handle, int infoClass, ref long value, int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(
        string directory, out ulong freeToCaller, out ulong total, out ulong totalFree);
}

/// <summary>What laying a ballast produced.</summary>
/// <param name="Succeeded">Whether the volume is now as full as asked, with or without a ballast.</param>
/// <param name="Ballast">The ballast to hold, or null when none was needed or none could be laid.</param>
/// <param name="FreeBytes">The free space read back afterwards, or null when laying failed.</param>
internal sealed record BallastLaying(bool Succeeded, NoSpaceBallast? Ballast, long? FreeBytes)
{
    public static BallastLaying Failed { get; } = new(false, null, null);

    public static BallastLaying Laid(NoSpaceBallast ballast, long freeBytes) => new(true, ballast, freeBytes);

    public static BallastLaying WithoutBallast(long freeBytes) => new(true, null, freeBytes);
}
