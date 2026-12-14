using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>
/// Follows the application's process tree and what happened to each file on our device, event by
/// event, and turns it into the monitor's evidence at the end of the run.
/// </summary>
/// <remarks>
/// 🔴 PURE AND ON ONE THREAD - architecture 5e. The adapter decodes kernel events on its own thread
/// and hands each one here in the order they arrived, so the tree is built as the run goes, and a
/// test drives every rule below with events it writes itself.
///
/// 🔴 THE ROOT IS CHOSEN AT THE END, SO EVERY CHILD OF THE HOST IS FOLLOWED UNTIL THEN. The launcher
/// hands over the application's process id only once the application has ended (ADR-62, step A3),
/// and the host starts processes of its own - the initiator and the service control tool - so the
/// builder keeps each child of the host and its descendants apart, and picks the application out of
/// them in <see cref="Conclude"/>. A child is known by its parent's process id alone, which is safe
/// because the host lives through the whole session and an id is never handed out twice to living
/// processes. Its descendants are joined by sequence number, which never comes back (applicationTree).
///
/// ⚠️ MEMORY GROWS WITH WHAT IS KEPT, NOT WITH THE MACHINE. Every process start of the machine passes
/// through, and only the host's descendants stay. Every file operation passes through, and only those
/// on our volume, or those of a followed process, leave anything behind - a record per file on our
/// device and a few numbers per followed process.
/// </remarks>
public sealed class MonitorEvidenceBuilder
{
    /// <summary>
    /// The status a filter returns when it turns down the fast route for a read or a write, after
    /// which the system asks again the ordinary way.
    /// </summary>
    /// <remarks>
    /// 🔴 NOT A FAILURE. Measured in the reconnaissance of 2026-09-23 (M1): one write of the
    /// application can arrive as two operations, the first ending with this status and the second
    /// doing the work. Counting it would report a failure on every such file.
    /// </remarks>
    private const uint FastIoDisallowed = 0xC01C0004;

    private readonly int hostProcessId;

    /// <summary>The host's descendants, by sequence number.</summary>
    private readonly Dictionary<long, FollowedProcess> followed = [];

    /// <summary>
    /// Which followed process each id belongs to now. An id leaves only when an unfollowed process
    /// takes it over, so an operation that completes after its process ended is still its own.
    /// </summary>
    private readonly Dictionary<int, FollowedProcess> followedById = [];

    /// <summary>Files on our volume. The system ignores case in names, and so does this.</summary>
    private readonly Dictionary<string, FileRecord> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When each child of the host ended, in time order.</summary>
    /// <remarks>
    /// The application is one of them, and which one is known only at the end, so every write is
    /// filed by how many of these ends came before it. The bytes after the application ended are
    /// then a sum over the files' own counts, whichever child turns out to be the application.
    /// </remarks>
    private readonly List<long> childEnds = [];

    /// <summary>Starts a builder for a run held by this process.</summary>
    public MonitorEvidenceBuilder(int hostProcessId)
    {
        this.hostProcessId = hostProcessId;
    }

    /// <summary>A process started somewhere on the machine.</summary>
    public void Started(in ProcessStart start)
    {
        bool child = start.ParentProcessId == hostProcessId;

        if (child || followed.ContainsKey(start.ParentSequenceNumber))
        {
            var process = new FollowedProcess(start, child);
            followed[start.SequenceNumber] = process;
            followedById[start.ProcessId] = process;
        }
        else
        {
            // The id now belongs to somebody we do not follow, so what it does from here is theirs.
            followedById.Remove(start.ProcessId);
        }
    }

    /// <summary>A process ended somewhere on the machine.</summary>
    public void Ended(in ProcessEnd end)
    {
        if (!followed.TryGetValue(end.SequenceNumber, out FollowedProcess? process) || process.End is not null)
        {
            return;
        }

        process.End = end;

        if (process.Child)
        {
            // Kept sorted even if the order of delivery were broken. The adapter reports a broken
            // order as a reason of its own, and a wrong count here would add a second, silent error.
            int at = childEnds.BinarySearch(end.At.Ticks);
            childEnds.Insert(at >= 0 ? at : ~at, end.At.Ticks);
        }
    }

