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
/// 🔴 A NAME FROM ANOTHER VOLUME IS NEVER KEPT - threat model 8.4. It is compared where it lies in
/// the event and dropped, so the joins hold names from our volume only, and their memory grows with
/// the files on the device rather than with the machine.
///
/// Every finished operation goes to the builder, with no path when it was elsewhere, because only
/// the builder knows which processes are the application's.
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
/// </remarks>
internal sealed class KernelFileJoin
{
    /// <summary>The kernel's name of our volume, or null when the device has none.</summary>
    private readonly string? volume;

    private readonly MonitorEvidenceBuilder builder;

    /// <summary>Open files on our volume, by file object, from create to close.</summary>
    private readonly Dictionary<ulong, string> namesByObject = [];

    /// <summary>Files on our volume, by file key, from the name's creation to its deletion.</summary>
    private readonly Dictionary<ulong, string> namesByKey = [];

    /// <summary>
    /// Which of the processes being followed opened each file object, on any volume, from its create to
    /// its close. No name is kept here, only two numbers.
    /// </summary>
    private readonly Dictionary<ulong, int> openers = [];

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
    /// <param name="builder">Where finished operations go.</param>
    public KernelFileJoin(string? volumeDeviceName, MonitorEvidenceBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        volume = string.IsNullOrEmpty(volumeDeviceName) ? null : volumeDeviceName.TrimEnd('\\');
        this.builder = builder;
    }

    /// <summary>Requests whose address was used again before their end arrived.</summary>
    public long Orphans { get; private set; }

    /// <summary>Ends that matched no waiting request.</summary>
    public long UnmatchedEnds { get; private set; }

    /// <summary>Operations carrying no request address, so no end could ever be matched to them.</summary>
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
                builder.Started(new ProcessStart(
                    at, record.ProcessId, record.SequenceNumber, record.ParentProcessId,
                    record.ParentSequenceNumber, FileNameOf(record.Name)));
                break;

            case KernelEventKind.ProcessEnd:
                builder.Ended(new ProcessEnd(at, record.ProcessId, record.SequenceNumber, record.ExitCode));
                break;

            case KernelEventKind.NameCreate:
                Remember(namesByKey, record.FileKey, OnOurVolume(record.Name));
                break;

            case KernelEventKind.NameDelete:
                namesByKey.Remove(record.FileKey);
                break;

            case KernelEventKind.Create:
            {
                string? path = OnOurVolume(record.Name);
                Remember(namesByObject, record.FileObject, path);
                RememberOpener(record);
                Wait(record.Irp, new Pending(
                    at, record.IssuerProcessId, IoOperation.Open, path, Folder: (record.CreateOptions & DirectoryFile) != 0));
                break;
            }

            case KernelEventKind.Read:
            case KernelEventKind.Write:
                Wait(record.Irp, new Pending(at, AskedBy(record), OperationOf(record.Kind), NameOf(record), RouteOf(record.IoFlags)));
                break;

            case KernelEventKind.Flush:
            case KernelEventKind.SetInformation:
            case KernelEventKind.SetDelete:
            case KernelEventKind.Rename:
                Wait(record.Irp, new Pending(at, record.IssuerProcessId, OperationOf(record.Kind), NameOf(record)));
                break;

            case KernelEventKind.Cleanup:
            case KernelEventKind.ReserveOnly:
                Wait(record.Irp, Pending.Reservation);
                break;

            case KernelEventKind.Close:
                Wait(record.Irp, Pending.Reservation);
                namesByObject.Remove(record.FileObject);
                openers.Remove(record.FileObject);
                break;

            case KernelEventKind.OperationEnd:
                Ended(record);
                break;

            case KernelEventKind.DeletePath:
                if (OnOurVolume(record.Name) is { } deleted)
                {
                    builder.Deleted(record.IssuerProcessId, deleted);
                }

                break;

            case KernelEventKind.RenamePath:
                Renamed(record);
                break;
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

        // The bytes the operation really moved, from its end - a read at the end of a file moves
        // fewer than it asked for (ADR-62, the table of fields).
        long bytes = waiting.Operation is IoOperation.Read or IoOperation.Write
            ? (long)Math.Min(record.ExtraInformation, long.MaxValue)
            : 0;

