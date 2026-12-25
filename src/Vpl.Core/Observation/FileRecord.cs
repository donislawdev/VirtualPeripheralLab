using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>What one followed process did to one file.</summary>
internal sealed class ProcessTally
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
internal sealed class FileRecord(string path, FlushLog volumeFlushes)
{
    /// <summary>The folder Windows keeps on every volume for itself.</summary>
    private const string WindowsOwnFolder = "System Volume Information\\";

    private readonly Dictionary<long, ProcessTally> byProcess = [];

    /// <summary>Bytes that reached the volume, from anybody, filed by how many children of the host had ended before.</summary>
    private readonly List<long> writtenAfterChildEnds = [];

    public string Path { get; set; } = path;

    /// <summary>What was written to it and never flushed after.</summary>
    public FlushCoverage Coverage { get; private set; } = new(volumeFlushes);

    /// <summary>Whether anybody opened it as a folder.</summary>
    /// <remarks>
    /// The system writes a folder's own entries as paging nobody asked for, exactly as it writes a
    /// mapped file, so without this every program that made a folder would look like one that mapped it.
    /// </remarks>
    public bool Folder { get; set; }

    /// <summary>The program that wrote to it last, kept only by a manual session. Empty when nobody knows its name.</summary>
    public string? LastWrittenBy { get; set; }

    /// <summary>
    /// Whether a program was refused something on this file after it last wrote to it, so it knows that not all of it
    /// was stored. Kept only by a manual session.
    /// </summary>
    public bool ProgramWasTold { get; set; }

    /// <summary>Whether Windows keeps it for itself: in its own folder, or one of the hidden files NTFS is made of.</summary>
    public bool IsWindowsOwn =>
        Path.StartsWith('$') || Path.StartsWith(WindowsOwnFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a person would look for it on the device: a program wrote to it and nobody deleted it.</summary>
    /// <remarks>Without the streams beside a file, which Explorer adds to a downloaded one and which have no name of their own.</remarks>
    public bool HoldsWhatAProgramWrote =>
        LastWrittenBy is not null && !Deleted && !Folder && !IsRoot && !IsWindowsOwn && !Path.Contains(':');

    /// <summary>The path of the root folder.</summary>
    public const string Root = "\\";

    /// <summary>Whether this is the root, which stands for the volume itself.</summary>
    public bool IsRoot => Path == Root;

    public long WrittenByOthers { get; set; }

    /// <summary>Whether it is gone. What it held is kept until its name is used again, because a deletion can be taken back.</summary>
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
        Coverage = other.Coverage;
        Folder = other.Folder;
        LastWrittenBy = other.LastWrittenBy ?? LastWrittenBy;
    }

    /// <summary>A followed process flushed it - the whole volume, when it is the root.</summary>
    public void Flushed(long process)
    {
        if (IsRoot)
        {
            volumeFlushes.Add(process);
        }
        else
        {
            Coverage.Flushed(process);
        }
    }

    /// <summary>The bytes it held are gone, so nothing written before can be left unflushed.</summary>
    public void ForgetContent() => Coverage = new FlushCoverage(volumeFlushes);

    /// <summary>When these processes wrote to it and what they left unflushed, or null when they never wrote.</summary>
    /// <remarks>
    /// Not for a file that is gone, since nothing of it is left to lose, and not for the folder Windows
    /// keeps on every volume for itself, which a program reaches only through Windows (OBS-119).
    ///
    /// Bytes from a mapping count only when nobody asked to write the file at all and the
    /// application had it open. Who mapped it is not known, so neither is whose they are.
    /// </remarks>
    public WrittenFile? WrittenBy(HashSet<long> members, HashSet<long> alive)
    {
        if (!CanLoseContent)
        {
            return null;
        }

        IReadOnlyList<(long Process, WrittenWork Work)> works = Coverage.Of(members);

        if (works.Count == 0)
        {
            return MappedBy(members) is { } mapped ? Written([mapped], FileWriter.Unknown) : null;
        }

        bool stillRunning = works.Any(each => each.Work.Unflushed > 0 && alive.Contains(each.Process));
        return Written(
            [.. works.Select(each => each.Work)], stillRunning ? FileWriter.StillRunning : FileWriter.Ended);
    }

    /// <summary>The file as one the application wrote, or null when it did not or when the file is gone.</summary>
    /// <remarks>Any writer still running counts here, flushed or not: it could still have gone on with the file.</remarks>
    public ApplicationFile? ByApplication(HashSet<long> members, HashSet<long> alive)
    {
        if (!CanLoseContent)
        {
            return null;
        }

        long[] writers = [.. Coverage.Of(members).Select(each => each.Process)];

        if (writers.Length == 0 && MappedBy(members) is null)
        {
            return null;
        }

        FileWriter seen = writers.Any(alive.Contains) ? FileWriter.StillRunning : FileWriter.Ended;
        FileWriter writer = writers.Length == 0 ? FileWriter.Unknown : seen;

        return new ApplicationFile(
            Path, writer, WasTold: byProcess.Any(entry => members.Contains(entry.Key) && entry.Value.Failed > 0));
    }

    /// <summary>Whether somebody else was seen writing it and nothing says the tree did.</summary>
    /// <remarks>A name nobody was seen writing to is not among them: a second name of a file looks like that.</remarks>
    public bool OnlyOthersWrote(HashSet<long> members)
    {
        if (Coverage.Of(members).Count > 0)
        {
            return false;
        }

        return WrittenByOthers > 0
            || byProcess.Any(entry => !members.Contains(entry.Key) && entry.Value.Written > 0)
            || (!TouchedBy(members) && Coverage.Mapped(members) is not null);
    }

    /// <summary>Whether there is content here that belongs to an application: not in a file that is gone, nor in Windows' own folder.</summary>
    private bool CanLoseContent =>
        !Deleted && !Path.StartsWith(WindowsOwnFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>What reached the file from a mapping one of these processes may have made, or null.</summary>
    private WrittenWork? MappedBy(HashSet<long> members) =>
        !Folder && !IsRoot && TouchedBy(members) ? Coverage.Mapped(members) : null;

    private WrittenFile Written(WrittenWork[] works, FileWriter writer)
    {
        WrittenWork[] left = [.. works.Where(work => work.Unflushed > 0)];

        UnflushedFile? unflushed = left.Length == 0
            ? null
            : new UnflushedFile(
                Path,
                left.Sum(work => work.Unflushed),
                left.Select(work => work.UnflushedFrom).MinBy(at => at.Ticks),
                left.Select(work => work.To).MaxBy(at => at.Ticks),
                writer);

        return new WrittenFile(
            works.Select(work => work.From).MinBy(at => at.Ticks),
            works.Select(work => work.To).MaxBy(at => at.Ticks),
            unflushed);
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
            Deleted)
        {
            // Nothing of a file that is gone is left to lose.
            BytesWrittenAfterLastFlush = Deleted ? 0 : Coverage.Of(members).Sum(each => each.Work.Unflushed),
        };
    }
}

/// <summary>What the application's tree wrote to one file.</summary>
/// <param name="From">When it first wrote.</param>
/// <param name="To">When it last wrote.</param>
/// <param name="Unflushed">What it left unflushed, or null when nothing.</param>
internal sealed record WrittenFile(RunInstant From, RunInstant To, UnflushedFile? Unflushed);