    /// <summary>A file operation ended somewhere on the machine.</summary>
    /// <remarks>
    /// Requests are counted for whoever asked. Paging is counted for nobody - the same bytes were
    /// counted at their request - and only tells when a write reached the volume, together with
    /// uncached requests. A paging failure in the application's context reaches the application
    /// through its own request, its flush or its read, so it is counted there once.
    /// </remarks>
    public void Observed(in IoEvent operation)
    {
        bool succeeded = Succeeded(operation.Status);
        bool paging = operation.Route == IoRoute.Paging;
        FollowedProcess? member = paging ? null : followedById.GetValueOrDefault(operation.ProcessId);

        if (operation.DevicePath is not { } path)
        {
            if (member is not null && succeeded)
            {
                member.Outside(operation);
            }

            return;
        }

        FileRecord file = FileAt(path);
        bool wrote = succeeded && operation.Operation == IoOperation.Write;

        if (member is not null)
        {
            file.Of(member.Start.SequenceNumber).Add(operation, succeeded, Failed(operation.Status));
        }
        else if (wrote && !paging)
        {
            file.WrittenByOthers += Bytes(operation);
        }

        if (wrote && operation.Route != IoRoute.Cached)
        {
            file.Wrote(ChildEndsBefore(operation.At), Bytes(operation));
        }

        // A path that opens is there, whatever happened to it before.
        if (succeeded && operation.Operation == IoOperation.Open)
        {
            file.Deleted = false;
        }
    }

    /// <summary>A file on our volume was deleted.</summary>
    public void Deleted(int processId, string devicePath)
    {
        FileRecord file = FileAt(devicePath);
        file.Deleted = true;
        Touched(file, processId);
    }

    /// <summary>A file on our volume was renamed. The old name is null when the monitor never saw it.</summary>
    /// <remarks>
    /// The history follows the file to its new name, so a program that writes to a temporary file
    /// and renames it over the real one is reported under the name a person will look for. A rename
    /// onto an existing file adds the two histories together, since the old file is gone.
    /// </remarks>
    public void Renamed(int processId, string? fromDevicePath, string toDevicePath)
    {
        string to = Normalised(toDevicePath);
        FileRecord target;

        if (fromDevicePath is not null && files.Remove(Normalised(fromDevicePath), out FileRecord? moved))
        {
            if (files.TryGetValue(to, out FileRecord? existing))
            {
                existing.Absorb(moved);
                target = existing;
            }
            else
            {
                moved.Path = to;
                files[to] = moved;
                target = moved;
            }
        }
        else
        {
            target = FileAt(to);
        }

        target.Deleted = false;
        Touched(target, processId);
    }

    /// <summary>Says what the monitor saw, once the session has delivered its last event.</summary>
    public MonitorEvidence Conclude(MonitorSessionFacts session, MonitorConclusion run)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(run);

        bool started = session.StartedAt is not null;
        FollowedProcess? root = started ? RootOf(run.Launched) : null;

        var reasons = new SortedSet<MonitorCoverageReason>(session.Reasons);

        // 🔴 A SESSION THAT NEVER STARTED ALWAYS SAYS WHY. An adapter that forgot the reason must not
        // leave a report that says "not started" and nothing else.
        if (!started && !reasons.Contains(MonitorCoverageReason.AccessDenied))
        {
            reasons.Add(MonitorCoverageReason.SessionNotStarted);
        }

        // 🔴 FROM THE SESSION'S STATISTICS ONLY - ADR-62. The buffer callback said zero while two
        // hundred thousand events were lost (A2, R3), and a loss blocks everything the monitor feeds
        // because nobody knows whose events went missing.
        if (session.EventsLost > 0 || session.BuffersLost > 0)
        {
            reasons.Add(MonitorCoverageReason.EventsLost);
        }

        // The application's start is what proves the session was hearing the run at all. Without it
        // nothing below can be attributed to the application, and an empty tree would read as an
        // application that did nothing.
        if (started && run.Launched is not null && root is null)
        {
            reasons.Add(MonitorCoverageReason.RootNotSeen);
        }