        builder.Observed(new IoEvent(waiting.At, waiting.ProcessId, waiting.Operation, waiting.Path, bytes, record.Status, waiting.Route, waiting.Folder));
    }

    /// <summary>The new path of a renamed file, its history carried over when the old one was ours.</summary>
    private void Renamed(scoped in KernelRecord record)
    {
        string? to = OnOurVolume(record.Name);
        string? from = record.FileObject != 0 ? namesByObject.GetValueOrDefault(record.FileObject) : null;

        Remember(namesByObject, record.FileObject, to);
        Remember(namesByKey, record.FileKey, to);

        if (to is not null)
        {
            builder.Renamed(record.IssuerProcessId, from, to);
        }

        // The rename's own request, and any other still waiting on the old name, ends after this
        // event. Left with the old path it would bring the old name back into the report (probe
        // a4b2, 2026-12-09). Requests wait for milliseconds, so there are few to look through.
        if (from is not null)
        {
            foreach ((ulong irp, Pending waiting) in pending.ToArray())
            {
                if (string.Equals(waiting.Path, from, StringComparison.OrdinalIgnoreCase))
                {
                    pending[irp] = waiting with { Path = to };
                }
            }
        }
    }

    /// <summary>Keeps who opened a file object, or forgets the address when nobody we follow did.</summary>
    private void RememberOpener(scoped in KernelRecord record)
    {
        if (builder.Follows(record.IssuerProcessId))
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

    /// <summary>The name of the file an operation touches, if it is on our volume and was seen.</summary>
    /// <remarks>
    /// By the file object first, the handle the application holds. By the file key when the
    /// system writes from its cache with an object of its own (M1). A key learns its name from an
    /// object that has one, so a later write of the system finds it.
    /// </remarks>
    private string? NameOf(scoped in KernelRecord record)
    {
        if (record.FileObject != 0 && namesByObject.TryGetValue(record.FileObject, out string? byObject))
        {
            if (record.FileKey != 0)
            {
                namesByKey.TryAdd(record.FileKey, byObject);
            }

            return byObject;
        }

        return record.FileKey != 0 ? namesByKey.GetValueOrDefault(record.FileKey) : null;
    }

    /// <summary>The path on our volume, from its root with the leading separator, or null for any other place.</summary>
    /// <remarks>Compared where it lies, so a name from elsewhere never becomes a string.</remarks>
    private string? OnOurVolume(ReadOnlySpan<char> name)
    {
        if (volume is null
            || !name.StartsWith(volume, StringComparison.OrdinalIgnoreCase)
            || (name.Length > volume.Length && name[volume.Length] != '\\'))
        {
            return null;
        }

        return name.Length == volume.Length ? "\\" : name[volume.Length..].ToString();
    }

    /// <summary>The program's file name, without the folder that can carry a person's name.</summary>
    private static string FileNameOf(ReadOnlySpan<char> image)
    {
        int separator = image.LastIndexOfAny('\\', '/');
        return (separator >= 0 ? image[(separator + 1)..] : image).ToString();
    }

    /// <summary>Keeps a name for an address, or forgets the address when the new name is not ours.</summary>
    /// <remarks>Forgetting matters as much as keeping: the address now belongs to another file.</remarks>
    private static void Remember(Dictionary<ulong, string> names, ulong address, string? path)
    {
        if (address == 0)
        {
            return;
        }

        if (path is null)
        {
            names.Remove(address);
        }
        else
        {
            names[address] = path;
        }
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
    private static IoRoute RouteOf(uint flags) =>
        (flags & PagingIo) != 0 ? IoRoute.Paging
        : (flags & NoCache) != 0 ? IoRoute.Uncached
        : IoRoute.Cached;

    private static IoOperation OperationOf(KernelEventKind kind) => kind switch
    {
        KernelEventKind.Read => IoOperation.Read,
        KernelEventKind.Write => IoOperation.Write,
        KernelEventKind.Flush => IoOperation.Flush,
        _ => IoOperation.Other,
    };

    /// <summary>A request waiting for its end.</summary>
    /// <param name="At">When it was issued.</param>
    /// <param name="ProcessId">The process it was made for.</param>
    /// <param name="Operation">What it does.</param>
    /// <param name="Path">Its file on our volume, or null.</param>
    /// <param name="Route">How it reaches the volume.</param>
    /// <param name="Folder">For an open, whether it asked for a folder.</param>
    /// <param name="Counted">False for a request only held so that its end is not taken for another's.</param>
    private readonly record struct Pending(
        RunInstant At, int ProcessId, IoOperation Operation, string? Path, IoRoute Route = IoRoute.Cached,
        bool Folder = false, bool Counted = true)
    {
        public static Pending Reservation => new(default, 0, IoOperation.Other, null, Counted: false);
    }
}
