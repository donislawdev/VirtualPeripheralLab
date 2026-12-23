namespace Vpl.Core.Devices;

/// <summary>
/// The component that actually creates a virtual device, serves every operation on
/// it and applies injected faults.
/// </summary>
/// <remarks>
/// Defined by the core, implemented by an adapter, so the dependency points
/// downwards. The port describes ROLES and never protocol commands, because the
/// same port has to accept a hardware bridge and the v2 device classes without the
/// core being rewritten.
///
/// The executor performs and never decides. Choosing which fault to apply belongs
/// to the core and to the plan - an executor that picks for itself breaks the
/// determinism promise and makes the seed meaningless.
///
/// Applying a fault arrived once there was a mechanism measured to deliver one.
/// LIFTING it has not: both faults this version injects have the shape of a PERIOD in
/// the catalogue, so clearing them is real work, and there is no timeline yet to say
/// when it would happen. Sketching that verb now would be an abstraction ahead of its
/// consumer.
/// </remarks>
public interface IDeviceExecutor
{
    /// <summary>
    /// Creates a virtual device and returns the identity the system now sees.
    /// </summary>
    /// <remarks>
    /// Takes properties and never a target, which is the whole reason this role has
    /// nothing to guard: it cannot name a disk that already exists, so it cannot name
    /// the user's. The claim that later protects everything else is minted by the
    /// CALLER out of what this returns, because a claim binds a device to a RUN and
    /// the executor has no business knowing about runs.
    ///
    /// The device it produces carries a partition table, and a file system when the
    /// scenario names one. It carries no injected fault and no content.
    /// </remarks>
    CreateOutcome Create(DeviceProperties properties);