        MonitorCoverage coverage = !started ? MonitorCoverage.NotStarted
            : reasons.Count > 0 ? MonitorCoverage.Incomplete
            : MonitorCoverage.Complete;

        IReadOnlyList<FollowedProcess> members = root is null ? [] : TreeOf(root);
        var memberNumbers = members.Select(process => process.Start.SequenceNumber).ToHashSet();

        MonitoredProcess[] processes = members
            .OrderBy(process => process.Start.At.Ticks)
            .ThenBy(process => process.Start.ProcessId)
            .Select(process => Describe(process, process == root, run))
            .ToArray();

        // Counted from the root's end, never from the instant the launcher saw it: the launcher reads
        // its instant after the last output has been passed on, which is later.
        int? endedBefore = root?.End is { } rootEnd ? ChildEndsAtOrBefore(rootEnd.At) : null;

        MonitoredFile[] listed = files.Values
            .Select(file => file.Summarise(memberNumbers, endedBefore))
            .Where(file => file is not null)
            .Select(file => file!)
            .OrderByDescending(file => file.BytesWrittenByApplication + file.BytesReadByApplication)
            .ThenByDescending(file => file.BytesWrittenByOthers)
            .ThenBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();

        var outside = new OutsideDeviceActivity(
            members.Sum(process => process.FilesOpened),
            members.Sum(process => process.BytesWritten),
            members.Sum(process => process.BytesRead));

