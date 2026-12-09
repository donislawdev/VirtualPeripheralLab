using Vpl.Core.Runs;

namespace Vpl.Core.Devices;

/// <summary>
/// Everything a run knows about its device, taken in one call once the application has ended.
/// </summary>
/// <remarks>
/// 🔴 ONE MOMENT FOR THE WHOLE REPORT - ADR-59, R09. Until W14 the run read its counters one
/// after another and kept the switch positions as a LIVE array, so a switch landing after the
/// application ended - the system's lazy writer, a deferred write-protect coming back - could
/// change the array between the line that counted it and the line that printed it. Here the
/// schedule is stopped first and everything is copied in the same call, so nothing the device
/// does during teardown reaches the evidence.
///
/// Immutable and copied. The lists are the executor's own copies, never its working arrays.
/// </remarks>
/// <param name="Counters">The device's counters at the moment the evidence closed.</param>
/// <param name="MediumBytesWritten">The medium's accepted byte count at that moment.</param>
/// <param name="FiredAtBytes">
/// The byte count at which each scheduled switch happened, or -1 where it did not - one per
/// schedule entry, in schedule order.
/// </param>
/// <param name="CountersAtSwitch">
/// The counters recorded at the moment of each switch, one per schedule entry. An entry that
/// never switched carries zeroes, and FiredAtBytes says which those are.
/// </param>
/// <param name="MediumReportedProtected">Whether the system, asked back, holds the medium read only.</param>
/// <param name="DeferredArmingProblem">What stopped a switch that owed a system call, if anything.</param>
/// <param name="FaultFreeBytes">
/// The free space the system reported once no-space was armed, or null when it never was - ADR-65.
/// Last and defaulted, because every evidence that never held that fault has nothing to say here.
/// </param>
public sealed record ClosedEvidence(
    FaultCounters Counters,
    long MediumBytesWritten,
    IReadOnlyList<long> FiredAtBytes,
    IReadOnlyList<FaultCounters> CountersAtSwitch,
    bool MediumReportedProtected,
    string? DeferredArmingProblem,
    long? FaultFreeBytes = null)
{
    /// <summary>The run instant of each scheduled switch, or null where it did not happen - one per schedule entry.</summary>
    /// <remarks>
    /// Beside FiredAtBytes and taken in the same moment of the same switch: the byte count is the
    /// position that makes a run repeatable (D24), this is when it happened on the run's one clock
    /// (ADR-62). Empty from an executor that records no instants, which every reader treats as
    /// "not known" rather than as "never switched".
    /// </remarks>
    public IReadOnlyList<RunInstant?> FiredAt { get; init; } = [];

    /// <summary>The evidence of an executor that holds no device.</summary>
    public static ClosedEvidence Nothing { get; } = new(default, 0, [], [], false, null);
}