    /// <summary>Writes a range of bytes to a device.</summary>
    /// <returns>What actually happened, including the error code the system delivered.</returns>
    WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data);

    /// <summary>Reads a range of bytes back from a device, to see what is really there.</summary>
    /// <remarks>
    /// 🔴 NOT A NEW ABSTRACTION. Architecture 2a has named this role since the port was
    /// designed - serve a range, reading and writing - and only half of it was ever
    /// implemented. Writing arrived first because creating a device requires it. Reading
    /// arrives now because silent-corruption is the first fault whose evidence is
    /// CONTENT rather than an error code.
    ///
    /// 🔴 GUARDED, and the reason differs from the other two verbs. Reading someone
    /// else's disk destroys nothing - it DISCLOSES. Inviolable rule 17 says the tool
    /// never touches a physical device, not that it never damages one, and a raw sector
    /// read of the user's storage is exactly the touch it forbids.
    ///
    /// The outcome carries the ROUTE it took, and that is the part no caller may skip.
    /// ADR-2 measured the same content reading as intact through the file system and
    /// corrupted by a raw sector read - so a read that cannot say how it was taken is
    /// not evidence, it is a number that looks like one.
    /// </remarks>
    ReadOutcome Read(DeviceId target, long offset, int length);

    /// <summary>Asks the system to make everything written to a device durable.</summary>
    /// <remarks>
    /// 🔴 THE THIRD VERB ON THE SERVING ROLE, AND IT ARRIVED WITH ITS CONSUMER. The
    /// fault that withholds durability is proven in two halves - a write the medium
    /// lacks, then a flush after which it has it - and the second half needs somebody
    /// to send a flush request through the same path an application's Flush(true) takes.
    /// Measured 2026-09-22: FlushFileBuffers on a handle to the physical drive reaches
    /// the device as SYNCHRONIZE CACHE, on a fresh handle as well as on the writing one,
    /// provided the device advertises a write cache.
    ///
    /// GUARDED, for the reason Read is: a flush of somebody else's disk destroys
    /// nothing and is still a touch inviolable rule 17 forbids - it makes their device
    /// do work this tool was never pointed at.
    ///
    /// The outcome carries the error code the system delivered, because the storage
    /// stack may refuse a flush on a device it believes has no cache, and a refused
    /// flush must not read as a flush that committed nothing.
    /// </remarks>
    FlushOutcome Flush(DeviceId target);

    /// <summary>Ends every fault, loses what the device held back, and reads what is left on the medium.</summary>
    /// <remarks>
    /// 🔴 THE ONLY WAY TO SEE WHAT unflushed-write-cache COST. A device that holds writes back shows them for
    /// as long as it is attached (ADR-56), so a read tells them apart from the medium only after this. For
    /// the proof this tool makes with its own writes: a run with an application asks through
    /// <see cref="IReconnectCheck"/>, which also takes the volume off and on again.
    ///
    /// GUARDED, because it throws away what a device holds.
    /// </remarks>
    ReadOutcome ReadAfterLoss(DeviceId target, long offset, int length);

    /// <summary>Makes a device start behaving as the named fault describes.</summary>
    /// <remarks>
    /// 🔴 GUARDED, and for the sharpest reason in this interface. Injecting a fault
    /// into a target this run did not create is the exact harm inviolable rule 17
    /// exists to prevent - it would make somebody else's disk start refusing writes.
    /// A caller who forgets the guard must still be unable to get through, which is
    /// why the check sits between the caller and the executor rather than beside it.
    ///
    /// THE EXECUTOR CARRIES OUT AND NEVER DECIDES (architecture 2c). Which fault to
    /// apply belongs to the core and the plan, because an executor choosing for itself
    /// breaks the determinism D24 promises and makes the seed worthless.
    ///
    /// One fault at a time in this version. Asking for a second replaces the first
    /// rather than stacking, and there is no timeline yet - a fault injected here
    /// stays until the device is released.
    ///
    /// 🔴 THE PARAMETERS TRAVEL BESIDE THE KIND RATHER THAN INSIDE IT, and the split is
    /// the point. The kind says what the device starts doing and comes from a closed
    /// enum. The parameters say how much, and come from the scenario. Folding the amount
    /// into the enum would need a member per value, and reading it from the file here
    /// would put a scenario reader behind the port - the executor carries out and never
    /// decides, which is the sentence two paragraphs up.
    ///
    /// A fault that takes no parameters is passed FaultParameters.None. Four of the six
    /// in this version do - latency and no-space are the two that take one.
    ///
    /// 🔴 A SCHEDULE RATHER THAN ONE FAULT SINCE 2026-09-07 - ADR-48. The executor is
    /// handed every switch it will ever make, as data, before the device serves anything.
    /// It compares a byte counter against the next threshold and moves to the next
    /// prepared state. It still decides nothing - the choosing happened in the core, and
    /// by the time a schedule reaches here there is no name, no trigger and no scenario
    /// left in it.
    ///
    /// A single fault armed at start is a schedule of one entry at threshold zero, so the
    /// old shape did not disappear, it became the simplest case of this one. Keeping both
    /// would have meant two ways to arm the same device and two places to get the ordering
    /// of the fields wrong.
    ///
    /// ⚠️ THE WHOLE SCHEDULE IS ACCEPTED OR REFUSED, NEVER PART OF IT. A fault with
    /// nowhere to bite has to be reported to a person, and the moment a threshold is
    /// crossed is on the hot path with the application already running - so every entry is
    /// checked here, before anybody is handed the device.
    /// </remarks>
    InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule);

    /// <summary>How many bytes this device has accepted and written.</summary>
    /// <remarks>
    /// 🔴 THE QUANTITY A bytesWritten TRIGGER COUNTS, and it is not what the application
    /// wrote - ADR-47. Refused writes are excluded, because a refused write did not write.
    /// It is on the port rather than on one adapter for the same reason the operation
    /// counters are: a run reporting why a step did not fire must be able to say where the
    /// counter stood, and that has to be testable without a device.
    /// </remarks>
    long MediumBytesWritten { get; }

    /// <summary>
    /// The byte count at which each scheduled switch happened, or -1 where it has not.
    /// </summary>
    /// <remarks>
    /// 🔴 WHAT HAPPENED, NOT WHAT WAS ASKED FOR. A switch lands past its threshold by at
    /// least the payload of the command that crossed it - measured at 11 to 18 KB - because
    /// a command is known to have crossed only once it has been served. Reporting the
    /// requested threshold would describe an intention.
    /// </remarks>
    IReadOnlyList<long> FaultFiredAtBytes { get; }

    /// <summary>
    /// Stops the schedule and returns everything the run may report about the device, in one moment.
    /// </summary>
    /// <remarks>
    /// 🔴 THE MOMENT THE EVIDENCE CLOSES - ADR-59, R09. Called once the application has ended:
    /// after it the device serves only the system - lazy writes, encryption, the dismount - and
    /// none of that may switch a step or change a number in the report. Until W14 the run read
    /// the counters one after another and the switch positions from a live array, so a switch
    /// landing in between changed the array after it had been counted.
    ///
    /// NOT GUARDED, like the counters: it names no target, it reads and stops the one device this
    /// executor holds, and an executor holding none answers <see cref="ClosedEvidence.Nothing"/>.
    /// The device itself lives on until it is released.
    /// </remarks>
    ClosedEvidence CloseEvidence();

    /// <summary>
    /// What stopped a switch that owed a system call, or null when nothing did.
    /// </summary>
    /// <remarks>
    /// 🔴 A FAILURE WITH NOBODY LEFT TO RETURN IT TO, which is the only reason it is a
    /// property instead of part of an outcome. Arming answers before the application is
    /// even launched. A switch keyed to a threshold succeeds or fails in the middle of
    /// somebody else's run, long after that answer was given. Inviolable rule 1 does not
    /// stop applying because the moment is inconvenient, so the failure waits here and is
    /// read back with the counters.
    ///
    /// A translation key, never a message - the same rule the outcomes follow.
    /// </remarks>
    string? DeferredArmingProblem { get; }

    /// <summary>How many operations the injected fault has actually refused.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE, and the reason it belongs on the port rather than on one
    /// adapter. A run may claim a fault was injected only on the strength of this
    /// number - arming produces nothing observable, so a caller reading only the
    /// arming result would be reporting its own intention.
    ///
    /// It is on the interface so the decision "asked for a fault and got nothing"
    /// can be exercised WITHOUT a device. That path had a defect measured on the test
    /// machine, and a defect only reachable on hardware is a defect nothing guards.
    /// </remarks>
    long RefusedOperations { get; }

    /// <summary>How many operations the device has actually served on the medium.</summary>
    /// <remarks>
    /// 🔴 IT ANSWERS A QUESTION NOTHING ELSE CAN: did the application touch this device at
    /// all. Without it, "the fault refused nothing" covers two findings that call for
    /// opposite repairs - a fault that failed to bite, and an application that never went
    /// near the device because it was pointed somewhere else. Reporting those as one
    /// sentence would send somebody hunting through our injection code for a mistake in
    /// their own configuration.
    ///
    /// Operations the fault REFUSED are not counted here. They never reached the medium,
    /// and counting an attempt as service would make the two numbers overlap in a way no
    /// reader could unpick.
    /// </remarks>
    long ServedOperations { get; }

    /// <summary>How many bytes an armed fault has actually altered on the way out.</summary>
    /// <remarks>
    /// The evidence for a fault that refuses nothing. silent-corruption succeeds at every
    /// operation by definition, so a run watching only refusals would report the most
    /// thorough corruption imaginable as a fault that never fired.
    ///
    /// Counted where the alteration happens rather than inferred from the armed range: an
    /// armed range the application never reads alters nothing, and a run has to be able
    /// to tell that apart from one where the corruption was served.
    /// </remarks>
    long AlteredBytes { get; }

    /// <summary>
    /// Whether the system, asked back, says the medium this run holds is read only.
    /// </summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR THE ONE FAULT THAT REFUSES NOTHING AND ALTERS NOTHING. A
    /// write meeting a protected medium is turned away by Windows before any command
    /// leaves the machine, so neither counter above moves however hard an application
    /// pushes - measured, twelve writes before arming and twelve after.
    ///
    /// 🔴 READ BACK, NEVER REMEMBERED. Arming sets an attribute and gets a return code,
    /// and a report resting on that would be describing the tool's own intention - the
    /// exact shape of defect this project already paid for once, where a release said
    /// it had succeeded without asking. This asks the system what it now believes,
    /// which is a different question from what we told it.
    ///
    /// False when nothing was armed, and false is the honest answer there: an ordinary
    /// medium is not protected. An executor holding no device answers false too.
    /// </remarks>
    bool MediumReportedProtected { get; }

    /// <summary>
    /// The free space the system reported on this device's volume once no-space was armed,
    /// or null when it never was.
    /// </summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR THE SECOND FAULT THAT IS A STATE RATHER THAN AN EVENT - ADR-65. A
    /// write that meets a full volume is turned away by the file system before any command
    /// reaches the device, so no counter here moves for it, exactly as for write-protect.
    ///
    /// 🔴 READ BACK, NEVER COMPUTED. The ballast's size says what the tool asked for, this says
    /// what the system reported afterwards, and arming counts as done only when it agrees with
    /// the scenario. Null therefore means "not armed", never "zero bytes free".
    /// </remarks>
    long? FaultFreeBytes { get; }

    /// <summary>How many operations an armed fault has held back before serving them.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR THE FAULT THAT REFUSES NOTHING, ALTERS NOTHING AND PROTECTS
    /// NOTHING. latency serves every operation correctly and late, so all three of the
    /// members above stay exactly where an untouched device leaves them - a run reading
    /// any of them would report the slowest possible medium as a fault that never fired.
    /// That is the fourth time this port has needed a counter of its own for a fault,
    /// and the pattern is now plain: evidence is per fault, never shared.
    ///
    /// A COUNT RATHER THAN ELAPSED TIME, and the choice is contract rather than
    /// convenience. Time spent is what a person wants to see, but it is also what makes
    /// a result depend on the machine that produced it - D24 forbids exactly that, and
    /// ADR-23 refused a wall clock limit on input for the same reason. The count is the
    /// same on any machine, and the delay asked for is in the scenario, so the two
    /// together say what a duration would have said.
    ///
    /// Counted where the wait happens rather than derived from what was armed: an armed
    /// delay that no application ever met has delayed nothing, and a run has to be able
    /// to tell that apart from one that was slow.
    /// </remarks>
    long DelayedOperations { get; }

    /// <summary>How many operations a frequency modifier judged during this run.</summary>
    /// <remarks>
    /// 🔴 A PAIR, AND NEITHER HALF IS READABLE ALONE. A run under `frequency: { oneIn: 5 }`
    /// has to be able to say "the fault struck twelve of the sixty one writes it judged".
    /// The strike count on its own says a fault fired. Only the two together say it fired
    /// AS OFTEN AS IT WAS ASKED TO, which is the entire claim a frequency makes.
    ///
    /// ⚠️ BOTH ARE ZERO WHEN NO STEP ASKED FOR A FREQUENCY, and that is an answer rather
    /// than a gap: nothing judged anything, because there was nothing to judge with. They
    /// are named after the modifier for that reason - a field called "candidates" sitting
    /// at zero beside twelve refusals would read as a contradiction instead of an absence.
    ///
    /// NOT DERIVED FROM THE REFUSAL COUNT, which would be the obvious shortcut and is
    /// wrong for the same reason the four counters above are separate: a frequency can
    /// thin out a fault that refuses nothing at all. Under latency the strikes are
    /// operations HELD BACK, and a reader of refusals would see none of them.
    /// </remarks>
    long FrequencyCandidates { get; }

    /// <summary>How many of those a frequency modifier let the fault strike.</summary>
    long FrequencyStrikes { get; }

    /// <summary>
    /// How many bytes an armed fault has acknowledged that the medium does not hold.
    /// </summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE FOR THE FAULT THAT REFUSES NOTHING, ALTERS NOTHING, PROTECTS
    /// NOTHING AND DELAYS NOTHING - the fifth counter of its own on this port, and the
    /// pattern is no longer a pattern but the rule: evidence is per fault, never shared.
    /// unflushed-write-cache answers every write with success and puts the bytes in a
    /// cache the medium never sees until a flush request. Every counter above stays
    /// exactly where an untouched device leaves it.
    ///
    /// 🔴 HELD NOW PLUS DISCARDED SO FAR, AND THAT SUM IS WHAT MAKES IT READABLE BEFORE
    /// THE RELEASE. The cache is dropped when the fault's period ends - at a scheduled
    /// switch or at teardown - and a run reads its counters before it releases, so a
    /// gauge of "bytes in the cache right now" would show zero for every step that
    /// ended before the application did. Read at the end of a run this number is
    /// exactly what the medium will lack, and in the middle, what is not yet durable.
    /// Both readings are true, which is what a name has to promise.
    ///
    /// Counted by DIRTY SECTORS rather than by bytes accepted: a sector written twice is
    /// 512 bytes the medium lacks, not 1024. Measured, 23 writes carrying 1 062 400 bytes
    /// left 1 057 792 dirty because exFAT writes two of its metadata sectors twice.
    /// </remarks>
    long UnflushedBytes { get; }

    /// <summary>How many bytes an armed fault has committed to the medium on flush requests.</summary>
    /// <remarks>
    /// The other half of the same evidence, and the one that tells "the application
    /// flushed everything" apart from "the application never wrote". A run showing
    /// UnflushedBytes at zero has either finding, and only this number says which.
    ///
    /// ⚠️ A FLUSH COMMITS THE WHOLE CACHE, so this can exceed what the flushing
    /// application itself wrote - measured, a commit of 2 107 392 bytes after a
    /// 1 068 544 byte write, because another writer's bytes were in the cache. That is
    /// how a real device behaves and it is not smoothed over here.
    /// </remarks>
    long FlushedBytes { get; }

    /// <summary>How many flush requests the device received while an armed fault held writes.</summary>
    /// <remarks>
    /// Zero is a finding: nobody asked the device to keep anything. A number above zero is not
    /// the application's alone. Measured 2026-12-22 (ADR-71): with exFAT Windows sends
    /// SYNCHRONIZE CACHE only when an application asks for a flush, and with NTFS it sends at
    /// least one more on its own. Dismount and logout add one each, after the run has read its
    /// counters.
    /// </remarks>
    long FlushRequests { get; }

    /// <summary>Tears down a device this run created.</summary>
    /// <remarks>
    /// GUARDED, and the reason is not symmetry with writing. Releasing a target we did
    /// not create means logging out somebody else's session - on a QA machine that can
    /// disconnect storage holding real data. It is inviolable rule 17 pointing the
    /// other way, and it earns the same mechanism.
    /// </remarks>
    ReleaseOutcome Release(DeviceId target);
}

