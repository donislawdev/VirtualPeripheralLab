using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Reads the map of a volume of ours: every file on it, its size and where it lies on the device.</summary>
/// <remarks>
/// 🔴 IT OPENS FILES THE APPLICATION WROTE AND CHANGES NONE. Every file is opened for its attributes alone,
/// which no program holding it can refuse and which keeps nobody else out, and a link is looked at and never
/// followed - so the walk stays on this volume wherever a link points (threat model 5a).
///
/// 🔴 A DAMAGED FILE SYSTEM IS AN ANSWER HERE, NOT A FAILURE. This runs right after a fault, on a volume that
/// may have lost its own records, and a file nobody can open any more is what the map is made to show.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class VolumeFiles
{
    /// <summary>
    /// The most files and folders gone through. A count and not a time, so that two runs of one scenario
    /// answer alike on a fast and a slow machine (D24).
    /// </summary>
    internal const int MostEntries = 20_000;

    /// <summary>The most a file can hold without a place of its own, with room to spare: NTFS keeps such a file inside its 1 KB or 4 KB record.</summary>
    private const int MostInlineBytes = 4096;

    /// <summary>Room for 512 pieces of a file in one answer.</summary>
    private const int AnswerBytes = FileExtents.HeaderBytes + (512 * FileExtents.PieceBytes);

    private const uint FileReadAttributes = 0x00000080;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;

    private const uint FsctlGetRetrievalPointers = 0x00090073;

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorHandleEof = 38;
    private const int ErrorMoreData = 234;
    private const int ErrorUnrecognizedVolume = 1005;
    private const int ErrorFileCorrupt = 1392;
    private const int ErrorDiskCorrupt = 1393;

    /// <summary>Goes through the volume.</summary>
    /// <param name="volumePath">The volume by its own name, with the trailing separator.</param>
    /// <param name="placement">Where its clusters lie.</param>
    /// <param name="stop">Ends the walk.</param>
    /// <param name="mostEntries">The most files and folders gone through.</param>
    /// <exception cref="OperationCanceledException">The walk was told to end.</exception>
    public static FileMap Read(
        string volumePath, ClusterPlacement placement, CancellationToken stop, int mostEntries = MostEntries)
    {
        var map = new MapInProgress();

        try
        {
            using var walk = new Walk(volumePath, map, mostEntries, stop);

            while (walk.MoveNext())
            {
                stop.ThrowIfCancellationRequested();
                AddFile(map, walk.Current, volumePath.Length, placement);
            }
        }
        catch (IOException exception)
        {
            map.CouldNotRead(exception.HResult & 0xFFFF);
        }
        catch (UnauthorizedAccessException)
        {
            // Said in the log and in the report: not every file could be checked.
            map.Gaps.Add(MediumCheckReason.FilesUnreadable);
        }

        stop.ThrowIfCancellationRequested();
        return new FileMap(map.Files, map.Damaged, [.. map.Gaps]);
    }

    /// <summary>Which of these files are not there any more, or lie where the file system is damaged.</summary>
    /// <remarks>
    /// Asked about the same way as in the walk, so nothing is changed and no link is followed. A file another
    /// program refuses to share is there, and so is one that could not be looked at for a reason of its own.
    /// </remarks>
    /// <param name="volumePath">The volume by its own name, with the trailing separator.</param>
    /// <param name="files">The files, from its root.</param>
    public static IReadOnlyList<string> GoneFrom(string volumePath, IReadOnlyList<string> files) =>
        [.. files.Where(file => IsGone(volumePath + file))];

    private static bool IsGone(string fullPath)
    {
        using SafeFileHandle file = OpenToLook(fullPath);
        int error = file.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        return error is ErrorFileNotFound or ErrorPathNotFound || IsDamage(error);
    }

    private static SafeFileHandle OpenToLook(string fullPath) =>
        DeviceHandle.Open(fullPath, FileReadAttributes, OpenReparsePoint | BackupSemantics);

    /// <summary>Whether this error means the file system itself is damaged there, or gone.</summary>
    public static bool IsDamage(int error) =>
        error is ErrorFileCorrupt or ErrorDiskCorrupt or ErrorUnrecognizedVolume;

    private static void AddFile(MapInProgress map, string fullPath, int rootLength, ClusterPlacement placement)
    {
        string path = fullPath[rootLength..];

        using SafeFileHandle file = OpenToLook(fullPath);

        if (file.IsInvalid)
        {
            AddUnopened(map, path, Marshal.GetLastWin32Error());
            return;
        }

        try
        {
            // Asked of the file and not of its folder: NTFS brings the size kept in the folder up to date late.
            long size = RandomAccess.GetLength(file);
            var extents = new FileExtents(placement);

            if (ReadExtents(file, extents) is { } refused)
            {
                AddUnopened(map, path, refused);
            }
            else if (extents.NextCluster > 0 || size == 0)
            {
                map.Files.Add(new MappedFile(path, size, extents.Covering(size)));
            }
            else
            {
                AddInline(map, path, fullPath, size);
            }
        }
        catch (IOException exception)
        {
            AddUnopened(map, path, exception.HResult & 0xFFFF);
        }
    }

    /// <summary>Asks for the pieces of the file until there are no more. Null when all came, else the error.</summary>
    private static int? ReadExtents(SafeFileHandle file, FileExtents extents)
    {
        var answer = new byte[AnswerBytes];

        while (true)
        {
            bool whole = DeviceHandle.Control(
                file, FsctlGetRetrievalPointers, BitConverter.GetBytes(extents.NextCluster), answer, out int written);
            int error = whole ? 0 : Marshal.GetLastWin32Error();

            if (error is not (0 or ErrorMoreData))
            {
                // No clusters at all, or none past the ones already read.
                return error == ErrorHandleEof ? null : error;
            }

            if (!extents.Take(answer.AsSpan(0, written)) || whole)
            {
                return null;
            }
        }
    }

    /// <summary>A file with content and no place of its own keeps it inside the file system's records, so the content is read.</summary>
    private static void AddInline(MapInProgress map, string path, string fullPath, long size)
    {
        if (size > MostInlineBytes)
        {
            map.Gaps.Add(MediumCheckReason.FilesUnreadable);
            return;
        }

        using SafeFileHandle file = DeviceHandle.Open(fullPath, DeviceHandle.Read, OpenReparsePoint | BackupSemantics);

        if (file.IsInvalid)
        {
            AddUnopened(map, path, Marshal.GetLastWin32Error());
            return;
        }

        var content = new byte[size];
        int read = RandomAccess.Read(file, content, 0);
        map.Files.Add(new MappedFile(path, size, [], content.AsSpan(0, read).ToArray()));
    }

    private static void AddUnopened(MapInProgress map, string path, int error)
    {
        if (IsDamage(error))
        {
            map.Files.Add(new MappedFile(path, 0, Runs: null));
        }
        else if (error is not (ErrorFileNotFound or ErrorPathNotFound))
        {
            // One removed since its folder was read is simply not there. Anything else could not be looked at.
            map.Gaps.Add(MediumCheckReason.FilesUnreadable);
        }
    }

    private sealed class MapInProgress
    {
        public List<MappedFile> Files { get; } = [];

        public SortedSet<MediumCheckReason> Gaps { get; } = [];

        public bool Damaged { get; private set; }

        /// <summary>A folder, or the volume itself, could not be read.</summary>
        public void CouldNotRead(int error)
        {
            if (IsDamage(error))
            {
                Damaged = true;
            }
            else
            {
                Gaps.Add(MediumCheckReason.FilesUnreadable);
            }
        }
    }

    /// <summary>The walk over the volume, which goes on past a folder it cannot read and stops at the most entries.</summary>
    private sealed class Walk(string volumePath, MapInProgress map, int mostEntries, CancellationToken stop)
        : FileSystemEnumerator<string>(volumePath, new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.None,
            IgnoreInaccessible = false,
        })
    {
        /// <summary>The folder Windows keeps for itself on every volume.</summary>
        private const string WindowsOwnFolder = "System Volume Information";

        private int entries;

        protected override bool ShouldIncludeEntry(ref FileSystemEntry entry)
        {
            if (++entries <= mostEntries)
            {
                return !entry.IsDirectory;
            }

            map.Gaps.Add(MediumCheckReason.TooManyFiles);
            return false;
        }

        /// <remarks>
        /// The limit is asked here as well, because a damaged folder can hold itself, and a walk that found
        /// only folders would never hand anything back to be stopped at.
        /// </remarks>
        protected override bool ShouldRecurseIntoEntry(ref FileSystemEntry entry) =>
            entries < mostEntries
            && !stop.IsCancellationRequested
            && (entry.Attributes & FileAttributes.ReparsePoint) == FileAttributes.None
            && !entry.FileName.Equals(WindowsOwnFolder, StringComparison.OrdinalIgnoreCase);

        protected override string TransformEntry(ref FileSystemEntry entry) => entry.ToFullPath();

        protected override bool ContinueOnError(int error)
        {
            map.CouldNotRead(error);
            return true;
        }
    }
}
