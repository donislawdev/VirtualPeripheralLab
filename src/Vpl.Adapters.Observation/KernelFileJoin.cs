using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Observation;

/// <summary>
/// Turns the kernel's events into the monitor's: one file operation with its name and its status,
/// and the starts and ends of processes.
/// </summary>
/// <remarks>
/// 🔴 EVERY JOIN LIVES AS LONG AS THE THING IT JOINS - measured in the reconnaissance of 2026-09-23.
/// The kernel hands an operation's name, its bytes and its status over in different events, tied
/// by addresses the system reuses within milliseconds: joining by the value alone pulled 27 733
/// events of the whole machine into the history of one file. So a file object carries its name from
/// its create to its close, a request waits for its own end and a second use of its address before
/// that end is counted as an orphan rather than glued on, and a write the system makes later from
/// its cache is named through the file key, the one handle it carries.
///
/// Every finished operation is told on, with no path when it was elsewhere, because only the listener
/// knows whose work matters to it.
///
/// 🔴 A READ OR WRITE SAYS HOW IT REACHES THE VOLUME BY ITS FLAGS - M1 compared the paging bit with
/// the System process on every write, and probe a4b2 (2026-12-09) counted every cached write twice
/// until the route was taken from them. Paging is the system moving pages, never a request.
///
/// 🔴 A REQUEST THE SYSTEM MAKES BELONGS TO WHOEVER OPENED THE FILE. Since Windows 11 22H2 CopyFile
/// hands the copying to the kernel (NtCopyFileChunk,
/// https://learn.microsoft.com/windows-hardware/drivers/ifs/km-file-copy), which writes from the System
/// process to the file object the copying program opened. robocopy, Copy-Item, Explorer and .NET all
/// copy that way, and by the process alone the report said they had written nothing (measured
/// 2026-12-22). Only the System process is read so: any other one that writes to a file it was handed
/// is the writer.
///
/// 🔴 A DELETION AND A RENAME ARE ANNOUNCED BEFORE THEY ARE TRIED. The event with the path comes first and
/// the request's end says whether it happened (probe zmiany-nazw, 2026-12-23). Taken at the announcement, a
/// folder Windows refused to rename was reported under a name it never had, and a file it refused to delete
/// as deleted.
/// </remarks>
internal sealed class KernelFileJoin
{
    /// <summary>What the files on our volume are called. Names from any other volume are dropped here.</summary>
    private readonly VolumeNames names;

    private readonly IFileEvents told;

    /// <summary>
    /// Which of the processes being followed opened each file object, on any volume, from its create to
    /// its close. No name is kept here, only two numbers.
    /// </summary>
    private readonly Dictionary<ulong, int> openers = [];

    /// <summary>The number given to the last process that started under each id.</summary>
    /// <remarks>
    /// Ids come back, and an event says no more of a parent than its id, so a start takes the id over from
    /// whoever had it before. An end keeps it, because a child may be reported after its parent ended.
    /// </remarks>
    private readonly Dictionary<int, long> numbersById = [];

    private long processesStarted;

    /// <summary>The process the kernel does its own work in. Its id is always this one.</summary>
    private const int SystemProcess = 4;

    /// <summary>IRP_NOCACHE: the request goes past the system's cache.</summary>
    private const uint NoCache = 0x1;

    /// <summary>IRP_PAGING_IO: the system moving pages - measured against the System process in M1.</summary>
    private const uint PagingIo = 0x2;

    /// <summary>FILE_DIRECTORY_FILE: the open asked for a folder, which is how every folder is made and listed.</summary>
    private const uint DirectoryFile = 0x1;

    /// <summary>Requests waiting for their end, by address. A request the monitor does not count waits with no operation.</summary>
    private readonly Dictionary<ulong, Pending> pending = [];

    /// <summary>Starts a join for one session.</summary>
    /// <param name="volumeDeviceName">The kernel's name of our volume, without a trailing separator, or null.</param>
    /// <param name="told">Where finished operations go.</param>
    public KernelFileJoin(string? volumeDeviceName, IFileEvents told)
    {
        ArgumentNullException.ThrowIfNull(told);

        names = new VolumeNames(volumeDeviceName);
        this.told = told;
    }

    /// <summary>Our volume has another name from now on, because the device was plugged in again. Any thread may say so.</summary>
    /// <param name="volumeDeviceName">The new name, or null when there is none.</param>
    public void Follow(string? volumeDeviceName) => names.Follow(volumeDeviceName);

    /// <summary>Requests whose address was used again before their end arrived.</summary>
    public long Orphans { get; private set; }

    /// <summary>Ends that matched no waiting request.</summary>
    public long UnmatchedEnds { get; private set; }

    /// <summary>Operations carrying no request address, and paths of requests nobody saw, so no end could ever be matched to them.</summary>
    public long WithoutRequest { get; private set; }

    /// <summary>Requests still waiting for their end.</summary>
    public int Waiting => pending.Count;