/// <summary>What a create attempt produced.</summary>
/// <remarks>
/// Carries the RESOLVED identity rather than a name we chose, because the guard
/// compares what the system reports and not what we asked for. An identity that
/// could not be resolved comes back empty, and empty is refused by the guard rather
/// than matched - saying "I do not know" is a required answer here, not a failure to
/// produce one. A previous run's abandoned device has an unreadable identity, and
/// guessing at it is the one mistake that defeats the whole guard.
/// </remarks>
public sealed record CreateOutcome
{
    private CreateOutcome(
        bool succeeded,
        DeviceId device,
        string? messageKey,
        ExitCode exitCode,
        IReadOnlyList<string> leftoverMessageKeys)
    {
        Succeeded = succeeded;
        Device = device;
        MessageKey = messageKey;
        ExitCode = exitCode;
        LeftoverMessageKeys = leftoverMessageKeys;
    }

    public bool Succeeded { get; }

    /// <summary>Identity the system reports for the new device. Empty when unresolved.</summary>
    public DeviceId Device { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    /// <summary>
    /// What an earlier interrupted run left behind, found before this one started.
    /// </summary>
    /// <remarks>
    /// Reported rather than silently stepped over. Measured: an interrupted run leaves
    /// a phantom disk and a live session, and a run that counts "disks that appeared
    /// after I logged in" would adopt that debris as its own.
    /// </remarks>
    public IReadOnlyList<string> LeftoverMessageKeys { get; }

    public static CreateOutcome Success(DeviceId device, IReadOnlyList<string>? leftovers = null) =>
        new(true, device, null, ExitCode.Ok, leftovers ?? []);

    public static CreateOutcome Failed(
        string messageKey,
        ExitCode exitCode,
        IReadOnlyList<string>? leftovers = null) =>
        new(false, new DeviceId(string.Empty), messageKey, exitCode, leftovers ?? []);
}

/// <summary>
/// The device was pulled out like a cable, because Windows would not let it go - ADR-68.
/// </summary>
/// <param name="HeldBy">
/// The file name of the program that held it, never its path or command line. Null when Windows did
/// not say, which is the ordinary answer when a file on the device was open rather than the disk.
/// </param>
/// <remarks>
/// NOT THE FAULT abrupt-disconnect: a fault happens to the application under test and belongs to its
/// scenario, and this happens after that application has ended and belongs to the cleaning up.
/// </remarks>
public sealed record SurpriseRemoval(string? HeldBy);

/// <summary>What a release attempt produced, including what it could NOT clean.</summary>
/// <remarks>
/// The residue list is a structural expression of inviolable rule 1 rather than a
/// courtesy. Cleanup here is incomplete BY NATURE and that was measured: removing the
/// target portal does not remove the target entry from the initiator, and the entry
/// only disappears when the iSCSI service restarts. The owner's decision is to name
/// the limitation rather than restart a system service other people share. A type
/// with nowhere to put that fact would push it into prose, and prose gets dropped.
/// </remarks>
public sealed record ReleaseOutcome
{
    private ReleaseOutcome(
        bool succeeded,
        string? messageKey,
        ExitCode exitCode,
        IReadOnlyList<string> residueMessageKeys)
    {
        Succeeded = succeeded;
        MessageKey = messageKey;
        ExitCode = exitCode;
        ResidueMessageKeys = residueMessageKeys;
    }

