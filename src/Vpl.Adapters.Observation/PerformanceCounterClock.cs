using System.Diagnostics;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Observation;

/// <summary>The run's one clock: the system's performance counter - runInstant in the glossary.</summary>
/// <remarks>
/// 🔴 THE SAME COUNTER EVERY ADAPTER STAMPS WITH - ADR-62, A3. Stopwatch.GetTimestamp is the
/// performance counter, the switchboard and the launcher read it directly, and the monitor's
/// session hands its events over in the same units (PROCESS_TRACE_MODE_RAW_TIMESTAMP, frequency
/// equal to Stopwatch.Frequency in all six arms of A2). Any instant one adapter took can therefore
/// be compared with any other.
///
/// The wall clock is read once, beside the first reading of the counter, and only for display.
/// </remarks>
public sealed class PerformanceCounterClock : IRunClock
{
    /// <inheritdoc/>
    public RunClockAnchor Start()
    {
        long counter = Stopwatch.GetTimestamp();
        DateTimeOffset wall = DateTimeOffset.UtcNow;
        return new RunClockAnchor(new RunInstant(counter), Stopwatch.Frequency, wall);
    }

    /// <inheritdoc/>
    public RunInstant Now() => new(Stopwatch.GetTimestamp());
}