    /// <summary>Takes one decoded event, in the order the session delivered it.</summary>
    public void Take(scoped in KernelRecord record)
    {
        var at = new RunInstant(record.Timestamp);

        switch (record.Kind)
        {
            case KernelEventKind.ProcessStart:
                ProcessStarted(record, at);
                break;

            case KernelEventKind.ProcessEnd:
                ProcessEnded(record, at);
                break;

            case KernelEventKind.NameCreate:
                names.Named(record);
                break;

            case KernelEventKind.NameDelete:
                names.Unnamed(record.FileKey);
                break;

            case KernelEventKind.Create:
            {
                string? path = names.OnOurVolume(record.Name);
                names.Opened(record, path);
                RememberOpener(record);
                Wait(record.Irp, new Pending(
                    at, record.IssuerProcessId, IoOperation.Open, path, Folder: (record.CreateOptions & DirectoryFile) != 0));
                break;
            }

            case KernelEventKind.Read:
            case KernelEventKind.Write:
                Wait(record.Irp, new Pending(at, AskedBy(record), OperationOf(record.Kind), names.Of(record), RouteOf(record.IoFlags)));
                break;

            case KernelEventKind.Flush:
            case KernelEventKind.SetInformation:
            case KernelEventKind.Rename:
                Wait(record.Irp, new Pending(at, record.IssuerProcessId, OperationOf(record.Kind), names.Of(record)));
                break;

            case KernelEventKind.SetDelete:
                Wait(record.Irp, new Pending(at, record.IssuerProcessId, IoOperation.Other, names.Of(record), Change: TakenBackBy(record)));
                break;

            case KernelEventKind.Cleanup:
                if (names.GoneWith(record) is { } gone)
                {
                    told.Deleted(record.IssuerProcessId, gone);
                }

                Wait(record.Irp, Pending.Reservation);
                break;

            case KernelEventKind.ReserveOnly:
                Wait(record.Irp, Pending.Reservation);
                break;

            case KernelEventKind.Close:
                Wait(record.Irp, Pending.Reservation);
                names.Closed(record.FileObject);
                openers.Remove(record.FileObject);
                break;

            case KernelEventKind.OperationEnd:
                Ended(record);
                break;

            case KernelEventKind.DeletePath:
            case KernelEventKind.RenamePath:
                Announced(record);
                break;
        }
    }

    /// <summary>Gives a process that started its number, and its parent the one it was given, or none.</summary>
    private void ProcessStarted(scoped in KernelRecord record, RunInstant at)
    {
        long parent = numbersById.GetValueOrDefault(record.ParentProcessId);
        long number = ++processesStarted;
        numbersById[record.ProcessId] = number;
        told.Started(new ProcessStart(
            at, record.ProcessId, number, record.ParentProcessId, parent, FileNameOf(record.Name)));
    }

    /// <summary>Ends a process that was given a number. One that ran before the session has none, and nothing it did was followed.</summary>
    private void ProcessEnded(scoped in KernelRecord record, RunInstant at)
    {
        if (numbersById.TryGetValue(record.ProcessId, out long number))
        {
            told.Ended(new ProcessEnd(at, record.ProcessId, number, record.ExitCode));
        }
    }

    private void Ended(scoped in KernelRecord record)
    {
        if (record.Irp == 0 || !pending.Remove(record.Irp, out Pending waiting))
        {
            UnmatchedEnds++;
            return;
        }

        if (!waiting.Counted)
        {
            return;
        }

        if (waiting.Change is { } change && OperationStatus.Succeeded(record.Status))
        {
            waiting = CarriedOut(waiting, change);
        }

        // The bytes the operation really moved, from its end - a read at the end of a file moves
        // fewer than it asked for (ADR-62, the table of fields).
        long bytes = waiting.Operation is IoOperation.Read or IoOperation.Write
            ? (long)Math.Min(record.ExtraInformation, long.MaxValue)
            : 0;

        told.Observed(new IoEvent(waiting.At, waiting.ProcessId, waiting.Operation, waiting.Path, bytes, record.Status, waiting.Route, waiting.Folder));
    }

    /// <summary>Keeps the path of a deletion or a rename with its request, until the request's end says whether it happened.</summary>
    private void Announced(scoped in KernelRecord record)
    {
        if (!pending.TryGetValue(record.Irp, out Pending waiting))
        {
            WithoutRequest++;
            return;
        }

        PathChangeKind kind = record.Kind == KernelEventKind.RenamePath ? PathChangeKind.Renamed : PathChangeKind.Deleted;
        pending[record.Irp] = waiting with
        {
            Change = new PathChange(kind, names.OnOurVolume(record.Name), record.FileObject, record.FileKey),
        };
    }

    /// <summary>The change of a request that takes a deletion back, or null when it asks for one, whose path is announced next.</summary>
    private PathChange? TakenBackBy(scoped in KernelRecord record) =>
        record.ExtraInformation == 0 && names.Of(record) is { } path
            ? new PathChange(PathChangeKind.DeletionTakenBack, path, record.FileObject, record.FileKey)
            : null;