    public bool Succeeded { get; }

    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    /// <summary>Everything this release left behind, named. Empty only when nothing was.</summary>
    public IReadOnlyList<string> ResidueMessageKeys { get; }

    /// <summary>Set when the device is gone because it was pulled out, null after an ordinary release.</summary>
    /// <remarks>
    /// Reported although the release succeeded: Windows may log the disk as removed by surprise, and
    /// without a word about it a person would blame the application under test.
    /// </remarks>
    public SurpriseRemoval? SurpriseRemoval { get; init; }

    public static ReleaseOutcome Success(IReadOnlyList<string>? residue = null) =>
        new(true, null, ExitCode.Ok, residue ?? []);

    public static ReleaseOutcome Failed(
        string messageKey,
        ExitCode exitCode,
        IReadOnlyList<string>? residue = null) =>
        new(false, messageKey, exitCode, residue ?? []);

    public static ReleaseOutcome RefusedByGuard(TargetDecision decision) =>
        new(false, decision.RefusalMessageKey, decision.ExitCode, []);
}

/// <summary>What a write attempt produced.</summary>
/// <remarks>
/// The outcome is a returned value, not a side effect, so the whole path can be
/// tested without a real device.
///
/// It carries the error code that was ACTUALLY delivered by the system. The ability
/// to ORDER a specific code was removed from the scenario format, because the
/// storage stack collapses sense data into one code. Removing the ability to ask
/// for a code did not remove the obligation to see the one that arrived.
/// </remarks>
public sealed record WriteOutcome
{
    private WriteOutcome(bool succeeded, int deliveredErrorCode, string? messageKey, ExitCode exitCode)
    {
        Succeeded = succeeded;
        DeliveredErrorCode = deliveredErrorCode;
        MessageKey = messageKey;
        ExitCode = exitCode;
    }

