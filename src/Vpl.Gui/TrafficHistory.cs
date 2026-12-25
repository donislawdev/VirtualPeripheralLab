namespace Vpl.Gui;

/// <summary>What went through the device in one second.</summary>
/// <param name="Written">Bytes written.</param>
/// <param name="Read">Bytes read.</param>
public readonly record struct TrafficSecond(long Written, long Read);

/// <summary>The last minute of traffic, a second at a time, worked out from totals that only grow.</summary>
/// <remarks>
/// The session says how much was written and read in all. A total answers "did my program save anything", and
/// a minute of seconds answers "is it saving now, or does it hang", which is the question somebody has who has
/// just switched a slow device on.
/// </remarks>
/// <param name="time">The clock. A test puts its own in.</param>
public sealed class TrafficHistory(TimeProvider time)
{
    /// <summary>How many seconds are kept.</summary>
    public const int Length = 60;

    private readonly TrafficSecond[] seconds = new TrafficSecond[Length];
    private readonly long begun = time.GetTimestamp();
    private long secondsSeen;
    private TrafficSecond totalBefore;

    /// <summary>The totals as they were last told.</summary>
    public TrafficSecond Total { get; private set; }

    /// <summary>The seconds that are over, the oldest first. Empty ones stand for the time before the device.</summary>
    public IReadOnlyList<TrafficSecond> Seconds => seconds;

    /// <summary>The last second that is over.</summary>
    public TrafficSecond Last => seconds[^1];

    /// <summary>
    /// What the top of a drawing stands for: the busiest second, doubled up from 1 KB. A step that wide keeps
    /// the scale still while the traffic changes a little.
    /// </summary>
    public long Scale
    {
        get
        {
            long busiest = seconds.Max(second => Math.Max(second.Written, second.Read));
            long scale = 1024;

            while (scale < busiest)
            {
                scale *= 2;
            }

            return scale;
        }
    }

    /// <summary>Takes the totals as they are now.</summary>
    /// <param name="written">Bytes written since the device was ready.</param>
    /// <param name="read">Bytes read since the device was ready.</param>
    /// <returns>Whether a second ended, so there is something new to draw.</returns>
    public bool Take(long written, long read)
    {
        long over = (long)time.GetElapsedTime(begun).TotalSeconds;
        long ended = over - secondsSeen;
        Total = new TrafficSecond(written, read);

        if (ended <= 0)
        {
            return false;
        }

        // A window that was held up for longer than a second cannot know in which one the bytes came. They go
        // into the last, and the others are empty, which is what the person saw as well: nothing, then all of it.
        int moved = (int)Math.Min(ended, Length);
        Array.Copy(seconds, moved, seconds, 0, Length - moved);
        Array.Clear(seconds, Length - moved, moved);
        seconds[^1] = new TrafficSecond(written - totalBefore.Written, read - totalBefore.Read);
        totalBefore = Total;
        secondsSeen = over;
        return true;
    }
}
