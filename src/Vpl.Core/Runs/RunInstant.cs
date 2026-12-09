using System.Globalization;

namespace Vpl.Core.Runs;

/// <summary>One reading of the performance counter, taken by an adapter - runInstant in the glossary.</summary>
/// <remarks>
/// 🔴 EVERY MOMENT OF A RUN IS ON THIS ONE CLOCK - ADR-62, architecture 5e. The switch of a step,
/// the start and end of the application, the close of the evidence, the release and, from A4b-2,
/// every event of the input-output monitor. The guest's wall clock drifts from this counter by
/// more than a second in fourteen (A2, measured 2026-11-03), so "before the fault or after it"
/// asked across two clocks is wrong by a second.
///
/// The core never reads the counter. It receives instants as data and compares them, which is why
/// this type has no way to ask for the current one.
/// </remarks>
/// <param name="Ticks">The raw counter value, in the counter's own units.</param>
public readonly record struct RunInstant(long Ticks);

/// <summary>Where a run's clock starts, and how its instants become seconds.</summary>
/// <remarks>
/// 🔴 ONE PAIR OF ANCHORS, READ ONCE - ADR-67 point 3. The wall clock is taken only here and only
/// for showing a person when the run happened. Every other time a report gives is seconds from
/// Start on the counter, so the order of two moments never depends on the wall clock.
/// </remarks>
/// <param name="Start">The counter at the moment the run started.</param>
/// <param name="Frequency">How many counter units make a second. Always above zero.</param>
/// <param name="StartedAtUtc">The wall clock at the same moment, for display only.</param>
public sealed record RunClockAnchor(RunInstant Start, long Frequency, DateTimeOffset StartedAtUtc)
{
    /// <summary>How many counter units make a second.</summary>
    /// <remarks>Refused at zero or below, where every conversion would divide by it.</remarks>
    public long Frequency { get; } = Frequency > 0
        ? Frequency
        : throw new ArgumentOutOfRangeException(nameof(Frequency), Frequency, "A counter frequency must be above zero.");

    /// <summary>How many seconds after the start of the run an instant lies. Negative before it.</summary>
    public double SecondsTo(RunInstant at) => (at.Ticks - Start.Ticks) / (double)Frequency;

    /// <summary>The start of the run as a report writes it: UTC, to the tenth of a microsecond.</summary>
    public string StartedAtUtcText =>
        StartedAtUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
}