    public bool Succeeded { get; }

    /// <summary>The error code the system delivered. Zero when the write succeeded.</summary>
    public int DeliveredErrorCode { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    public static WriteOutcome Success() =>
        new(succeeded: true, deliveredErrorCode: 0, messageKey: null, ExitCode.Ok);

    public static WriteOutcome Failed(int deliveredErrorCode, string messageKey, ExitCode exitCode) =>
        new(succeeded: false, deliveredErrorCode, messageKey, exitCode);

    public static WriteOutcome RefusedByGuard(TargetDecision decision) =>
        new(succeeded: false,
            deliveredErrorCode: 0,
            messageKey: decision.RefusalMessageKey,
            decision.ExitCode);
}

/// <summary>What a verifying read produced, including the route it took.</summary>
/// <remarks>
/// 🔴 THE ROUTE IS NOT A DETAIL ON THIS TYPE, IT IS HALF OF IT. Bytes without a route
/// cannot be judged: ADR-2 measured the same device content coming back intact through
/// one path and corrupted through another, so "what did you read" is only an answer
/// once "how did you read it" is beside it. Architecture 5b turns that into a rule -
/// a route the system cache may have served earns blocked and exit code 11, never a
/// pass.
///
/// A read that failed or was refused reports <see cref="ReadPath.Missing"/> rather
/// than the route it would have used. Nothing reached the device, so naming the
/// intended path would describe an attempt as though it were an observation.
/// </remarks>
public sealed record ReadOutcome
{
    private ReadOutcome(
        bool succeeded,
        ReadOnlyMemory<byte> bytes,
        ReadPath path,
        int deliveredErrorCode,
        string? messageKey,
        ExitCode exitCode)
    {
        Succeeded = succeeded;
        Bytes = bytes;
        Path = path;
        DeliveredErrorCode = deliveredErrorCode;
        MessageKey = messageKey;
        ExitCode = exitCode;
    }

