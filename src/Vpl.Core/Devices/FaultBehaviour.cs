namespace Vpl.Core.Devices;

/// <summary>
/// What each injectable fault actually does to an operation on the device.
/// </summary>
/// <remarks>
/// 🔴 IN THE CORE BECAUSE IT WAS ONLY CHECKABLE ON HARDWARE, and that is the reason
/// this type exists rather than a preference for small classes. The executor asked
/// "is any fault active" before refusing a write, which was correct while exactly one
/// fault existed and became wrong the moment a second arrived: silent-corruption
/// accepts every write by definition, so that test would have turned it into
/// write-error under the wrong name. The run would still have looked right.
///
/// The predicate sits behind the SCSI command path, reachable only with a real device
/// attached, so nothing could have reddened for it. A defect only reachable on
/// hardware is a defect nothing guards - so the question moves here, where a test can
/// ask it without a device, and the executor is left carrying out the answer.
///
/// TWO QUESTIONS RATHER THAN ONE ENUM COMPARISON AT EACH SITE. A comparison written
/// out at the call site is a copy of this knowledge, and copies of knowledge drift -
/// the third fault would have to find every one of them.
/// </remarks>
public static class FaultBehaviour
{
    /// <summary>Whether this fault makes the medium refuse writes.</summary>
    /// <remarks>
    /// Reads, INQUIRY and READ CAPACITY keep answering normally while it is active.
    /// The catalogue describes write-error as the medium refusing to ACCEPT bytes, not
    /// as the device going away - one that stopped answering identity queries would be
    /// abrupt-disconnect wearing the wrong name.
    /// </remarks>
    public static bool RefusesWrites(FaultKind fault) =>
        fault is FaultKind.WriteError or FaultKind.WriteProtect;

    /// <summary>Whether this fault makes the medium report itself as read only.</summary>
    /// <remarks>
    /// 🔴 SEPARATE FROM REFUSING, because measurement says they are separate things.
    /// The write protect bit in a MODE SENSE answer is the medium ANSWERING a question:
    /// Get-Disk agrees with it and a volume mounted afterwards comes up read only, but
    /// it stops nothing on its own - twenty nine writes reached the medium across two
    /// runs while it was set, including after a UNIT ATTENTION and a forced rescan.
    ///
    /// So the fault needs both halves and they do different jobs. This one makes the
    /// device tell the truth about itself, which is what the catalogue means by a
    /// medium switched read only by its controller. Refusing, above, is what makes an
    /// initiator that ignores the answer get nowhere - and the socket is open to any
    /// process on the machine, so somebody ignoring it is a real case rather than a
    /// hypothetical one.
    ///
    /// ⚠️ NEITHER HALF REACHES AN ALREADY MOUNTED VOLUME. That is the disk's read only
    /// attribute, which the executor sets in the same breath, and it is the half that
    /// actually delivers ERROR_WRITE_PROTECT to an application. Catalogue section 3f.
    /// </remarks>
    public static bool ReportsMediumProtected(FaultKind fault) => fault == FaultKind.WriteProtect;

    /// <summary>The code the system delivers when a write meets a protected medium.</summary>
    /// <remarks>
    /// ERROR_WRITE_PROTECT. Named here rather than written as a bare 19 at the
    /// comparison, because a number in a condition is something nobody can check
    /// against the documentation without leaving the file.
    ///
    /// Measured on 2026-09-06 on both routes a write can take: through the file system
    /// and raw to the device. It is deliberately NOT the code the other refusing fault
    /// delivers - sense data sent per write collapses into ERROR_IO_DEVICE 1117
    /// whatever it says, measured on four variants, and telling those two faults apart
    /// at the application is the whole reason this one exists as well.
    /// </remarks>
    public const int MediumProtectedErrorCode = 19;

