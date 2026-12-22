using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>Who asked for one thing to be flushed - a file, or the whole volume - and in what order.</summary>
internal sealed class FlushLog
{
    /// <summary>The number of each process's last flush.</summary>
    private readonly Dictionary<long, int> lastOf = [];

    /// <summary>How many flushes there were so far.</summary>
    public int Count { get; private set; }

    public void Add(long process) => lastOf[process] = ++Count;

    /// <summary>The processes that flushed after the given count.</summary>
    public IEnumerable<long> Since(int seen) =>
        lastOf.Where(flush => flush.Value > seen).Select(flush => flush.Key);
}

/// <summary>Which bytes written to one file a later flush covered.</summary>
/// <remarks>
/// 🔴 THE ORDER IS KEPT AS THE EVENTS COME, AND WHOSE THEY WERE IS ASKED AT THE END. Which processes are
/// the application's is known only once it has ended, so nothing here may assume it. For every writer
/// and every process that flushed after it, one number is kept: how much of the writer's work that
/// process's last flush covered. At the end the largest among the application's own processes wins.
/// Memory therefore grows with the processes that touch a file and never with how often they write.
///
/// ⚠️ A FLUSH OF THE VOLUME DOES NOT WALK THE FILES. Each file catches up with the volume's flushes at its
/// next write and once more at the end, so a flush costs the same on a volume of ten files and of a
/// million.
///
/// Events arrive as the operations END, so a flush covers the writes that ended before it did. For a
/// program that writes and flushes at the same time on two threads that is the reading in its favour.
/// </remarks>
/// <param name="volume">The flushes of the whole volume, shared by every file on it.</param>
internal sealed class FlushCoverage(FlushLog volume)
{
    private readonly FlushLog file = new();

    private readonly Dictionary<long, Writer> writers = [];

    /// <summary>Bytes that reached the volume without anybody asking to write them, while nobody ever has.</summary>
    /// <remarks>
    /// Measured 2026-12-22 (OBS-120): a file written through a mapping has no write request at all,
    /// only the system's paging. An ordinary file has its request first and its paging after, so one
    /// request is enough to know the paging was that request's.
    /// </remarks>
    private Writer? mapping;

    private bool requested;

    /// <summary>A process asked for the file to be flushed, and it was.</summary>
    public void Flushed(long process) => file.Add(process);

    /// <summary>A followed process asked to write, and the write succeeded.</summary>
    public void Wrote(long process, long bytes, RunInstant at)
    {
        SomebodyAskedToWrite();

        if (!writers.TryGetValue(process, out Writer? writer))
        {
            writer = new Writer();
            writers[process] = writer;
        }

        writer.CatchUp(file, volume, at);
        writer.Add(bytes, at);
    }

    /// <summary>Anybody asked to write, so what is paged from here on is that request's.</summary>
    public void SomebodyAskedToWrite()
    {
        requested = true;
        mapping = null;
    }

    /// <summary>The system moved pages of the file to the volume.</summary>
    public void Paged(long bytes, RunInstant at)
    {
        if (requested)
        {
            return;
        }

        mapping ??= new Writer();
        mapping.CatchUp(file, volume, at);
        mapping.Add(bytes, at);
    }

    /// <summary>What each of these processes wrote, and how much of it none of them flushed.</summary>
    public IReadOnlyList<(long Process, WrittenWork Work)> Of(HashSet<long> members) =>
        writers.Where(writer => members.Contains(writer.Key))
            .Select(writer => (writer.Key, writer.Value.Against(members, file, volume)))
            .ToArray();

    /// <summary>What reached the volume from a mapping, and how much of it none of these processes flushed, or null when nothing did.</summary>
    public WrittenWork? Mapped(HashSet<long> members) => mapping?.Against(members, file, volume);

    /// <summary>One writer's work on the file, and what each later flush covered of it.</summary>
    private sealed class Writer
    {
        /// <summary>What the last flush of each process covered, and when the writer went on after it.</summary>
        private readonly Dictionary<long, (long Bytes, RunInstant? WentOnAt)> covered = [];

        private long written;
        private RunInstant? first;
        private RunInstant last;
        private int fileFlushesSeen;
        private int volumeFlushesSeen;

        public void Add(long bytes, RunInstant at)
        {
            written += bytes;
            first ??= at;
            last = at;
        }

        /// <summary>Counts the flushes since the last look as covering everything written so far.</summary>
        public void CatchUp(FlushLog file, FlushLog volume, RunInstant? goingOnAt)
        {
            // Asked at every write of every file, and almost always nothing was flushed in between.
            if (fileFlushesSeen == file.Count && volumeFlushesSeen == volume.Count)
            {
                return;
            }

            foreach (long process in file.Since(fileFlushesSeen).Concat(volume.Since(volumeFlushesSeen)))
            {
                covered[process] = (written, goingOnAt);
            }

            fileFlushesSeen = file.Count;
            volumeFlushesSeen = volume.Count;
        }

        public WrittenWork Against(HashSet<long> members, FlushLog file, FlushLog volume)
        {
            CatchUp(file, volume, goingOnAt: null);

            // Nothing covered it yet, so all of it is left, from the very first write.
            (long Bytes, RunInstant? WentOnAt) best = (0, first);

            foreach ((long process, (long Bytes, RunInstant? WentOnAt) flush) in covered)
            {
                if (flush.Bytes > best.Bytes && members.Contains(process))
                {
                    best = flush;
                }
            }

            return new WrittenWork(first ?? last, last, written - best.Bytes, best.WentOnAt ?? last);
        }
    }
}

/// <summary>What one writer did to one file.</summary>
/// <param name="From">When it first wrote.</param>
/// <param name="To">When it last wrote.</param>
/// <param name="Unflushed">How many of its bytes no flush covered.</param>
/// <param name="UnflushedFrom">When the first of those was written. Says nothing when there are none.</param>
internal readonly record struct WrittenWork(RunInstant From, RunInstant To, long Unflushed, RunInstant UnflushedFrom);