    public bool Succeeded { get; }

    /// <summary>What the device returned. Empty when the read did not happen.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>How this read reached the device, or that it never did.</summary>
    public ReadPath Path { get; }

    /// <summary>The error code the system delivered. Zero when the read succeeded.</summary>
    public int DeliveredErrorCode { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    public static ReadOutcome Success(ReadOnlyMemory<byte> bytes, ReadPath path) =>
        new(succeeded: true, bytes, path, deliveredErrorCode: 0, messageKey: null, ExitCode.Ok);

    public static ReadOutcome Failed(int deliveredErrorCode, string messageKey, ExitCode exitCode) =>
        new(succeeded: false,
            ReadOnlyMemory<byte>.Empty,
            ReadPath.Missing,
            deliveredErrorCode,
            messageKey,
            exitCode);

    public static ReadOutcome RefusedByGuard(TargetDecision decision) =>
        new(succeeded: false,
            ReadOnlyMemory<byte>.Empty,
            ReadPath.Missing,
            deliveredErrorCode: 0,
            decision.RefusalMessageKey,
            decision.ExitCode);
}

/// <summary>What a flush request produced.</summary>
/// <remarks>
/// The system may refuse a flush outright, and a refused flush is a different finding
/// from a flush that found nothing to commit: the first says the request never
/// reached the device, the second that the device had an empty cache. The error code
/// is carried for the same reason WriteOutcome carries one - it is evidence.
/// </remarks>
public sealed record FlushOutcome
{
    private FlushOutcome(bool succeeded, int deliveredErrorCode, string? messageKey, ExitCode exitCode)
    {
        Succeeded = succeeded;
        DeliveredErrorCode = deliveredErrorCode;
        MessageKey = messageKey;
        ExitCode = exitCode;
    }