    /// <summary>Whether arming this fault has a half that cannot run where triggers are.</summary>
    /// <remarks>
    /// 🔴 A QUESTION ABOUT ARMING, NOT ABOUT WHAT THE FAULT DOES, and that is why it is a
    /// fifth question instead of a reuse of ReportsMediumProtected above. That one asks
    /// what the medium says about itself. This one asks whether the executor can finish
    /// arming on the path the trigger fired on. One fault answers yes to both today, so a
    /// comparison written at the call site would look identical and stay right by
    /// coincidence - which is the coincidence this type exists to keep out of the
    /// executor, having already been paid for twice in its own header.
    ///
    /// write-protect needs the disk's read only attribute, and that is a Windows system
    /// call. ADR-48 evaluates triggers on the hot path, where architecture 15b forbids
    /// blocking: a frozen path means a device the system treats as broken, which is a
    /// fault nobody put in the scenario. So the switch is deferred - the path raises a
    /// request, somebody else makes the call, and only its return lights the state.
    /// ADR-49, and ADR-51 for what the schedule does while it waits.
    ///
    /// no-space is the second, and its reason is sharper than a rule about blocking: its
    /// ballast is made through the file system, a file system call writes to this very
    /// device, and the library serves the device's commands on the one thread the trigger
    /// fired on. Made there, the call would wait for itself (ADR-65 point 3).
    ///
    /// abrupt-disconnect is the third, for its second half only: Windows has to be asked to look for
    /// its disks again. The first half happens on the path itself - <see cref="TakesTheDeviceAway"/>.
    /// </remarks>
    public static bool NeedsDeferredArming(FaultKind fault) =>
        fault is FaultKind.WriteProtect or FaultKind.NoSpace or FaultKind.AbruptDisconnect;

    /// <summary>Whether the device is no longer there from the moment this fault is due.</summary>
    /// <remarks>
    /// 🔴 ASKED WHEN THE THRESHOLD IS CROSSED, NOT WHEN THE ARMING IS FINISHED, and that is what keeps
    /// the cut in the same place on every machine (D24). The two other deferred faults are lit only
    /// after their system call came back, and until then the device takes bytes: 2.3 MB of them,
    /// measured under write-protect (catalogue 3h.6). A stick pulled out of a port takes none.
    /// </remarks>
    public static bool TakesTheDeviceAway(FaultKind fault) => fault == FaultKind.AbruptDisconnect;

    /// <summary>Whether nothing may follow this fault in a schedule.</summary>
    /// <remarks>
    /// 🔴 A QUESTION ABOUT THE SCHEDULE, NOT ABOUT ARMING, and it is not the same set as
    /// NeedsDeferredArming above even though one fault answers yes to both today - ADR-58.
    /// Under write-protect the medium accepts no bytes, so the counter every trigger of this
    /// version is measured against stops, and no later threshold can arrive. A step written
    /// after it used to fire only when its threshold fell inside the system call that
    /// protects the medium - about 100 ms and 2.3 MB measured, catalogue 3h.6 - which made
    /// it depend on how fast the machine was, and the read only attribute stayed on the disk
    /// while the report called the next step active (R07).
    ///
    /// ⚠️ write-error STOPS THE COUNTER TOO AND IS DELIBERATELY NOT HERE. It is switched on
    /// on the library's own thread straight after the command that crossed its threshold,
    /// so every later command already meets it: a step after it fires only when one command
    /// crosses both thresholds, which is repeatable, and it replaces write-error honestly
    /// because that whole fault lives in the target.
    ///
    /// The day a trigger exists that moves while the medium accepts nothing - lifting a
    /// fault, time, the application exiting - this stops being true for write-protect, and
    /// leaving it has to become a second deferred system call. ADR-58 names that condition.
    ///
    /// no-space is here for the same pair of reasons, one of them softer - ADR-65 point 4.
    /// A full volume still takes file system metadata, so the counter does not stop dead,
    /// but a later threshold would depend on whether the application frees anything, and
    /// lifting the ballast mid run would be a second deferred call. The owner chose the
    /// narrow contract while widening it later is still free.
    ///
    /// abrupt-disconnect is here for the plainest reason of the three: there is no device left.
    /// </remarks>
    public static bool EndsTheSchedule(FaultKind fault) =>
        fault is FaultKind.WriteProtect or FaultKind.NoSpace or FaultKind.AbruptDisconnect;

    /// <summary>Whether this fault can only exist on a device that carries a file system.</summary>
    /// <remarks>
    /// 🔴 A QUESTION THE TIMELINE ASKS OF THE DEVICE BLOCK, and the only one so far. Every
    /// other fault acts on blocks and needs nothing above them. no-space takes the free
    /// space by putting a ballast file on the volume (ADR-65 point 1), so on a RAW device
    /// there is no volume to fill and no way for an application to be told "disk full".
    /// Refused when the scenario is read rather than discovered at arming, with the
    /// application about to start.
    /// </remarks>
    public static bool NeedsAFileSystem(FaultKind fault) => fault == FaultKind.NoSpace;

