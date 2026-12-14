namespace Vpl.Core.Observation;

/// <summary>How much of the run the input-output monitor saw - monitorCoverage in the glossary.</summary>
/// <remarks>
/// 🔴 "I DID NOT SEE" IS AN ANSWER THE MONITOR OWES - ADR-62. A rule fed by the monitor that judged
/// an empty list of events would call an application that did nothing and a monitor that heard
/// nothing the same thing, and the second is the one a person must never be told is a pass.
/// </remarks>
public enum MonitorCoverage
{
    /// <summary>The monitor listened for the whole time it was asked to and lost nothing.</summary>
    Complete,

    /// <summary>The monitor listened, and something it should have seen may be missing - the reasons say what.</summary>
    Incomplete,

    /// <summary>The monitor never started listening.</summary>
    NotStarted,
}

/// <summary>Why the monitor's view of a run is not whole - a closed list, written into the report by name.</summary>
/// <remarks>
/// One reason per repair, decided by the owner on 2026-12-09 (ADR-67). The three groups of
/// architecture 5e - it did not start, it lost events, it could not read them - follow from the
/// coverage and the name, so a person reading the report is sent to the fix rather than to a group.
/// The order here is the order the report lists them in.
/// </remarks>
public enum MonitorCoverageReason
{
    /// <summary>Starting a kernel session needs administrator rights this run did not have.</summary>
    AccessDenied,

    /// <summary>The system refused to start the session for another reason, given in its own words.</summary>
    SessionNotStarted,

    /// <summary>The session's own statistics count events or buffers it lost.</summary>
    EventsLost,

    /// <summary>An event came in a layout the decoder was not built for, so its fields were not read.</summary>
    UnknownEventLayout,

    /// <summary>The session's clock ran at another frequency than the run's, so its instants could not be compared.</summary>
    ClockMismatch,

    /// <summary>An event arrived with an earlier instant than one before it, so the tree built along the way may be wrong.</summary>
    OutOfOrder,

    /// <summary>The application started and the monitor never saw its start, so nothing can be attributed to it.</summary>
    RootNotSeen,

    /// <summary>The session stopped delivering before the run asked it to stop.</summary>
    SessionEndedEarly,
}

/// <summary>The monitor's words as the report spells them, never as the enums happen to.</summary>
/// <remarks>
/// 🔴 ONE SPELLING FOR EVERY SURFACE - ADR-67. These words travel in other people's pipelines, and
/// the sentence beside the report names the same reasons, so a rename of an enum must not change
/// either without anybody deciding to. In the core because the narration is not allowed to know the
/// report writer.
/// </remarks>
public static class MonitorWords
{
    /// <summary>The coverage as the report spells it.</summary>
    public static string Of(MonitorCoverage coverage) => coverage switch
    {
        MonitorCoverage.Complete => "complete",
        MonitorCoverage.Incomplete => "incomplete",
        _ => "notStarted",
    };

    /// <summary>A coverage reason as the report spells it.</summary>
    public static string Of(MonitorCoverageReason reason) => reason switch
    {
        MonitorCoverageReason.AccessDenied => "accessDenied",
        MonitorCoverageReason.SessionNotStarted => "sessionNotStarted",
        MonitorCoverageReason.EventsLost => "eventsLost",
        MonitorCoverageReason.UnknownEventLayout => "unknownEventLayout",
        MonitorCoverageReason.ClockMismatch => "clockMismatch",
        MonitorCoverageReason.OutOfOrder => "outOfOrder",
        MonitorCoverageReason.RootNotSeen => "rootNotSeen",
        _ => "sessionEndedEarly",
    };
}