    /// <summary>A deletion or a rename that Windows carried out.</summary>
    /// <returns>The request under the name its file has now.</returns>
    private Pending CarriedOut(Pending waiting, PathChange change)
    {
        switch (change.Kind)
        {
            case PathChangeKind.Renamed:
                Renamed(waiting.ProcessId, change);
                return waiting with { Path = change.Path };

            case PathChangeKind.Deleted when change.Path is { } deleted:
                told.Deleted(waiting.ProcessId, deleted);
                return waiting;

            case PathChangeKind.DeletionTakenBack when change.Path is { } kept:
                told.DeletionTakenBack(kept);
                return waiting;

            default:
                return waiting;
        }
    }

    /// <summary>The new path of a renamed file or folder, its history carried over when the old one was ours.</summary>
    private void Renamed(int processId, PathChange change)
    {
        string? to = change.Path;
        string? from = names.Renamed(change.FileObject, change.FileKey, to);
        bool folder = to is not null && told.Renamed(processId, from, to);

        if (from is null)
        {
            return;
        }

        // Any other request still waiting on the old name ends after this one. Left with the old
        // path it would bring the old name back into the report (probe a4b2, 2026-12-09). Requests
        // wait for milliseconds, so there are few to look through.
        foreach ((ulong irp, Pending waiting) in pending.ToArray())
        {
            if (string.Equals(waiting.Path, from, StringComparison.OrdinalIgnoreCase))
            {
                pending[irp] = waiting with { Path = to };
            }
            else if (folder && VolumeNames.Inside(waiting.Path, from, to!) is { } now)
            {
                pending[irp] = waiting with { Path = now };
            }
        }

        if (folder)
        {
            names.FolderRenamed(from, to!);
        }
    }

    /// <summary>Keeps who opened a file object, or forgets the address when nobody we follow did.</summary>
    private void RememberOpener(scoped in KernelRecord record)
    {
        if (told.Follows(record.IssuerProcessId))
        {
            openers[record.FileObject] = record.IssuerProcessId;
        }
        else
        {
            openers.Remove(record.FileObject);
        }
    }

    /// <summary>The process a read or write was made for: the one it was issued in, or the opener when that is the system.</summary>
    private int AskedBy(scoped in KernelRecord record) =>
        record.IssuerProcessId == SystemProcess
            ? openers.GetValueOrDefault(record.FileObject, SystemProcess)
            : record.IssuerProcessId;

    /// <summary>The program's file name, without the folder that can carry a person's name.</summary>
    private static string FileNameOf(ReadOnlySpan<char> image)
    {
        int separator = image.LastIndexOfAny('\\', '/');
        return (separator >= 0 ? image[(separator + 1)..] : image).ToString();
    }

    private void Wait(ulong irp, Pending waiting)
    {
        if (irp == 0)
        {
            if (waiting.Counted)
            {
                WithoutRequest++;
            }

            return;
        }

        if (pending.ContainsKey(irp))
        {
            Orphans++;
        }

        pending[irp] = waiting;
    }

    /// <summary>How a read or write reaches the volume, from its request's flags.</summary>
    private static IoRoute RouteOf(uint flags)
    {
        if ((flags & PagingIo) != 0)
        {
            return IoRoute.Paging;
        }

        return (flags & NoCache) != 0 ? IoRoute.Uncached : IoRoute.Cached;
    }

    private static IoOperation OperationOf(KernelEventKind kind) => kind switch
    {
        KernelEventKind.Read => IoOperation.Read,
        KernelEventKind.Write => IoOperation.Write,
        KernelEventKind.Flush => IoOperation.Flush,
        _ => IoOperation.Other,
    };

    /// <summary>What a request changes about a path once it ends well.</summary>
    private enum PathChangeKind : byte
    {
        Renamed,
        Deleted,
        DeletionTakenBack,
    }

    /// <summary>A change to a path that Windows announced and has not carried out yet.</summary>
    /// <param name="Kind">What changes.</param>
    /// <param name="Path">The new path of a rename, the path of the others, or null when it is not on our volume.</param>
    /// <param name="FileObject">The open file it was asked through.</param>
    /// <param name="FileKey">The file itself.</param>
    private sealed record PathChange(PathChangeKind Kind, string? Path, ulong FileObject, ulong FileKey);

    /// <summary>A request waiting for its end.</summary>
    /// <param name="At">When it was issued.</param>
    /// <param name="ProcessId">The process it was made for.</param>
    /// <param name="Operation">What it does.</param>
    /// <param name="Path">Its file on our volume, or null.</param>
    /// <param name="Route">How it reaches the volume.</param>
    /// <param name="Folder">For an open, whether it asked for a folder.</param>
    /// <param name="Counted">False for a request only held so that its end is not taken for another's.</param>
    /// <param name="Change">What it changes about a path if it ends well, or null.</param>
    private readonly record struct Pending(
        RunInstant At, int ProcessId, IoOperation Operation, string? Path, IoRoute Route = IoRoute.Cached,
        bool Folder = false, bool Counted = true, PathChange? Change = null)
    {
        public static Pending Reservation => new(default, 0, IoOperation.Other, null, Counted: false);
    }
}
