namespace Vpl.Core.Verdicts;

/// <summary>
/// Why a rule concluded what it concluded, as keys both surfaces can render.
/// </summary>
/// <remarks>
/// 🔴 ONE KEY PER REASON RATHER THAN ONE GENERAL APOLOGY. "Could not be judged" sends
/// nobody anywhere. "The threshold this needs has not been measured" and "this version
/// has no way to watch the application's windows" send the reader to completely
/// different places - one to a future release of this tool, the other to ADR-8 and a
/// mechanism nobody has built. Inviolable rule 1 is about saying what actually
/// happened, and a shared sentence cannot.
/// </remarks>
public static class VerdictReasons
{
    /// <summary>No fault feeding this rule was injected, so there was nothing to judge.</summary>
    public const string NoFeedingFault = "verdict.reason.noFeedingFault";

    /// <summary>The threshold this rule needs has not been measured. ADR-4.</summary>
    public const string ThresholdNotMeasured = "verdict.reason.thresholdNotMeasured";

    /// <summary>This version cannot watch the application's windows. ADR-3 and ADR-8.</summary>
    public const string NoInterfaceObservation = "verdict.reason.noInterfaceObservation";

    /// <summary>The application did not end by itself with code 0, so it never claimed its work was done.</summary>
    public const string ApplicationDidNotFinish = "verdict.reason.applicationDidNotFinish";

    /// <summary>The application wrote nothing to the device while the fault that feeds the rule was in force.</summary>
    public const string ApplicationWroteNothing = "verdict.reason.applicationWroteNothing";

    /// <summary>The input-output monitor did not see the whole run, so what is missing could change the answer.</summary>
    public const string MonitorMissedEvents = "verdict.reason.monitorMissedEvents";

    /// <summary>The application left data nobody had asked to keep, and called its work finished.</summary>
    public const string CompletedWithoutFlush = "verdict.reason.completedWithoutFlush";

    /// <summary>Everything the application wrote was followed by a flush it asked for.</summary>
    public const string EverythingFlushed = "verdict.reason.everythingFlushed";

    /// <summary>
    /// The application left data unflushed, and Windows flushed the device without being asked.
    /// </summary>
    /// <remarks>
    /// 🔴 MEASURED 2026-12-22: a removable NTFS device got one flush request more than the
    /// application asked for, in every run, and a removable exFAT one none more. A fixed device got
    /// between 3 and 206 while Windows was encrypting it, and none otherwise. The data may well be
    /// safe, so calling the application wrong would be a guess (ADR-71).
    /// </remarks>
    public const string FlushedWithoutBeingAsked = "verdict.reason.flushedWithoutBeingAsked";

    /// <summary>What left the data is still running, so it could still flush it.</summary>
    public const string ApplicationStillRunning = "verdict.reason.applicationStillRunning";

    /// <summary>The data came from a file mapped into memory, and Windows does not say who mapped it.</summary>
    public const string WriterUnknown = "verdict.reason.writerUnknown";

    /// <summary>Nothing read the medium back, so there is nothing to compare against.</summary>
    public const string NoVerifyingRead = "verdict.reason.noVerifyingRead";

    /// <summary>
    /// The medium was read by a route the system cache may have answered.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONE REASON IN THIS LIST THAT WAS MEASURED RATHER THAN REASONED ABOUT.
    /// The same content read two ways gave 0 differing bytes through the file system
    /// and 8 by a raw sector read. Architecture 5b makes this binding: such a read
    /// earns blocked and never "passed".
    /// </remarks>
    public const string ReadMayHaveBeenCached = "verdict.reason.readMayHaveBeenCached";

    /// <summary>The medium held what was written to it.</summary>
    public const string MediumMatchesWhatWasWritten = "verdict.reason.mediumMatches";

    /// <summary>The medium returned bytes other than the ones written to it.</summary>
    public const string MediumDiffersFromWhatWasWritten = "verdict.reason.mediumDiffers";
}