    public bool Succeeded { get; }

    /// <summary>The error code the system delivered. Zero when the flush succeeded.</summary>
    public int DeliveredErrorCode { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    public static FlushOutcome Success() =>
        new(succeeded: true, deliveredErrorCode: 0, messageKey: null, ExitCode.Ok);

    public static FlushOutcome Failed(int deliveredErrorCode, string messageKey, ExitCode exitCode) =>
        new(succeeded: false, deliveredErrorCode, messageKey, exitCode);

    public static FlushOutcome RefusedByGuard(TargetDecision decision) =>
        new(succeeded: false,
            deliveredErrorCode: 0,
            messageKey: decision.RefusalMessageKey,
            decision.ExitCode);
}

/// <summary>What an attempt to inject a fault produced.</summary>
/// <remarks>
/// 🔴 ARMED IS NOT INJECTED, and keeping those apart is the point of this type.
/// Success here means the executor accepted the fault and the device will now behave
/// as it describes. It does NOT mean anything has failed yet - nothing has, until
/// somebody performs an operation the fault applies to.
///
/// That distinction decides what a run may claim. A run reporting "fault injected"
/// on the strength of arming alone would be reporting its own intention as evidence,
/// which is the failure inviolable rule 1 exists to prevent. The count of operations
/// the fault actually refused is the evidence, and it is read from the executor
/// afterwards rather than promised here.
/// </remarks>
public sealed record InjectOutcome
{
    private InjectOutcome(bool armed, string? messageKey, ExitCode exitCode)
    {
        Armed = armed;
        MessageKey = messageKey;
        ExitCode = exitCode;
    }

    /// <summary>Whether the device will now behave as the fault describes.</summary>
    public bool Armed { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    public ExitCode ExitCode { get; }

    public static InjectOutcome Success() =>
        new(armed: true, messageKey: null, ExitCode.Ok);

    /// <summary>The fault is one this version cannot carry out.</summary>
    /// <remarks>
    /// A separate outcome from a refused target, because the two are different
    /// failures for the person reading the report: one says "this tool cannot do
    /// that yet", the other says "that device is not yours".
    ///
    /// 🔴 CODE 12, AND UNTIL W15 IT SAID 11 WITH NOBODY READING IT. A fault that could not
    /// be armed is the middle row of format section 12a - the fault exists and cannot be
    /// carried out here, so the run proves nothing - and the create command has answered
    /// that with 12 since 2026-08-30. `run` now stops on this code before the application
    /// starts (B04), which made the number a promise rather than a leftover.
    /// </remarks>
    public static InjectOutcome NotSupported(string messageKey) =>
        new(armed: false, messageKey, ExitCode.FaultNotInjected);

    public static InjectOutcome RefusedByGuard(TargetDecision decision) =>
        new(armed: false, decision.RefusalMessageKey, decision.ExitCode);
}