    /// <summary>The code the system delivers when a write meets a volume with no free space.</summary>
    /// <remarks>
    /// ERROR_DISK_FULL. Measured 2026-12-01 on NTFS, exFAT and FAT32, through every way an
    /// application wrote - 42 calls, one code (catalogue 3k). Named here for the reason the
    /// write-protect code beside it is.
    /// </remarks>
    public const int DiskFullErrorCode = 112;

    /// <summary>Whether a scenario may ask this fault to strike only some operations.</summary>
    /// <remarks>
    /// 🔴 NAMED FOR WHAT IT GATES, NOT FOR A PROPERTY OF THE FAULT, and the first draft
    /// got that wrong in a way worth keeping written down. It said "acts per operation"
    /// and answered yes for silent-corruption - true of the fault and false of this
    /// product, because that fault's mechanism is a RANGE handed to the disk once, not a
    /// decision taken per command. A predicate that describes the world rather than the
    /// code invites exactly one bug: somebody trusts it and finds no gate to put the
    /// answer through.
    ///
    /// ⚠️ TWO FAULTS ARE OUT AND FOR TWO DIFFERENT REASONS, which is why this cannot be
    /// a comparison written at the call site:
    ///
    ///   write-protect - out PERMANENTLY. It is a STATE the medium is in, set by a system
    ///   call, and an application meets it before a command is ever sent. A medium that
    ///   was read only for one operation in five would be a device whose attribute
    ///   flickered: no fault in the catalogue, and nothing any disk does.
    ///
    ///   silent-corruption - out FOR NOW, with the condition for letting it in. Its
    ///   effect is a range the disk applies to whatever is read from it, so thinning it
    ///   out means carrying a per read decision down into the disk rather than answering
    ///   here. The day that decision exists, this returns true for it.
    ///
    ///   unflushed-write-cache - out PERMANENTLY, for the same reason as write-protect.
    ///   Its effect is a STATE of the medium's cache, and a cache that kept one write in
    ///   five and committed the rest would be a device the catalogue does not describe.
    ///   The proof would suffer as well: "unflushed bytes" is only readable when every
    ///   acknowledged write went the same way.
    ///
    ///   no-space and abrupt-disconnect - out PERMANENTLY, states as well. A device that is gone
    ///   for one operation in five is a loose plug, which is another fault.
    ///
    /// 🔴 REFUSED RATHER THAN IGNORED IN BOTH CASES. Accepting the modifier and doing
    /// nothing with it would run a different experiment under the name the scenario gave
    /// - the failure this whole type exists to keep out, and the one the timeline reader
    /// spent four faults refusing every modifier to avoid.
    ///
    /// A fault this version cannot carry answers false, which refuses the modifier on it.
    /// That is the safe direction: a fault nobody has measured is not one to let a
    /// scenario quietly thin out.
    /// </remarks>
    public static bool AcceptsFrequency(FaultKind fault) =>
        fault is FaultKind.WriteError or FaultKind.Latency;

    /// <summary>Whether this fault returns bytes other than the ones stored.</summary>
    /// <remarks>
    /// Its writes SUCCEED, which is the whole point of it and the reason it cannot
    /// share a branch with the one above. Every operation completes and reports no
    /// error, so the only observable difference is the content that comes back.
    /// </remarks>
    public static bool AltersContentOnRead(FaultKind fault) => fault == FaultKind.SilentCorruption;

    /// <summary>Whether this fault makes the medium answer late.</summary>
    /// <remarks>
    /// 🔴 THE FOURTH QUESTION, AND THE FIRST WHOSE ANSWER IS NOT ENOUGH ON ITS OWN. The
    /// three above are complete: a fault either refuses writes or it does not. This one
    /// says only THAT the medium is slow, never HOW slow, because the amount is a
    /// scenario parameter rather than a property of the fault. The caller needs both,
    /// which is why FaultParameters travels beside the kind rather than being folded in
    /// here.
    ///
    /// ⚠️ NOTHING ELSE CHANGES WHILE IT IS ACTIVE, and that is the trap this predicate
    /// keeps out of the executor. Every write is accepted, every read returns the stored
    /// bytes, no sense data is sent and no operation is refused. A device that started
    /// refusing anything under this fault would be write-error under the wrong name -
    /// the same failure the type header describes, arriving for the fourth time.
    ///
    /// WHICH OPERATIONS IT COVERS IS DECIDED BEHIND THE PORT, not here, but the reason
    /// is measured and belongs next to the question. Delaying identity commands as well
    /// as data ones was tried on the test machine 2026-09-07: a single login spent
    /// FORTY FOUR of its forty nine delayed operations on commands that were not reads
    /// or writes. That is the tool's own attach path paying for a fault that is about a
    /// slow MEDIUM, and at the top of the allowed range it would cost fifteen minutes of
    /// logging in.
    /// </remarks>
    public static bool DelaysOperations(FaultKind fault) => fault == FaultKind.Latency;