        return new MonitorEvidence(
            coverage,
            reasons.ToArray(),
            session.EventsLost,
            session.BuffersLost,
            session.StartedAt,
            started ? session.StoppedAt : null,
            processes,
            listed.Take(MonitorEvidence.FileLimit).ToArray(),
            Math.Max(0, listed.Length - MonitorEvidence.FileLimit),
            outside)
        {
            Problem = session.Problem,
            OnDevice = new ApplicationOnDevice(
                listed.Sum(file => file.BytesWrittenByApplication),
                listed.Sum(file => file.BytesReadByApplication),
                listed.Count(file => file.BytesWrittenByApplication > 0),
                listed.Sum(file => (long)file.FailedOperationsOfApplication),
                files.Values.Count(file => file.TouchedBy(memberNumbers))),
        };
    }

    /// <summary>The child of the host the run started, or null when the monitor never saw it start.</summary>
    /// <remarks>
    /// By its id AND by the window around the start, because the host can have started an earlier
    /// child that ended and left the same id behind.
    /// </remarks>
    private FollowedProcess? RootOf(LaunchedProcess? launched) =>
        launched is null
            ? null
            : followed.Values
                .Where(process => process.Child
                    && process.Start.ProcessId == launched.ProcessId
                    && process.Start.At.Ticks >= launched.StartRequestedAt.Ticks
                    && process.Start.At.Ticks <= launched.EndedAt.Ticks)
                .OrderBy(process => process.Start.At.Ticks)
                .FirstOrDefault();

    /// <summary>The root and everything started under it, also through a process that has ended.</summary>
    private IReadOnlyList<FollowedProcess> TreeOf(FollowedProcess root)
    {
        ILookup<long, FollowedProcess> children = followed.Values.ToLookup(process => process.Start.ParentSequenceNumber);
        var tree = new List<FollowedProcess> { root };

        for (int next = 0; next < tree.Count; next++)
        {
            tree.AddRange(children[tree[next].Start.SequenceNumber]);
        }

        return tree;
    }

    private static MonitoredProcess Describe(FollowedProcess process, bool root, MonitorConclusion run) => new(
        process.Start.ProcessId,
        process.Start.ParentProcessId,
        FileNameOf(process.Start.Image),
        root,
        process.Start.At,
        process.End?.At,
        process.End?.ExitCode,
        AliveAt(process, run.EvidenceClosedAt),
        AliveAt(process, run.ReleasedAt));

    private static bool AliveAt(FollowedProcess process, RunInstant at) =>
        process.Start.At.Ticks <= at.Ticks && (process.End is not { } end || end.At.Ticks > at.Ticks);

    /// <summary>The program's file name without its folder.</summary>
    /// <remarks>
    /// 🔴 HERE AS WELL AS IN THE ADAPTER. The folder of a program can carry a person's name, and the
    /// report promises the file name only (ADR-67), so the promise is kept where the report is made.
    /// </remarks>
    private static string FileNameOf(string image)
    {
        int separator = image.LastIndexOfAny(['\\', '/']);
        return separator >= 0 ? image[(separator + 1)..] : image;
    }

    /// <summary>A path from the root of our volume, as the report writes it.</summary>
    private static string Normalised(string devicePath)
    {
        string trimmed = devicePath.Trim('\\');
        return trimmed.Length == 0 ? "\\" : trimmed;
    }

    private FileRecord FileAt(string devicePath)
    {
        string path = Normalised(devicePath);

        if (!files.TryGetValue(path, out FileRecord? file))
        {
            file = new FileRecord(path);
            files[path] = file;
        }

        return file;
    }

    private void Touched(FileRecord file, int processId)
    {
        if (followedById.TryGetValue(processId, out FollowedProcess? member))
        {
            _ = file.Of(member.Start.SequenceNumber);
        }
    }

    /// <summary>How many children of the host had ended before this instant.</summary>
    private int ChildEndsBefore(RunInstant at)
    {
        int found = childEnds.BinarySearch(at.Ticks);

        if (found < 0)
        {
            return ~found;
        }

        // Several ends can share a tick. An operation at the very tick of an end counts before it.
        while (found > 0 && childEnds[found - 1] == at.Ticks)
        {
            found--;
        }

        return found;
    }

    /// <summary>How many children of the host had ended by this instant, the end at it included.</summary>
    private int ChildEndsAtOrBefore(RunInstant at)
    {
        int found = childEnds.BinarySearch(at.Ticks);

        if (found < 0)
        {
            return ~found;
        }

        while (found < childEnds.Count - 1 && childEnds[found + 1] == at.Ticks)
        {
            found++;
        }

        return found + 1;
    }

    /// <summary>Whether the operation did what it was asked - success and information, not warnings.</summary>
    private static bool Succeeded(uint status) => (status & 0x80000000) == 0;

    /// <summary>Whether the operation failed - the error severity, except a refused fast route.</summary>
    private static bool Failed(uint status) => (status & 0xC0000000) == 0xC0000000 && status != FastIoDisallowed;

    private static long Bytes(in IoEvent operation) => Math.Max(0, operation.Bytes);

    /// <summary>A descendant of the host, its end once seen, and its work outside our device.</summary>
    private sealed class FollowedProcess(ProcessStart start, bool child)
    {
        public ProcessStart Start { get; } = start;

        /// <summary>Whether the host started it itself. The application is one of these.</summary>
        public bool Child { get; } = child;

        public ProcessEnd? End { get; set; }

        public long FilesOpened { get; private set; }

        public long BytesWritten { get; private set; }

        public long BytesRead { get; private set; }

        /// <summary>Counts an operation that succeeded somewhere other than our volume.</summary>
        public void Outside(in IoEvent operation)
        {
            switch (operation.Operation)
            {
                case IoOperation.Open:
                    FilesOpened++;
                    break;
                case IoOperation.Write:
                    BytesWritten += MonitorEvidenceBuilder.Bytes(operation);
                    break;
                case IoOperation.Read:
                    BytesRead += MonitorEvidenceBuilder.Bytes(operation);
                    break;
            }
        }
    }

    /// <summary>What one followed process did to one file.</summary>
    private sealed class ProcessTally
    {
        public long Written { get; private set; }

        public long Read { get; private set; }

        public int Failed { get; private set; }

        public long? FirstFailureAt { get; private set; }

        public uint FirstFailureStatus { get; private set; }

        public int Flushes { get; private set; }

        public void Add(in IoEvent operation, bool succeeded, bool failed)
        {
            if (succeeded)
            {
                switch (operation.Operation)
                {
                    case IoOperation.Write:
                        Written += MonitorEvidenceBuilder.Bytes(operation);
                        break;
                    case IoOperation.Read:
                        Read += MonitorEvidenceBuilder.Bytes(operation);
                        break;
                    case IoOperation.Flush:
                        Flushes++;
                        break;
                }

                return;
            }

            if (!failed)
            {
                return;
            }

            Failed++;

            // The first by when it was asked, not by when it arrived: operations arrive as they end.
            if (FirstFailureAt is not { } first || operation.At.Ticks < first)
            {
                FirstFailureAt = operation.At.Ticks;
                FirstFailureStatus = operation.Status;
            }
        }

        public void Absorb(ProcessTally other)
        {
            Written += other.Written;
            Read += other.Read;
            Flushes += other.Flushes;
            Failed += other.Failed;

            if (other.FirstFailureAt is { } theirs && (FirstFailureAt is not { } ours || theirs < ours))
            {
                FirstFailureAt = theirs;
                FirstFailureStatus = other.FirstFailureStatus;
            }
        }
    }

    /// <summary>Everything seen about one file on our volume.</summary>
    private sealed class FileRecord(string path)
    {
        private readonly Dictionary<long, ProcessTally> byProcess = [];

        /// <summary>Bytes that reached the volume, from anybody, filed by how many children of the host had ended before.</summary>
        private readonly List<long> writtenAfterChildEnds = [];

        public string Path { get; set; } = path;

        public long WrittenByOthers { get; set; }

        public bool Deleted { get; set; }

        public ProcessTally Of(long sequenceNumber)
        {
            if (!byProcess.TryGetValue(sequenceNumber, out ProcessTally? tally))
            {
                tally = new ProcessTally();
                byProcess[sequenceNumber] = tally;
            }

            return tally;
        }

        /// <summary>Whether any of these processes did anything to the file, an open included.</summary>
        public bool TouchedBy(HashSet<long> members) => byProcess.Keys.Any(members.Contains);

        public void Wrote(int childEndsBefore, long bytes)
        {
            while (writtenAfterChildEnds.Count <= childEndsBefore)
            {
                writtenAfterChildEnds.Add(0);
            }

            writtenAfterChildEnds[childEndsBefore] += bytes;
        }

        public void Absorb(FileRecord other)
        {
            foreach ((long number, ProcessTally tally) in other.byProcess)
            {
                Of(number).Absorb(tally);
            }

            for (int index = 0; index < other.writtenAfterChildEnds.Count; index++)
            {
                Wrote(index, other.writtenAfterChildEnds[index]);
            }

            WrittenByOthers += other.WrittenByOthers;
        }

        /// <summary>The file as the report lists it, or null when it does not belong in the list.</summary>
        /// <remarks>
        /// Listed when the application did anything to it - a failed open included, which is how a
        /// write-protected device first shows - when anybody wrote to it, the system's paging
        /// included, or when it was deleted. A file the indexer or an antivirus only opened and read
        /// stays out.
        /// </remarks>
        public MonitoredFile? Summarise(HashSet<long> members, int? childEndsBeforeApplicationEnded)
        {
            var application = new ProcessTally();
            bool touched = false;
            long others = WrittenByOthers;

            foreach ((long number, ProcessTally tally) in byProcess)
            {
                if (members.Contains(number))
                {
                    application.Absorb(tally);
                    touched = true;
                }
                else
                {
                    // A process the host started for itself writes as anybody else does.
                    others += tally.Written;
                }
            }

            if (!touched && application.Written + others == 0 && writtenAfterChildEnds.Sum() == 0 && !Deleted)
            {
                return null;
            }

            long? afterEnded = childEndsBeforeApplicationEnded is { } from
                ? writtenAfterChildEnds.Skip(from).Sum()
                : null;

            return new MonitoredFile(
                Path,
                application.Written,
                application.Read,
                application.Failed,
                application.FirstFailureAt is null ? null : application.FirstFailureStatus,
                application.Flushes,
                others,
                afterEnded,
                Deleted);
        }
    }
}
