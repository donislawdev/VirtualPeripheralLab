using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.Versioning;
using Vpl.Core.Observation;

namespace Vpl.Adapters.Observation;

/// <summary>Reads the events a session delivers: copies each one, and decodes it on a thread of its own.</summary>
/// <remarks>
/// The thread that delivers only copies the event into a queue, so that losses measure the reading rather
/// than the decoding (A2). One decoding thread takes the queue in order and feeds the pure join and builder.
/// </remarks>
/// <param name="join">What the decoded events are fed to. The decoder's own until <see cref="Finish"/> returns.</param>
/// <param name="stopPatience">How long the end waits for the decoder.</param>
/// <param name="describedAsMeasured">Whether the system describes this kind of event with the fields the decoder was measured on.</param>
[SupportedOSPlatform("windows")]
internal sealed class KernelEventReading(
    KernelFileJoin join, TimeSpan stopPatience, Func<byte[], int, KernelLayout, bool> describedAsMeasured) : IDisposable
{
    /// <summary>The most events waiting to be decoded. Beyond it an event is dropped and counted as lost.</summary>
    /// <remarks>
    /// Bounds the memory a run can take when the decoder falls behind a machine writing flat out, at
    /// roughly the size of the events waiting. A dropped event is counted, never silent.
    /// </remarks>
    internal const int QueueCapacity = 1 << 18;

    private readonly BlockingCollection<CopiedEvent> queue = new(QueueCapacity);
    private readonly ManualResetEventSlim firstEvent = new(false);

    // Touched by the decoding thread only, until it has stopped.
    private readonly SortedSet<MonitorCoverageReason> reasons = [];
    private readonly Dictionary<(Guid Provider, ushort Id), bool> readableKinds = [];
    private readonly SortedSet<string> unreadKinds = new(StringComparer.Ordinal);
    private string problem = string.Empty;
    private long lastTimestamp = long.MinValue;
    private long undecoded;

    private Thread? decoder;
    private volatile bool abandoned;
    private volatile bool misread;
    private long dropped;

    /// <summary>What the decoder found wrong. Read once <see cref="Finish"/> has returned.</summary>
    public IReadOnlyCollection<MonitorCoverageReason> Reasons => reasons;

    /// <summary>Events that arrived and were not read. Read once <see cref="Finish"/> has returned.</summary>
    public long NotRead => Interlocked.Read(ref dropped) + undecoded;

    /// <summary>Whether anything that arrived was not read. Can be asked while the decoder works.</summary>
    public bool MissedSome => misread || Interlocked.Read(ref dropped) > 0;

    /// <summary>The time of the last event taken, on the run's clock. Can be asked while the decoder works.</summary>
    public long ReadUpTo => Interlocked.Read(ref lastTimestamp);

    /// <summary>What the decoder found wrong, in words, empty when nothing. Read once <see cref="Finish"/> has returned.</summary>
    /// <remarks>
    /// Events this side let go are told apart from the ones the system lost: the report adds the two
    /// together, and what to do about them differs.
    /// </remarks>
    public string Problem
    {
        get
        {
            string words = unreadKinds.Count == 0
                ? problem
                : MonitorProblem.Join(problem, "Events not read: " + string.Join(", ", unreadKinds) + ".");
            long tooFast = Interlocked.Read(ref dropped);

            return tooFast == 0
                ? words
                : MonitorProblem.Join(words, string.Create(CultureInfo.InvariantCulture, $"{tooFast} events came faster than they could be read."));
        }
    }

    /// <summary>Starts the decoding thread.</summary>
    public void Start()
    {
        decoder = new Thread(Decode) { IsBackground = true, Name = "vpl-monitor-decoder" };
        decoder.Start();
    }

    /// <summary>Waits for the first event, at most this long.</summary>
    public bool HeardSomethingWithin(TimeSpan patience) => firstEvent.Wait(patience);

    /// <summary>Takes a copy of one event, or counts it as lost. Called on the thread the system delivers on.</summary>
    public void Take(in EtwNative.EVENT_HEADER header, ReadOnlySpan<byte> data)
    {
        int length = KernelEvents.HeaderLength + data.Length;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
        bool queued = false;

        try
        {
            KernelEvents.CopyInto(header, data, buffer.AsSpan(0, length));
            queued = queue.TryAdd(new CopiedEvent(buffer, length));
        }
        catch (InvalidOperationException)
        {
            // The queue was closed by a stop that gave up waiting for the reader. Nothing reads it now.
        }
        catch (ArgumentException)
        {
            // A pooled array shorter than asked for. The copy refused rather than write past it.
        }

        if (!queued)
        {
            // 🔴 COUNTED, because the session's statistics never see an event this side dropped.
            ArrayPool<byte>.Shared.Return(buffer);
            _ = Interlocked.Increment(ref dropped);
        }

        if (!firstEvent.IsSet)
        {
            firstEvent.Set();
        }
    }

    /// <summary>Takes every event still queued, then hands the builder to the run's thread.</summary>
    public void Finish()
    {
        queue.CompleteAdding();

        if (decoder is not null && !decoder.Join(stopPatience))
        {
            // The builder belongs to the decoder until it stops, so it is told to stop, and whatever it
            // did not reach is counted as lost rather than read twice from two threads.
            abandoned = true;
            _ = decoder.Join(stopPatience);
        }
    }

    /// <summary>Gives up on whatever is still queued, for an end whose evidence is not going to be read.</summary>
    public void Abandon()
    {
        abandoned = true;
        queue.CompleteAdding();
    }

    /// <summary>Lets go of the wait for the first event.</summary>
    /// <remarks>The queue is left to the collector: a decoder told to give up may still be inside it.</remarks>
    public void Dispose() => firstEvent.Dispose();

    private void Decode()
    {
        foreach (CopiedEvent copied in queue.GetConsumingEnumerable())
        {
            try
            {
                if (abandoned)
                {
                    undecoded++;
                    continue;
                }

                DecodeOne(copied.Buffer, copied.Length);
            }
#pragma warning disable CA1031 // everything: the monitor never ends a run, and what went wrong is kept for the evidence
            catch (Exception unexpected)
#pragma warning restore CA1031
            {
                // A decoder that threw read nothing it can vouch for, which is what this reason says. The
                // first one speaks for the rest: the same mistake can come back with every event of a run.
                misread = true;
                reasons.Add(MonitorCoverageReason.UnknownEventLayout);
                problem = problem.Length == 0 ? unexpected.Message : problem;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(copied.Buffer);
            }
        }
    }

    private void DecodeOne(byte[] buffer, int length)
    {
        ReadOnlySpan<byte> copied = buffer.AsSpan(0, length);
        long timestamp = KernelEvents.TimestampOf(copied);

        // 🔴 READ IN EVERY RUN, NOT ASSUMED - architecture 5e. Delivery was in time order on 1 005 433
        // events of one machine (probe A2), and the tree is built as events arrive.
        if (timestamp < lastTimestamp)
        {
            reasons.Add(MonitorCoverageReason.OutOfOrder);
        }
        else
        {
            Interlocked.Exchange(ref lastTimestamp, timestamp);
        }

        KernelLayout? layout = KernelEvents.LayoutOf(copied, out Guid provider, out ushort id, out byte version, out bool sixtyFourBit);

        if (layout is null)
        {
            return;
        }

        if (version != layout.Version || !sixtyFourBit)
        {
            Unread(provider, id, version);
            return;
        }

        if (!readableKinds.TryGetValue((provider, id), out bool readable))
        {
            readable = describedAsMeasured(buffer, length, layout);
            readableKinds[(provider, id)] = readable;
        }

        if (!readable || !KernelEvents.TryDecode(layout, copied, out KernelRecord record))
        {
            Unread(provider, id, version);
            return;
        }

        join.Take(record);
    }

    private void Unread(Guid provider, ushort id, byte version)
    {
        misread = true;
        reasons.Add(MonitorCoverageReason.UnknownEventLayout);
        string source = provider == KernelEvents.KernelFile ? "Kernel-File" : "Process";
        _ = unreadKinds.Add(string.Create(CultureInfo.InvariantCulture, $"{source} {id} version {version}"));
    }

    /// <summary>One event as the callback copied it: the header, then the data.</summary>
    private readonly record struct CopiedEvent(byte[] Buffer, int Length);
}