    /// <summary>
    /// Whether this fault acknowledges writes without committing them to the medium.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FIFTH QUESTION, AND THE FIRST WHERE THE DEVICE HONOURS A REQUEST. A write
    /// under this fault is accepted, answered with success and kept in the device's own
    /// volatile write cache. A flush request commits that cache to the medium. The end
    /// of the fault's period discards whatever was never flushed. Nothing is refused,
    /// nothing is altered, nothing is delayed - the three counters those faults are
    /// proven by all stay at zero however much data this one loses.
    ///
    /// ⚠️ HONOURING THE FLUSH IS THE FAULT, NOT A COURTESY. The probe of 2026-08-17
    /// swallowed SYNCHRONIZE CACHE and proved that a target can lie about durability -
    /// a device doing that would lose data from an application that did everything
    /// right, and the catalogue's fault exists to expose the application that did NOT
    /// force a flush. A fault that cannot tell those two apart is silent-write-loss
    /// wearing this name, which is the failure this type exists to keep out.
    ///
    /// 🔴 THE REQUEST ONLY ARRIVES IF THE DEVICE CLAIMS A CACHE. Measured 2026-09-22:
    /// with the caching page's WCE bit clear Windows sent no SYNCHRONIZE CACHE in 2412
    /// commands, Flush(true) included. With it set, exactly one per Flush. That bit is a
    /// property of the device from the moment it attaches - DeviceProperties, derived
    /// from the timeline - because Windows reads it at login and never again. This
    /// predicate says what the fault does once armed. That property says what the
    /// device has to have said about itself beforehand for the fault to be reachable.
    ///
    /// Reads show what is held, as on a real write back cache, until the device goes away.
    /// Whoever wants to see the loss has to take the device away first (ADR-56 point 4).
    /// </remarks>
    public static bool WithholdsDurability(FaultKind fault) => fault == FaultKind.UnflushedWriteCache;

