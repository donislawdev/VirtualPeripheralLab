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

    /// <summary>
    /// The application left on the device no file the rule could judge - for a rule fed by a fault, none it
    /// wrote while that fault was in force.
    /// </summary>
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

    /// <summary>What wrote the files is still running, so it could still have gone on with them.</summary>
    public const string ApplicationStillRunning = "verdict.reason.applicationStillRunning";

    /// <summary>Nobody knows who wrote the data: the file was mapped into memory, or reached under a second name.</summary>
    public const string WriterUnknown = "verdict.reason.writerUnknown";

    /// <summary>The device was not checked for lost files, or not all of it was - ADR-75.</summary>
    public const string MediumNotChecked = "verdict.reason.mediumNotChecked";

    /// <summary>Everything the application wrote is still on the device once it is plugged in again.</summary>
    public const string MediumMatchesWhatWasWritten = "verdict.reason.mediumMatches";

    /// <summary>The device lost files the application wrote, and nothing told the application.</summary>
    public const string MediumDiffersFromWhatWasWritten = "verdict.reason.mediumDiffers";

    /// <summary>The device lost files the application wrote, and the application got an error from every one of them.</summary>
    /// <remarks>
    /// Not "broken", because a program with a window may show the error and still end with code 0. Whether it did
    /// is for the rules that watch what it did about the error.
    /// </remarks>
    public const string ApplicationWasTold = "verdict.reason.applicationWasTold";
}
