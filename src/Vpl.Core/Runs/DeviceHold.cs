namespace Vpl.Core.Runs;

/// <summary>What the run did with a device while the application was alive.</summary>
/// <remarks>
/// Every number in here is read BEFORE the release, and that ordering is a measured
/// lesson rather than a preference: releasing tears the target down, after which the
/// counters answer zero - which is the same answer as "the application never touched
/// the device". The one thing a report must never confuse with the other.
///
/// In the core since A4a as part of the run report model (architecture 1b and 1d). It
/// lived as a private type of the command line until then. Not deviceCustody, which is
/// who holds a device on a screen - this is evidence of what the device did.
/// </remarks>
public readonly record struct DeviceHold(
    bool Requested,
    string DeviceId,
    bool Created,
    string? FaultName,
    bool FaultArmed,
    bool FaultTookEffect,
    long RefusedOperations,
    long ServedOperations,
    long AlteredBytes,

    /// <summary>Whether the system says the medium this run held is read only.</summary>
    /// <remarks>
    /// 🔴 IT IS THE EVIDENCE FOR write-protect AND NOTHING ELSE CARRIES IT. That
    /// fault refuses nothing at the device and alters nothing, because Windows turns
    /// a write to a read only disk away before any command is sent - so a report
    /// showing faultTookEffect true beside three counters at zero would be asserting
    /// something with nothing behind it, which is the silence inviolable rule 1
    /// forbids.
    /// </remarks>
    bool MediumReportedProtected,

    /// <summary>How many operations an armed delay held back before serving them.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR latency, AND THE FOURTH FAULT IN A ROW TO NEED ITS OWN.
    /// That fault refuses nothing, alters nothing and protects nothing, so every
    /// number above it stays where an untouched device leaves it - a report resting
    /// on any of them would show faultTookEffect true beside four zeroes, which is
    /// the shape this record already refused once for write-protect.
    ///
    /// A COUNT, NEVER A DURATION. Elapsed time is what a person wants and it is also
    /// what would make the report depend on the machine that produced it, which D24
    /// forbids. The delay asked for is in the scenario beside this count, and the two
    /// together say what a duration would have said.
    /// </remarks>
    long DelayedOperations,

    /// <summary>How many operations a frequency modifier judged, and how many it struck.</summary>
    /// <remarks>
    /// 🔴 A PAIR, BECAUSE A STRIKE COUNT ALONE CANNOT BE READ. `frequency: { oneIn: 5 }`
    /// claims a rate, and a rate needs a denominator: twelve refusals says a fault
    /// fired, twelve of sixty one says it fired as often as it was asked to. A run
    /// whose strikes are nowhere near a fifth of its candidates ran something other
    /// than what its file describes, and nothing else in this record would show it.
    ///
    /// ⚠️ ZERO AND ZERO WHEN NO STEP CARRIED A MODIFIER - an answer, not a gap. They
    /// are named after the modifier so that zero beside twelve refusals reads as
    /// "nothing was thinned out" instead of as a counter that failed.
    /// </remarks>
    long FrequencyCandidates,
    long FrequencyStrikes,

    /// <summary>
    /// Bytes the device acknowledged that the medium does not hold, and the two
    /// numbers that make that one readable.
    /// </summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR unflushed-write-cache, THE FIFTH FAULT IN A ROW TO NEED
    /// ITS OWN. Every counter above stays where an untouched device leaves it: the
    /// fault refuses nothing, alters nothing, protects nothing and delays nothing.
    /// It acknowledges writes and does not keep them.
    ///
    /// ⚠️ THREE NUMBERS, BECAUSE ONE INVITES THE WRONG READING TWICE OVER. Zero
    /// unflushed bytes beside a proven fault is an application that flushed
    /// everything - the run this fault exists to distinguish - and only
    /// FlushedBytes says so. Zero flush requests beside unflushed bytes says nobody
    /// ever asked the medium to keep anything, which is the sentence the verdict
    /// catalogue wants said; measured 2026-09-22, Windows sends a flush request
    /// only when an application asks, so during a run this count is theirs.
    ///
    /// Read one line before the release, which drops the cache - the port's
    /// definition (held plus dropped) is what makes that the right moment.
    /// </remarks>
    long UnflushedBytes,
    long FlushedBytes,
    long FlushRequests,

    /// <summary>How many bytes the medium accepted over the whole run.</summary>
    /// <remarks>
    /// 🔴 THE NUMBER THAT EXPLAINS A STEP THAT DID NOT FIRE, which is why it is here
    /// rather than only in the executor. A timeline step keyed to bytesWritten either
    /// happened or it did not, and "it did not" is useless on its own - the person
    /// needs to see how far the application actually got, because the answer is
    /// usually that they asked for more bytes than their application writes.
    ///
    /// ⚠️ NOT WHAT THE APPLICATION WROTE - ADR-47. On exFAT the medium takes 17408
    /// bytes more per file than the application asked for, whatever the file's size.
    /// </remarks>
    long MediumBytesWritten,

    /// <summary>How many switches the timeline scheduled, and how many happened.</summary>
    /// <remarks>
    /// 🔴 BOTH NUMBERS, BECAUSE EITHER ALONE INVITES THE WRONG READING. "Two
    /// scheduled" says nothing about the run; "one fired" reads like completeness
    /// until you know three were asked for. The pair is what says a run was cut short
    /// by an application that stopped writing - the most likely thing to happen with
    /// a threshold nobody calibrated.
    /// </remarks>
    int ScheduledSwitches,
    int FiredSwitches,

    /// <summary>The medium byte count at which each scheduled switch happened.</summary>
    /// <remarks>
    /// 🔴 THE PAIR OF COUNTS ABOVE CANNOT SHOW WHAT THIS DOES - ADR-51. "One of three
    /// fired" says how much of the experiment ran; this says WHERE, and the two
    /// numbers a reader wants to compare are the threshold they wrote and the count
    /// they got. They never match: a command is known to have crossed a threshold only
    /// once it has been served, so the switch lands past it by at least that payload -
    /// measured at 11 to 18 KB.
    ///
    /// ⚠️ FOR write-protect UNDER A TRIGGER THE GAP IS MUCH LARGER AND IS THE POINT.
    /// Its second half is a system call that runs while the medium keeps accepting
    /// bytes, so the distance between the threshold and this count is the only visible
    /// price of deferring it. Hiding that would leave ADR-49's own reopening condition
    /// with no number to stand on.
    /// </remarks>
    IReadOnlyList<long> FiredAtBytes,

    /// <summary>What each timeline step did while it held, and why it did or did not take effect.</summary>
    /// <remarks>
    /// 🔴 THE SOURCE OF faultsInjected - ADR-59. One entry per timeline step, refused ones
    /// included, each judged on the counters of its own period. Until W14 the run carried
    /// one boolean about the last step instead, and every timeline with more than one step
    /// ended with code 12 (OBS-79).
    /// </remarks>
    IReadOnlyList<FaultStepEvidence> Steps,

    char? DriveLetter,
    bool Released,

    /// <summary>
    /// What this run can show about the fault, in the shape judging reads.
    /// </summary>
    /// <remarks>
    /// Carried whole rather than unpacked into the fields above, because the
    /// verdict rules ask it questions the report does not - above all HOW the
    /// medium was read, which architecture 5b makes the thing that decides between
    /// a verdict and a refusal to give one.
    /// </remarks>
    FaultProof Proof)
{
    /// <summary>The folder the device was mounted in, read back from the partition before the release, or null - ADR-64.</summary>
    /// <remarks>Not positional, so the many places that build a hold without a device do not have to say so.</remarks>
    public string? MountPath { get; init; }

    /// <summary>The free space the system reported once no-space was armed, or null when it never was - ADR-65.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR no-space AND NOTHING ELSE CARRIES IT, the same position
    /// MediumReportedProtected holds for write-protect: a full volume turns writes away in the
    /// file system, so no counter on the device moves for them. Taken at the moment the
    /// evidence closed, which for a fault that ends the schedule is the moment it was armed.
    /// Not positional, for the reason MountPath gives.
    /// </remarks>
    public long? FaultFreeBytes { get; init; }

    /// <summary>What the device did while the application ran, or null when no application ran - ADR-66.</summary>
    /// <remarks>
    /// 🔴 NULL AND ZERO ARE TWO ANSWERS. Null is an application that was never started - refused,
    /// stopped before it, or unable to start - so there is no period to speak of. A period of zero
    /// operations is an application that ran and left the device alone, which is a finding about
    /// where it was saving. Not positional, for the reason MountPath gives.
    /// </remarks>
    public ApplicationPeriod? ApplicationPeriod { get; init; }

    /// <summary>The run instant at which the evidence closed, or null when it never did.</summary>
    /// <remarks>Not positional, for the reason MountPath gives.</remarks>
    public RunInstant? EvidenceClosedAt { get; init; }

    /// <summary>The run instant at which the release returned, whatever it answered, or null when none was made.</summary>
    /// <remarks>Not positional, for the reason MountPath gives.</remarks>
    public RunInstant? ReleasedAt { get; init; }

    /// <summary>What the input-output monitor saw, or null when the run never started it - ADR-62, ADR-67.</summary>
    /// <remarks>
    /// Null without a device, and with a device the run stopped with before arming it: the monitor
    /// starts once the layout is in place. Not positional, for the reason MountPath gives.
    /// </remarks>
    public Observation.MonitorEvidence? Monitor { get; init; }

    /// <summary>No device was asked for, so none was created and none is owed.</summary>
    public static DeviceHold None =>
        new(false, string.Empty, false, null, false, false, 0, 0, 0, false, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], [],
            null, false, FaultProof.NothingAsked());

    /// <summary>How many timeline steps took effect on the device.</summary>
    public int FaultsInjected => Steps.Count(step => step.TookEffect);
}