    /// <summary>
    /// Whether an armed fault actually took effect on the traffic a device served.
    /// </summary>
    /// <remarks>
    /// 🔴 THE THIRD QUESTION, AND IT IS THE ONE THAT DECIDES WHAT A RUN MAY CLAIM. When
    /// the application under test drives the device instead of us, there is no probe to
    /// read back - the only evidence is what the fault did to somebody else's operations.
    /// And the evidence differs per fault by exactly the same split as the two questions
    /// above: write-error is proven by operations REFUSED, silent-corruption refuses
    /// nothing at all and is proven by bytes ALTERED.
    ///
    /// ⚠️ Asking only about refusals here would be the same defect this type was created
    /// to fix, one level up: correct for the fault that existed first, silently false for
    /// the one that arrived second. A run of silent-corruption would report "the fault
    /// was not injected" no matter how thoroughly it had corrupted the medium.
    ///
    /// A fault this version cannot carry answers false rather than throwing. It was never
    /// armed, so nothing about it took effect, and that is a true answer rather than a
    /// missing one.
    /// </remarks>
    /// <param name="fault">The fault that was armed.</param>
    /// <param name="seen">What the device counted while it was armed.</param>
    /// <param name="state">What the system said, asked back, about the faults that move no counter.</param>
    public static bool TookEffect(FaultKind fault, FaultCounters seen, FaultStateReading state) => fault switch
        {
            FaultKind.WriteError => seen.RefusedOperations > 0,
            FaultKind.SilentCorruption => seen.AlteredBytes > 0,

            // 🔴 A FOURTH COUNTER RATHER THAN A REUSED ONE, and the argument for reusing
            // is worth answering because it is tempting. This fault refuses nothing and
            // alters nothing, so both counters above stay at zero however slow the
            // device was - a branch reading either of them would report the most
            // thoroughly delayed run as a fault that never fired. It is the same shape
            // of mistake as asking about refusals for write-protect, arriving a second
            // time, and the type header already says the split is per fault.
            //
            // ⚠️ WHAT THIS PROVES AND WHAT IT DOES NOT. It proves the device held
            // somebody's operations back, not that the application noticed. The two are
            // close here in a way they are not for the other faults: the target sees
            // only the initiator's traffic, so a delayed operation IS one somebody was
            // waiting on. Measured 2026-09-07, the wait is essentially one for one - a
            // 128 KiB write took 30 ms clean and 7066 ms with a second injected per
            // operation across seven of them.
            //
            // The variant rejected: requiring elapsed time above some threshold. It
            // would make the flag depend on the clock of the machine running the
            // scenario, which is what D24 forbids and what ADR-23 refused for input.
            FaultKind.Latency => seen.DelayedOperations > 0,

            // 🔴 NOT THE REFUSALS, AND THAT IS THE THIRD TIME THIS TYPE HAS HAD TO
            // SAY SO. Windows refuses a write to a read only disk before the command is
            // ever sent, so the target's counter stays at zero however hard an
            // application pushes - measured, twelve writes before arming and twelve
            // after. A branch asking about refusals here would report the most
            // thoroughly protected medium as a fault that never fired.
            //
            // ⚠️ THE HONEST WEAKNESS, WRITTEN DOWN RATHER THAN GLOSSED OVER. The other
            // two faults are proven by somebody BUMPING INTO them. This one is proven by
            // the medium BEING protected. Its shape in the catalogue is a period rather
            // than an event, so being true for the whole run is what it means for it to
            // be in effect - but it does follow that a run where the application never
            // wrote still says the fault took effect. The run report carries the
            // application's period beside this (ADR-66) - nothing reached the device while
            // the application ran, or the numbers that did - which is how a reader tells
            // those apart, and the verdict rules judge the application rather than this flag.
            //
            // The variant rejected: requiring a refused write here as well. It would
            // make the flag stronger and make it unreachable in the launch path, where
            // the tool performs no writes of its own - a fault that can never report
            // taking effect is worse than one that reports a state.
            FaultKind.WriteProtect => state.MediumReadOnly,

            // 🔴 EITHER HALF, AND THE SUM IS THE POINT. The device took effect the moment
            // it acknowledged a byte it had not committed - whether that byte was later
            // flushed onto the medium or lost with the cache. An application that wrote
            // and flushed everything leaves UnflushedBytes at zero and FlushedBytes above
            // it, and that is the fault WORKING and the application surviving it: the
            // same split write-protect made between "the medium was protected" and "the
            // application ran into it". Asking only about lost bytes here would report
            // the careful application's run as a fault that never fired, and send its
            // author looking for a broken mechanism.
            //
            // ⚠️ ZERO AND ZERO means nothing was ever written to the device while the
            // fault was armed. deviceServedOperations, reported beside this, is what
            // tells "the application never came near" apart from "the arming did not
            // take" - measured 2026-09-22, a four second hold with no application wrote
            // nothing on its own.
            FaultKind.UnflushedWriteCache => seen.UnflushedBytes + seen.FlushedBytes > 0,

            // 🔴 A STATE, LIKE write-protect, AND FOR THE SAME REASON - ADR-65 point 7. A
            // write that meets a full volume is turned away by the file system before any
            // command leaves the machine, so no counter on the device moves however hard an
            // application pushes. The evidence is that the system, asked back, reported the
            // volume as full as the scenario wanted - and the executor sets the number only
            // when it did, so its presence is the answer.
            //
            // ⚠️ THE SAME HONEST WEAKNESS AS write-protect: a run whose application never
            // wrote still says the fault took effect. deviceServedOperations beside it tells
            // the two apart.
            FaultKind.NoSpace => state.FreeBytes is not null,

            // A STATE FOR THE THIRD TIME, and here no counter could even exist: the target is
            // what counts, and the point of this fault is that it is no longer there. What a
            // command meets after that is not counted as refused, because refusing is something
            // a device does. The evidence is the system's own list of disks, read by serial.
            FaultKind.AbruptDisconnect => state.DiskGone,

            // A fault this version cannot carry answers false rather than throwing, and
            // so does one added to the enum without a branch here. False means nothing
            // took effect, which is the under claiming direction and the safe one -
            // arming refuses an unknown fault long before this is reached.
            _ => false,
        };
}
