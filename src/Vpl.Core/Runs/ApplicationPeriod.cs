using Vpl.Core.Devices;

namespace Vpl.Core.Runs;

/// <summary>
/// What the device did while the application ran: from just before it was started to the close
/// of the evidence just after it ended - ADR-66.
/// </summary>
/// <remarks>
/// 🔴 THE DEVICE'S NUMBERS, NOT THE APPLICATION'S. The counters belong to the device, so the
/// system's own reads and writes are in here too - measured 2026-12-08 (OBS-117): an idle
/// removable exFAT device got 6 to 7 operations a minute from Windows alone. Zero therefore says
/// that nothing used the device while the application ran, and a number above zero does NOT say
/// that the application did. Telling the two apart is the input-output monitor's job (ADR-62).
///
/// Not the whole run's counters, which also hold the formatting and the mount and so never come
/// down to zero (313 to 357 operations in the same measurement), and not a step's period, which
/// starts at the step's own switch rather than at the application.
/// </remarks>
/// <param name="Counters">What the device counted over the period, refusals included.</param>
/// <param name="MediumBytesWritten">How many bytes the medium accepted over the period.</param>
public readonly record struct ApplicationPeriod(FaultCounters Counters, long MediumBytesWritten)
{
    /// <summary>The period between counters read as the application was started and the closed evidence.</summary>
    /// <remarks>
    /// The closed evidence is read after the application, and every counter only ever grows, so
    /// each difference is zero or more - FaultCounters.Since says why that holds for the cache too.
    /// </remarks>
    public static ApplicationPeriod Between(FaultCounters countersAtStart, long mediumBytesAtStart, ClosedEvidence closed)
    {
        ArgumentNullException.ThrowIfNull(closed);

        return new ApplicationPeriod(
            closed.Counters.Since(countersAtStart), closed.MediumBytesWritten - mediumBytesAtStart);
    }

    /// <summary>Whether no operation reached the device while the application ran, served or refused.</summary>
    /// <remarks>
    /// Refusals count, because the device counts a refused operation only there: an application
    /// whose every write a fault turned away served nothing, and it still used the device.
    /// </remarks>
    public bool DeviceUntouched => !Counters.AnyOperation;
}
