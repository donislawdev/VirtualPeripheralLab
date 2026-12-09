using Vpl.Core.Runs;

namespace Vpl.Application.Tests.Fakes;

/// <summary>A clock whose every reading is one second after the one before.</summary>
/// <remarks>
/// A frequency of 1000 ticks a second, started at tick 5000, so the n-th reading after the start
/// is n seconds into the run - a test reads the order of two instants from their values alone.
/// </remarks>
internal sealed class SteppingClock : IRunClock
{
    public const long Frequency = 1000;

    public static readonly DateTimeOffset StartedAtUtc = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private long ticks = 5000;

    public int Starts { get; private set; }

    public RunClockAnchor Start()
    {
        Starts++;
        return new RunClockAnchor(new RunInstant(ticks), Frequency, StartedAtUtc);
    }

    public RunInstant Now()
    {
        ticks += Frequency;
        return new RunInstant(ticks);
    }
}
