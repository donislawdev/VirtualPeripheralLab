namespace Vpl.Core.Devices;

/// <summary>One device's cumulative counters, read at one moment.</summary>
/// <remarks>
/// 🔴 A SNAPSHOT, NOT A STEP'S EVIDENCE - ADR-59. The counters on the port grow for the whole
/// life of a device, so on their own they say what the device did since it was created, not
/// what one timeline step did. The switchboard records one of these at every switch and the
/// closed evidence records one more at the end, and the difference of two is what the device
/// did in between. Until W14 a step's effect was read off the whole run's counters, so a step
/// of the same kind as an earlier one inherited its refusals.
///
/// Every counter a fault's effect can rest on is here, because the evidence is per fault
/// (architecture 5a) and a snapshot missing one would make a step of that fault unjudgeable.
/// ServedOperations travels with them for the reason it does on the report: it is what tells
/// "the fault did nothing" apart from "nothing came near the device while the fault held".
/// </remarks>
public readonly record struct FaultCounters(
    long ServedOperations,
    long RefusedOperations,
    long AlteredBytes,
    long DelayedOperations,
    long UnflushedBytes,
    long FlushedBytes,
    long FlushRequests,
    long FrequencyCandidates,
    long FrequencyStrikes)
{
    /// <summary>What the device did between an earlier snapshot and this one.</summary>
    /// <remarks>
    /// Every counter only ever grows, so each difference is zero or more. UnflushedBytes keeps
    /// that promise too, because the port defines it as held now plus dropped so far - a cache
    /// dropped at a switch moves bytes from one half of the sum to the other.
    /// </remarks>
    public FaultCounters Since(FaultCounters earlier) => new(
        ServedOperations - earlier.ServedOperations,
        RefusedOperations - earlier.RefusedOperations,
        AlteredBytes - earlier.AlteredBytes,
        DelayedOperations - earlier.DelayedOperations,
        UnflushedBytes - earlier.UnflushedBytes,
        FlushedBytes - earlier.FlushedBytes,
        FlushRequests - earlier.FlushRequests,
        FrequencyCandidates - earlier.FrequencyCandidates,
        FrequencyStrikes - earlier.FrequencyStrikes);

    /// <summary>The counters an executor holds now, read through the port.</summary>
    /// <remarks>
    /// ⚠️ NINE READS ONE AFTER ANOTHER, NOT ONE MOMENT - the switchboard takes its snapshots under
    /// its own lock, and the port has no such call. Used where only the system can be using the
    /// device, as an application is about to start (ADR-66): an operation landing between two
    /// reads moves one count across that boundary and no more, and the period it opens is read
    /// against the closed evidence, which comes later, so no difference can go below zero.
    /// </remarks>
    public static FaultCounters ReadFrom(IDeviceExecutor device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return new FaultCounters(
            device.ServedOperations,
            device.RefusedOperations,
            device.AlteredBytes,
            device.DelayedOperations,
            device.UnflushedBytes,
            device.FlushedBytes,
            device.FlushRequests,
            device.FrequencyCandidates,
            device.FrequencyStrikes);
    }

    /// <summary>Whether any operation reached the device, served or refused.</summary>
    /// <remarks>
    /// Both halves, because the port counts a refused operation in RefusedOperations and never
    /// in ServedOperations - a step of write-error that refused everything it met served
    /// nothing, and it still met the application.
    /// </remarks>
    public bool AnyOperation => ServedOperations > 0 || RefusedOperations > 0;
}
