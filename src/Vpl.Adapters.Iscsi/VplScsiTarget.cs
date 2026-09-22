using ISCSI.Server;
using SCSI;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The SCSI target that answers for one virtual device.
/// </summary>
/// <remarks>
/// Intercepts exactly the commands whose answers carry device identity and geometry,
/// and delegates everything else to the library. Intercepting more would mean
/// reimplementing a SCSI stack that already works, intercepting less would mean the
/// device is whatever the library decided rather than what the scenario asked for.
///
/// 🔴 A TRAP INHERITED FROM THE PROBES, kept written down because it cost a
/// measurement run: the STANDARD inquiry is not handled here. It is handled inside
/// the library's own target, and the only way to change its fields is the event this
/// class subscribes to. A hook attached to the wrong object produces a symptom
/// indistinguishable from the mechanism not existing - the device attaches, the
/// fields are the library's defaults, and nothing anywhere says so.
///
/// THIS IS THE HOT PATH. Handling one command runs once per operation the
/// application performs, which is tens of thousands of times when copying a large
/// file. No logging, no allocation beyond the answer itself, no locks.
/// </remarks>
internal sealed class VplScsiTarget : SCSITarget
{
    private readonly VirtualSCSITarget _inner;
    private readonly VirtualDisk _disk;
    private bool _identityAttached;
    private readonly (long Offset, long Length)? _corruptionRange;
    private readonly byte[] _supportedPages;
    private readonly byte[] _serialPage;
    private readonly byte[] _capacity10;
    private readonly byte[] _capacity16;

    public VplScsiTarget(VirtualDisk disk, DeviceProperties properties, string serial)
    {
        ArgumentNullException.ThrowIfNull(disk);
        ArgumentNullException.ThrowIfNull(properties);

        _inner = new VirtualSCSITarget([disk]);
        _disk = disk;

        SectorSizeKind sectorSize = properties.SectorSize
            ?? throw new ArgumentException("Sector size is required to create a device.", nameof(properties));
        long reportedSizeBytes = properties.ReportedSizeBytes
            ?? throw new ArgumentException("A capacity is required to create a device.", nameof(properties));

        int logicalBytes = sectorSize.LogicalBytes();
        long reportedSectors = ScsiAnswers.ReportedSectors(reportedSizeBytes, logicalBytes);
        int exponent = ScsiAnswers.LogicalBlocksPerPhysicalExponent(sectorSize);

        // Built once in the constructor rather than per command. The hot path may not
        // allocate, and these answers never change for the life of a device.
        _supportedPages = ScsiAnswers.SupportedVpdPages();
        _serialPage = ScsiAnswers.UnitSerialNumber(serial);
        _capacity10 = ScsiAnswers.ReadCapacity10(reportedSectors, logicalBytes);
        _capacity16 = ScsiAnswers.ReadCapacity16(reportedSectors, logicalBytes, exponent);

        // 🔴 FROM THE CORE, and the executor does not get a vote. Architecture 2c: the
        // executor carries out and never decides, because an executor choosing its own
        // fault parameters makes the seed worthless and the run unrepeatable. What the
        // range IS, and why it is this one rather than the whole device, is ADR-29.
        //
        // Counted from the REAL size, never the reported one. A device that lies about
        // its capacity would otherwise corrupt bytes past its own end, which the write
        // path silently drops - the fault would be armed on nothing.
        _corruptionRange = DeviceLayout.SilentCorruptionRange(
            properties.SizeBytes
                ?? throw new ArgumentException("A size is required to create a device.", nameof(properties)),
            logicalBytes);

        Removable = properties.Removable
            ?? throw new ArgumentException("Removability is required to create a device.", nameof(properties));
        Vendor = properties.Vendor;
        Product = properties.Product;
        Revision = properties.Revision;
        AdvertisesWriteCache = properties.AdvertisesWriteCache;
    }

    private bool Removable { get; }

    /// <summary>Whether MODE SENSE answers carry the write cache enable bit.</summary>
    /// <remarks>
    /// From the plan, like removability, and for the same reason: Windows reads it once
    /// at login. The record on DeviceProperties carries the measurement that made it a
    /// property of the device rather than of the fault.
    /// </remarks>
    private bool AdvertisesWriteCache { get; }

    private string Vendor { get; }

    private string Product { get; }

    private string Revision { get; }

    /// <summary>
    /// Attaches the standard inquiry hook to the object that actually serves it.
    /// </summary>
    /// <remarks>
    /// Separate from the constructor because the wiring is the part that goes wrong.
    /// The removable bit rides on this event and nothing else - the interception below
    /// never sees a non-VPD inquiry.
    /// </remarks>
    public void AttachIdentity()
    {
        // Called once today, and this refuses the second call rather than trusting that
        // it stays that way. Every call used to add ANOTHER handler with nothing taking
        // one off, so the answers would be written twice - harmless while they agree,
        // and impossible to reason about the moment they do not. The method is public
        // and its own remarks call it the part that goes wrong.
        if (_identityAttached)
        {
            throw new InvalidOperationException(
                "The identity is already attached to this target. Attaching it twice adds "
                + "a second handler and nothing removes the first.");
        }

        _identityAttached = true;

        _inner.OnStandardInquiry += (_, e) =>
        {
            e.Data.RMB = Removable;
            e.Data.VendorIdentification = Vendor;
            e.Data.ProductIdentification = Product;
            e.Data.ProductRevisionLevel = Revision;
        };
    }

    /// <summary>The fault this device is currently behaving as, if any.</summary>
    /// <remarks>
    /// Volatile because it is written by the run's own thread and read on the
    /// library's, once per operation. A lock here would sit on the hot path and buy
    /// nothing - a single enum write is already atomic, and there is no invariant
    /// spanning two fields to protect.
    /// </remarks>
    private volatile FaultKind _activeFault = FaultKind.None;

    /// <summary>How long the active fault holds each data operation back, in milliseconds.</summary>
    /// <remarks>
    /// 🔴 A SECOND FIELD BESIDE THE FAULT, AND THE PAIR IS NOT ATOMIC. Arming writes the
    /// delay FIRST and the kind SECOND, so the hot path can never read Latency beside a
    /// delay belonging to nothing - the worst it can read is the old fault beside a new
    /// delay, and no fault but this one looks at the number. Disarming reverses it: the
    /// kind goes to None first, so a delay left behind is never applied.
    ///
    /// A lock would make the pair atomic and would sit on a path that runs tens of
    /// thousands of times per copied file (architecture 15b), to protect an ordering
    /// that costs two lines to get right.
    /// </remarks>
    private volatile int _delayMs;

    /// <summary>How often the active fault strikes, as one in this many.</summary>
    /// <remarks>
    /// 🔴 THE SAME ORDERING DISCIPLINE AS THE DELAY ABOVE, AND FOR THE SAME REASON.
    /// Arming writes this and the key BEFORE the kind, so a hot path that sees a fault
    /// never sees somebody else's frequency beside it; disarming clears the kind first.
    /// One means every operation, which is both the default and what an armed fault with
    /// no modifier carries - so a device that never saw a scenario behaves as it always
    /// did, at the cost of one comparison.
    /// </remarks>
    private volatile int _oneIn = 1;

    /// <summary>The step's half of a draw, mixed by the core from the seed.</summary>
    /// <remarks>
    /// ⚠️ A NUMBER THIS CLASS CANNOT INTERPRET, and that is deliberate rather than
    /// incidental: the seed and the step number stay in the core, which is what keeps
    /// ADR-48's claim true for the draws as well as for the thresholds.
    /// </remarks>
    private ulong _drawKey;

    /// <summary>Which operation of the current step this is, counted from zero.</summary>
    /// <remarks>
    /// 🔴 PER STEP, RESET ON EVERY ARMING, because it is a coordinate rather than a
    /// statistic. Format section 9b makes a draw a function of the step and the index
    /// within it, so an index carried across a switch would make one step's results
    /// depend on how much traffic the step before it happened to see - and the whole
    /// point of drawing by coordinate is that it does not.
    ///
    /// ⚠️ IT COUNTS CANDIDATES, NOT COMMANDS. Only operations the fault could strike
    /// reach it, so the mode sense and inquiry traffic Windows generates cannot shift the
    /// draw. The glossary entry for operationIndex says the same thing from the other end.
    /// </remarks>
    private long _operationIndex;

    /// <summary>How many operations a frequency modifier judged, and how many it let through.</summary>
    /// <remarks>
    /// 🔴 THE PAIR IS THE ONLY EVIDENCE A MODIFIER LEAVES, and neither number is readable
    /// without the other. "Twelve refused" says a fault fired; "twelve of the sixty one
    /// it judged" says it fired as often as it was asked to, which is the thing one in
    /// five claims.
    ///
    /// ⚠️ BOTH STAY AT ZERO WHEN NO STEP ASKED FOR A FREQUENCY, and that is a true answer
    /// rather than a missing one: nothing was judged, because there was no modifier to
    /// judge it. The report names them after the modifier for exactly this reason - a
    /// field called "candidate operations" sitting at zero beside twelve refusals would
    /// read as a contradiction instead of as an absence.
    /// </remarks>
    private long _frequencyCandidates;

    private long _frequencyStrikes;

    private long _refusedOperations;

    private long _delayedOperations;

    /// <summary>Flush requests served while a fault was withholding durability.</summary>
    /// <remarks>
    /// On the target rather than on the disk, because a flush request is a SCSI event
    /// and the disk knows nothing about commands. The bytes it committed are counted
    /// where the copying happens.
    /// </remarks>
    private long _flushRequests;

    /// <summary>How many bytes this device has accepted and written.</summary>
    /// <remarks>
    /// 🔴 BYTES ACCEPTED, NEVER BYTES ASKED FOR - ADR-47. A refused write did not write,
    /// so it does not count, and the consequence is named rather than discovered: under a
    /// fault that refuses every write this counter STOPS, and a later step keyed to it
    /// never fires. That is the device telling the truth about itself, and the report says
    /// where the counter stood when a step did not fire.
    ///
    /// ⚠️ IT IS NOT WHAT THE APPLICATION WROTE, and the difference is measured. On exFAT
    /// the medium takes 17408 bytes more than the application asked for, per file,
    /// whatever the file's size - so a 4 KiB file costs 5.25 times itself and a 4 MiB file
    /// 1.004 times. Catalogue section 3h.1.
    /// </remarks>
    private long _mediumBytesWritten;

    /// <summary>The switches still to perform, and where we are in them.</summary>
    /// <remarks>
    /// 🔴 DATA HANDED DOWN BY THE CORE, NEVER A DECISION MADE HERE - ADR-48. The array is
    /// written once, before the device serves anything, and read from the library's
    /// threads afterwards. The index only ever moves forward, which is why FaultSchedule
    /// refuses thresholds that do not strictly increase.
    /// </remarks>
    private FaultScheduleEntry[] _schedule = [];

    private long[] _firedAtBytes = [];

    private int _nextEntry;

    /// <summary>The byte count at which the next switch happens.</summary>
    /// <remarks>
    /// 🔴 A CACHED COPY OF _schedule[_nextEntry].ThresholdBytes, AND IT EXISTS FOR THE HOT
    /// PATH ALONE. Every accepted write has to ask "is it time yet", which on a device
    /// with nothing left to do must cost one comparison against a field already in cache -
    /// not an array bounds check and an indexed load. MaxValue means "never again", so the
    /// common case of an exhausted or empty schedule takes the same single compare.
    /// </remarks>
    private long _nextThreshold = long.MaxValue;

    /// <summary>Raised when a switch is due that this path may not finish itself.</summary>
    /// <remarks>
    /// 🔴 NEVER DISPOSED, AND THAT IS THE SAFE DIRECTION RATHER THAN AN OVERSIGHT. The
    /// thread finishing a deferred switch and the teardown that stops it both signal this
    /// on their way out, so tearing it down to be tidy turns a release into an
    /// ObjectDisposedException on a thread where nothing catches. One event per device,
    /// for the life of a run that holds exactly one.
    /// </remarks>
    private readonly ManualResetEventSlim _deferredDue = new(false);

    /// <summary>Serialises finishing a deferred switch against the device going away.</summary>
    /// <remarks>
    /// ⚠️ NOT ON THE HOT PATH, AND IT HAS TO STAY THAT WAY. AdvanceSchedule never takes
    /// this lock - it raises the request and returns. It is held only by the thread
    /// finishing a deferred switch and by teardown, so that "it is not too late to arm"
    /// and "it is too late now" cannot both be true at once. Architecture 15b forbids a
    /// lock where commands are served, not everywhere.
    /// </remarks>
    private readonly object _deferredGate = new();

    /// <summary>The entry waiting for a system call to be made for it, or -1.</summary>
    private int _deferredEntry = -1;

    /// <summary>Set once the device is on its way out, so a late return arms nothing.</summary>
    private volatile bool _deferredStopped;

    /// <summary>How many operations the active fault has actually refused.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE EVIDENCE, and arming is not. A run may only claim a fault was
    /// injected once the device has refused something - claiming it on the strength
    /// of having armed it would report an intention as a result, which inviolable
    /// rule 1 forbids.
    /// </remarks>
    public long RefusedOperations => Volatile.Read(ref _refusedOperations);

    /// <summary>How many operations this device actually served on the medium.</summary>
    /// <remarks>
    /// Counted by the disk rather than here, so that an operation this target REFUSED is
    /// not also counted as served - the refusal returns above without the disk ever
    /// being asked.
    /// </remarks>
    public long ServedOperations => _disk.ServedOperations;

    /// <summary>How many bytes an armed corruption actually changed on the way out.</summary>
    public long AlteredBytes => _disk.AlteredBytes;

    /// <summary>How many bytes this device has accepted and written.</summary>
    public long MediumBytesWritten => Volatile.Read(ref _mediumBytesWritten);

    /// <summary>
    /// The byte count at which each scheduled switch actually happened, or -1 if it has
    /// not happened yet.
    /// </summary>
    /// <remarks>
    /// 🔴 WHAT HAPPENED, NOT WHAT WAS ASKED FOR, AND THE DIFFERENCE IS NOT NOISE. A
    /// command is known to have crossed a threshold only once it has been served, so the
    /// switch lands past the threshold by at least that command's payload - measured at
    /// 11 to 18 KB. Reporting the requested threshold instead would describe the tool's
    /// intention while the device did something slightly different, which is the shape of
    /// claim this project refuses everywhere else.
    /// </remarks>
    public IReadOnlyList<long> FiredAtBytes => _firedAtBytes;

    /// <summary>Whether every scheduled switch has happened.</summary>
    public bool ScheduleIsExhausted => Volatile.Read(ref _nextEntry) >= _schedule.Length;

    /// <summary>Whether a switch is waiting for somebody to make its system call.</summary>
    public bool DeferredArmingIsDue => Volatile.Read(ref _deferredEntry) >= 0;

    /// <summary>The fault a waiting switch will become, or None when none waits.</summary>
    /// <remarks>
    /// 🔴 ASKED RATHER THAN ASSUMED, BECAUSE ONE FAULT DEFERS TODAY AND THAT WILL CHANGE.
    /// The thread that finishes these switches knows how to make exactly one system call.
    /// A second deferring fault added to FaultBehaviour without a branch there would
    /// silently get write-protect's call made on its behalf, and the run would report a
    /// fault it never armed - the delayed fuse this project has already named twice. So
    /// the kind travels out and is checked, instead of being taken for granted.
    /// </remarks>
    public FaultKind PendingDeferredFault
    {
        get
        {
            int waiting = Volatile.Read(ref _deferredEntry);
            return waiting >= 0 ? _schedule[waiting].Kind : FaultKind.None;
        }
    }

    /// <summary>Whether any switch still to come will need a system call of its own.</summary>
    /// <remarks>
    /// Asked once, after the schedule is loaded, so that a run with nothing to defer pays
    /// for no thread at all. Entries already behind the index cannot come round again -
    /// the index only moves forward, which is what FaultSchedule's strictly increasing
    /// thresholds guarantee.
    /// </remarks>
    public bool DeferredArmingIsAhead
    {
        get
        {
            for (int entry = Volatile.Read(ref _nextEntry); entry < _schedule.Length; entry++)
            {
                if (FaultBehaviour.NeedsDeferredArming(_schedule[entry].Kind))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>How many data operations an armed delay actually held back.</summary>
    /// <remarks>
    /// Counted AFTER the wait rather than before it, so an operation still sleeping is
    /// not yet reported as delayed. Measured on the test machine 2026-09-07: a fault
    /// lifted while an operation is in flight does not cancel that operation, which
    /// finishes its wait and only then is counted - the count and the elapsed time stay
    /// consistent with each other rather than one running ahead.
    /// </remarks>
    public long DelayedOperations => Volatile.Read(ref _delayedOperations);

    /// <summary>Bytes acknowledged that the medium does not hold - cached now or dropped.</summary>
    public long UnflushedBytes => _disk.UnflushedBytes;

    /// <summary>Bytes the cache committed to the medium on request.</summary>
    public long FlushedBytes => _disk.FlushedBytes;

    /// <summary>Flush requests served while a fault was withholding durability.</summary>
    public long FlushRequests => Volatile.Read(ref _flushRequests);

    /// <summary>
    /// Allocates the write back cache ahead of a schedule that will need it.
    /// </summary>
    /// <remarks>
    /// Asked by the executor before the schedule is loaded, for the reason CanCarry is
    /// asked then: a fault with nowhere to put its bytes has to be reported to a person
    /// before the device is handed to anybody, not discovered at a threshold.
    /// </remarks>
    public bool TryPrepareWriteBackCache() => _disk.TryPrepareWriteBackCache();

    /// <summary>Makes this device start behaving as the given fault describes.</summary>
    /// <returns><c>false</c> when this device cannot carry the fault at all.</returns>
    /// <remarks>
    /// Returns a verdict rather than assuming success, because one of the two faults
    /// needs somewhere to bite. A device holding no whole sector has no range to corrupt,
    /// and arming silently on it would leave the run reporting an armed fault that could
    /// never fire - an intention dressed as a result.
    /// </remarks>
    public bool Arm(FaultKind fault, FaultParameters parameters) =>
        Arm(fault, parameters, FaultFrequency.Always, 0UL);

    /// <summary>Makes this device behave as one entry of a schedule describes.</summary>
    /// <remarks>
    /// 🔴 THE ONLY WAY A FREQUENCY EVER REACHES THIS DEVICE, and the two argument form
    /// above is not a shortcut to it but a different statement: "this fault, on every
    /// operation". Both leave the device in a coherent state, which is what makes the
    /// pair safe - the short form RESETS the frequency rather than leaving the previous
    /// one behind, so no call site can inherit a modifier it did not ask for.
    /// </remarks>
    public bool Arm(FaultScheduleEntry entry) =>
        Arm(entry.Kind, entry.Parameters, entry.Frequency, entry.DrawKey);

    private bool Arm(FaultKind fault, FaultParameters parameters, FaultFrequency frequency, ulong drawKey)
    {
        bool altersContent = FaultBehaviour.AltersContentOnRead(fault);

        if (altersContent && _corruptionRange is null)
        {
            return false;
        }

        // 🔴 SET ON EVERY ARMING, not only when a content fault arrives. The port
        // promises that a second fault REPLACES the first, and a branch that only
        // switched corruption ON would leave it running under write-error - a device
        // returning altered bytes while the run reports a fault that says nothing about
        // content. Unreachable today, because a run injects once; the contract is what
        // has to be true, not the current call pattern.
        _disk.SetCorruption(altersContent ? _corruptionRange : null);

        // 🔴 THE END OF A WITHHOLDING PERIOD IS THE MEDIUM GOING AWAY, and it happens on
        // every switch out of that fault - to another fault, to None at teardown, or to
        // the same fault again, because two steps are two periods. Whatever the cache
        // still held is lost; nothing of it reaches the medium.
        //
        // ⚠️ THE FLAG GOES DOWN BEFORE THE CACHE IS DROPPED. A write arriving between the
        // two lines then lands on the medium, which is what a write to a medium with no
        // fault should do. The other order would put it in a cache about to be
        // forgotten - a byte lost under a fault the report says had already ended.
        //
        // Switching INTO the fault comes after, with the cache already allocated: the
        // executor prepared it when the schedule was accepted, and SetWithholding
        // refuses to run without one rather than letting the first write fault on a
        // library thread.
        bool withholds = FaultBehaviour.WithholdsDurability(fault);

        if (FaultBehaviour.WithholdsDurability(_activeFault))
        {
            _disk.SetWithholding(false);
            _disk.DropWriteBackCache();
        }

        if (withholds)
        {
            _disk.SetWithholding(true);
        }

        // 🔴 ORDER IS LOAD BEARING IN BOTH DIRECTIONS, and it is the whole reason these
        // two fields need no lock. Arming: the delay lands BEFORE the kind, so a reader
        // seeing Latency always sees the delay that belongs to it. Disarming: the kind
        // goes to None first and only then is the delay cleared, so a delay outliving
        // its fault by a few instructions is never applied to anything.
        //
        // A fault that takes no delay clears it rather than leaving the previous one -
        // same argument as the corruption line above, and the same failure if skipped: a
        // device still waiting under a fault whose report says nothing about waiting.
        // 🔴 BEFORE THE KIND, LIKE THE DELAY BELOW, AND THE INDEX GOES TO ZERO HERE. The
        // index is a coordinate within THIS step: carrying one over from the step before
        // would make a draw depend on traffic that belonged to a different entry, which
        // is the one thing drawing by coordinate exists to prevent.
        Volatile.Write(ref _operationIndex, 0);
        _drawKey = drawKey;
        _oneIn = frequency.OneIn;

        if (FaultBehaviour.DelaysOperations(fault))
        {
            _delayMs = parameters.DelayMs;
            _activeFault = fault;
        }
        else
        {
            _activeFault = fault;
            _delayMs = 0;
        }

        return true;
    }

    /// <summary>
    /// Whether the active fault strikes this operation, counting it either way.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY CANDIDATE IS COUNTED BEFORE THE ANSWER IS DECIDED, and that ordering is
    /// the evidence rather than bookkeeping. A run under one in five has to be able to
    /// say "it struck twelve of the sixty one it could have"; counting only the strikes
    /// would leave a reader unable to tell a modifier that worked from a fault that
    /// barely fired.
    ///
    /// ⚠️ THE COMMON CASE PAYS ONE COMPARISON. A device with no modifier has _oneIn at
    /// one, so this returns before mixing anything - which matters on a path that runs
    /// tens of thousands of times while one file is copied (architecture 15b).
    ///
    /// The index is taken with an interlocked increment, so two library threads serving
    /// at once get different coordinates rather than the same one. That makes the SET of
    /// indices deterministic while their assignment to particular commands is not - which
    /// is the honest limit of this promise and is written down in ADR-55.
    /// </remarks>
    private bool StrikesThisOperation()
    {
        int oneIn = _oneIn;

        if (oneIn <= 1)
        {
            return true;
        }

        Interlocked.Increment(ref _frequencyCandidates);
        long index = Interlocked.Increment(ref _operationIndex) - 1;

        if (!CoordinateDraw.Hits(_drawKey, index, new FaultFrequency(oneIn)))
        {
            return false;
        }

        Interlocked.Increment(ref _frequencyStrikes);
        return true;
    }

    /// <summary>How many operations a frequency modifier judged during this run.</summary>
    public long FrequencyCandidates => Volatile.Read(ref _frequencyCandidates);

    /// <summary>How many of those it let the fault strike.</summary>
    public long FrequencyStrikes => Volatile.Read(ref _frequencyStrikes);

    /// <summary>Stops the device behaving as any fault, and stops the schedule.</summary>
    /// <remarks>
    /// 🔴 BOTH HALVES, AND THE SECOND ONE IS THE POINT. Clearing the active fault alone
    /// would leave the schedule live: one more write arriving during teardown - from the
    /// system flushing, from a volume being dismounted - could cross the next threshold and
    /// arm a fault on a device the run has already finished reporting on. The counter that
    /// drives it is the very thing teardown provokes.
    ///
    /// ⚠️ IT DOES NOT UNDO WHAT ALREADY HAPPENED. FiredAtBytes keeps its record, because
    /// the run reads that as evidence after the device is released and the truth about
    /// what fired does not change when the device goes away.
    /// </remarks>
    public void Disarm()
    {
        // Order matters the same way it does in Arm: the schedule is silenced first, so
        // nothing can re-arm between the two writes.
        _nextThreshold = long.MaxValue;
        _nextEntry = _schedule.Length;

        // 🔴 THE FLAG AND THE CLEARING GO TOGETHER OR THE RACE STAYS OPEN - ADR-51.
        // Setting the flag and then clearing the fault as two separate steps leaves a
        // window in which a deferred switch has already read "not stopped" and arms after
        // the clearing - a device left faulty by the very call that put it down. Under
        // the lock, the thread finishing a switch either gets in before this and is
        // cleared by the line below, or arrives after and finds it is too late.
        lock (_deferredGate)
        {
            _deferredStopped = true;
            Arm(FaultKind.None, FaultParameters.None);
        }

        // Woken last, once there is nothing left for it to do. It reads the flag above
        // and leaves.
        _deferredDue.Set();
    }

    /// <summary>Whether this device could carry the given fault at all.</summary>
    /// <remarks>
    /// 🔴 ASKED BEFORE THE SCHEDULE IS ACCEPTED, NEVER WHEN A THRESHOLD FIRES. A fault
    /// that has nowhere to bite has to be reported to a person, and the moment a threshold
    /// is crossed is on the hot path with nobody listening - by then the application is
    /// already running and the run has promised the fault would happen. Answering this up
    /// front is what lets a schedule be refused whole, with a sentence, before the device
    /// is handed to anybody.
    /// </remarks>
    public bool CanCarry(FaultKind fault) =>
        !FaultBehaviour.AltersContentOnRead(fault) || _corruptionRange is not null;

    /// <summary>Hands this device the switches it is to perform, by byte count.</summary>
    /// <remarks>
    /// Written once, before the device serves anything. The entry at threshold zero, if
    /// there is one, is applied here rather than on the first write - a device meant to be
    /// faulty from the start must be faulty before the first operation, not after it.
    /// </remarks>
    /// <returns><c>false</c> when some entry names a fault this device cannot carry.</returns>
    public bool LoadSchedule(FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        foreach (FaultScheduleEntry entry in schedule.Entries)
        {
            if (!CanCarry(entry.Kind))
            {
                return false;
            }
        }

        _schedule = [.. schedule.Entries];
        _firedAtBytes = new long[_schedule.Length];
        Array.Fill(_firedAtBytes, -1L);
        _nextEntry = 0;
        _nextThreshold = _schedule.Length > 0 ? _schedule[0].ThresholdBytes : long.MaxValue;

        // A schedule loaded onto a device that was never taken down starts with nothing
        // deferred and nothing stopped. Written out rather than left to the field
        // initialisers, because this method is the one place a second schedule could
        // arrive - and it would otherwise inherit the first one's ending.
        _deferredEntry = -1;
        _deferredStopped = false;
        _deferredDue.Reset();

        // A schedule starting at zero is already due: nothing has been written, and
        // nothing needs to be for the first switch to be owed.
        AdvanceSchedule(Volatile.Read(ref _mediumBytesWritten));
        return true;
    }

    /// <summary>Applies every scheduled switch the counter has now reached.</summary>
    /// <remarks>
    /// 🔴 A LOOP RATHER THAN ONE STEP, because a single command can carry enough bytes to
    /// cross two thresholds at once. Stopping after one would leave the device behaving as
    /// a step the scenario had already moved past, and the next switch would wait for a
    /// write that may never come.
    ///
    /// ⚠️ THE SWAP IS WHAT MAKES THIS SAFE ON SEVERAL THREADS, not the lock that is not
    /// here. Commands arrive on the library's own threads; the exchange means exactly one
    /// of them applies any given entry, and a loser simply re-reads and finds nothing left
    /// to do. A lock on this path would sit where architecture 15b forbids it.
    /// </remarks>
    private void AdvanceSchedule(long written)
    {
        while (written >= Volatile.Read(ref _nextThreshold))
        {
            int next = Volatile.Read(ref _nextEntry);

            if (next >= _schedule.Length)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _nextEntry, next + 1, next) != next)
            {
                // Somebody else took this entry. Re-read and see whether the one after it
                // is owed as well.
                continue;
            }

            FaultScheduleEntry entry = _schedule[next];

            if (FaultBehaviour.NeedsDeferredArming(entry.Kind))
            {
                // 🔴 THE SCHEDULE STOPS HERE UNTIL SOMEBODY ELSE FINISHES - ADR-51, and
                // the pause is the whole point rather than caution. The system call this
                // switch owes takes time: measured on 2026-09-07 the read only attribute
                // landed 4612 ms into a 4730 ms write, and at the write rates measured on
                // the same machine that is tens of megabytes of traffic. A schedule
                // running on through it would let a LATER entry arm first and then be
                // overwritten by this one coming back - one step cancelling another in
                // silence, in an order nobody wrote.
                //
                // ⚠️ IT COSTS NOTHING TO STAND STILL. MaxValue here is the same single
                // write an exhausted schedule already makes, so the hot path pays no
                // instruction for the pause. The signal below is paid ONCE PER SWITCH and
                // not per command - the schedule stands still immediately after it, so
                // this branch cannot run again until somebody else has finished.
                //
                // Nothing is armed and no count is recorded: this entry has not fired
                // yet, and saying that it has is exactly what it must not do.
                _nextThreshold = long.MaxValue;
                Volatile.Write(ref _deferredEntry, next);
                _deferredDue.Set();
                return;
            }

            // Recorded here, one instruction before the switch itself, which for every
            // fault armed on this path is the moment it takes effect. ADR-51 puts the
            // count at the moment of EFFECT rather than of decision; the two are the same
            // pair of writes here and are a system call apart above.
            Volatile.Write(ref _firedAtBytes[next], written);

            _nextThreshold = next + 1 < _schedule.Length
                ? _schedule[next + 1].ThresholdBytes
                : long.MaxValue;

            // Arm cannot fail here: every entry was checked against CanCarry before this
            // schedule was accepted, which is the whole reason that check is separate.
            //
            // The WHOLE entry rather than two of its fields, so that a modifier added to
            // the schedule later cannot be dropped by a call site that was written before
            // it existed - which is exactly how the frequency would have been lost here.
            Arm(entry);
        }
    }

    /// <summary>Waits until a deferred switch is due, or until the device goes away.</summary>
    /// <remarks>
    /// 🔴 A BLOCKING WAIT ON A THREAD THAT IS NOT SERVING COMMANDS. That is the entire
    /// arrangement ADR-49 describes: the hot path may not block, so it raises a request
    /// and returns, and somebody with nothing else to do waits here instead. A poll would
    /// have answered the same question later and less exactly - and ADR-48 measured what
    /// polling costs.
    /// </remarks>
    /// <returns><c>false</c> when the wait ended because the device is on its way out.</returns>
    public bool WaitForDeferredArming()
    {
        _deferredDue.Wait();
        _deferredDue.Reset();

        // Both halves are asked, because the wait ends for two different reasons and only
        // one of them has work in it. Teardown signals the same event to be let go of.
        return !_deferredStopped && Volatile.Read(ref _deferredEntry) >= 0;
    }

    /// <summary>Finishes a deferred switch once its system call has come back.</summary>
    /// <remarks>
    /// 🔴 THE COUNT IS READ HERE, NOT WHERE THE DECISION WAS TAKEN - ADR-51. Between the
    /// two the medium has gone on accepting bytes, and that difference is the only visible
    /// evidence of what the deferral cost. Hiding it by recording the earlier number would
    /// describe the tool's intention, which is the claim this project refuses everywhere.
    ///
    /// ⚠️ A FAILED CALL ARMS NOTHING AND STILL LETS THE SCHEDULE GO ON. ADR-49 settled the
    /// first half: half of write-protect under its full name is a different experiment
    /// whose result looks correct. The second half is this method's own: the entries after
    /// this one asked for nothing that just failed, so freezing them would punish steps
    /// that had no part in it.
    /// </remarks>
    /// <param name="armed">Whether the system call succeeded and was read back.</param>
    public void CompleteDeferredArming(bool armed)
    {
        int waiting = Volatile.Read(ref _deferredEntry);

        if (waiting < 0)
        {
            return;
        }

        lock (_deferredGate)
        {
            Volatile.Write(ref _deferredEntry, -1);

            // Teardown got here first. The device is being put down, so nothing may start
            // behaving as a fault now - and the schedule it would resume is already
            // silenced.
            if (_deferredStopped)
            {
                return;
            }

            // 🔴 CLEARED BEFORE THE THRESHOLD BELOW IS RESTORED, AND THAT ORDER IS THE
            // WHOLE OF IT. The only other thing that raises this event is a switch coming
            // due, which cannot happen until that threshold is back - so clearing here
            // can never swallow a request, while clearing afterwards could. Without it, a
            // switch finished synchronously at load time leaves the event standing and
            // the thread started for the NEXT one wakes at once, finds nothing, and goes
            // home.
            _deferredDue.Reset();

            if (armed)
            {
                Volatile.Write(ref _firedAtBytes[waiting], Volatile.Read(ref _mediumBytesWritten));
                Arm(_schedule[waiting]);
            }

            _nextThreshold = waiting + 1 < _schedule.Length
                ? _schedule[waiting + 1].ThresholdBytes
                : long.MaxValue;
        }

        // 🔴 ASKED AGAIN RATHER THAN LEFT TO THE NEXT WRITE, and the reason is the fault
        // that was just armed. A protected medium accepts nothing, so the counter stops -
        // a threshold crossed WHILE the system call was in flight would then wait for a
        // write that can never arrive. Outside the lock, because this may raise the next
        // request and there is nothing left here to protect.
        AdvanceSchedule(Volatile.Read(ref _mediumBytesWritten));
    }

    public override SCSIStatusCodeName ExecuteCommand(
        byte[] commandBytes,
        LUNStructure lun,
        byte[] data,
        out byte[] response)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        // 🔴 THE BYTES ARRIVE FROM ANY PROCESS ON THE MACHINE, AT ANY PRIVILEGE LEVEL.
        // That sentence is already written above the executor that opens this socket,
        // and this was the one place in the product reading from that surface without
        // checking anything. An empty command block indexed the array below and threw
        // on one of the library's threads, where nothing catches - so a stranger could
        // end the run of somebody who was testing their own application.
        //
        // Answered with a check condition rather than ignored, because a command that
        // makes no sense is a command that failed, and silence would leave the caller
        // waiting for an answer that never comes.
        if (commandBytes.Length < 1)
        {
            response = [];
            return SCSIStatusCodeName.CheckCondition;
        }

        byte operation = commandBytes[0];

        // 🔴 BEFORE THE WORK, BECAUSE THAT IS WHAT A SLOW MEDIUM IS. The medium is not
        // slow at deciding what to do, it is slow at answering, and an operation held
        // back here is one the initiator is waiting on - which is the whole evidence
        // this fault has. Nothing else about the command changes: it is served
        // afterwards, correctly, with no error and no altered byte.
        //
        // The cost on a device with no fault is one comparison against a field already
        // in cache, the same as the branch below, and neither the delay nor the counter
        // is touched.
        //
        // ⚠️ THE WAIT IS NOT INTERRUPTIBLE AND THAT IS MEASURED, NOT ASSUMED. Lifting
        // the fault does not cancel an operation already sleeping here - measured on the
        // test machine 2026-09-07, where a control arm at zero delay took 19 seconds
        // because one operation from the previous arm was still inside this line. The
        // teardown disarms before releasing, so the longest a release can be held up is
        // one delay, and the range that delay may take is bounded for this reason among
        // others (FaultLimits).
        // The draw sits last here for the same cost reason it does below, and the
        // candidate is a DATA operation rather than any command - so "one operation in
        // five is slow" counts the reads and writes somebody is waiting on, not the
        // identity queries Windows sends on its own schedule.
        if (FaultBehaviour.DelaysOperations(_activeFault)
            && ScsiAnswers.IsDataOperation(operation)
            && StrikesThisOperation())
        {
            int delayMs = _delayMs;
            if (delayMs > 0)
            {
                Thread.Sleep(delayMs);

                // Counted AFTER the wait, so an operation still sleeping is not yet
                // claimed as delayed. A run reading the counter while one is in flight
                // gets the number it can prove.
                Interlocked.Increment(ref _delayedOperations);
            }
        }

        // FIRST AMONG THE FAULTS THAT CHANGE THE ANSWER, and the order is about cost
        // rather than precedence. On a device with
        // no fault this is one comparison against a field already in cache, which is
        // what keeps the check affordable on a path that runs tens of thousands of
        // times while an application copies a single file.
        //
        // Reads, INQUIRY and READ CAPACITY still answer normally while write-error is
        // active. That is the fault as the catalogue describes it - the medium refuses
        // to ACCEPT bytes, it does not disappear - and a device that stopped answering
        // identity queries would be an abrupt-disconnect wearing the wrong name.
        //
        // 🔴 THE TEST NAMES THE FAULT AND MUST KEEP NAMING IT. This line asked "is any
        // fault active" while exactly one existed, which was correct and became wrong
        // the moment a second arrived: silent-corruption succeeds at every write by
        // definition, and a device refusing them would be write-error under the wrong
        // name - the failure that is worst here, because the run still looks right.
        // 🔴 THE DRAW COMES LAST, AFTER BOTH CHEAP TESTS, AND THE ORDER IS THE WHOLE
        // COST STORY. A device with no fault never reaches it; a device with a fault but
        // no modifier returns from it on one comparison; only a write under a fault that
        // was asked to strike one in N pays for a mix. Putting it first would charge
        // every command on every device for a feature almost none of them use.
        //
        // ⚠️ AND IT MUST NOT BE DRAWN FOR OPERATIONS THE FAULT WOULD NOT TOUCH ANYWAY.
        // Reads reaching this line are already excluded by IsWrite, so the index counts
        // candidates rather than commands - which is what makes "one write in five" mean
        // one WRITE and not one command of any kind. The glossary entry for
        // operationIndex is the same sentence from the other side.
        if (FaultBehaviour.RefusesWrites(_activeFault)
            && ScsiAnswers.IsWrite(operation)
            && StrikesThisOperation())
        {
            Interlocked.Increment(ref _refusedOperations);

            // 🔴 THE SENSE DATA NAMES THE FAULT, and until write-protect arrived there
            // was only one thing it could say. Both codes were measured to reach an
            // application through a file system as ERROR_IO_DEVICE 1117 - the storage
            // stack collapses sense data into one code, which is why the scenario format
            // no longer offers to choose it (ADR-12), and the tool reports the code that
            // ARRIVED instead. They are still told apart here, because the sense data is
            // what the device says about itself and a protected medium claiming a medium
            // error would be lying to anything that reads it.
            //
            // ⚠️ FOR write-protect THIS BRANCH IS THE BACKSTOP, NOT THE MECHANISM.
            // Windows turns a write to a read only disk away before it reaches us, so in
            // an ordinary run this never fires for it - measured, the counter did not
            // move under either write route. It fires for an initiator that ignores the
            // MODE SENSE answer, and the socket is open to any process on the machine,
            // so that is a real case rather than a hypothetical one.
            response = FaultBehaviour.ReportsMediumProtected(_activeFault)
                ? SenseDataParameter.GetDataProtectSenseData().GetBytes()
                : SenseDataParameter.GetMediumErrorWriteFaultSenseData().GetBytes();

            return SCSIStatusCodeName.CheckCondition;
        }

        // 🔴 THE MEDIUM ANSWERING FOR ITSELF, which is a different job from refusing
        // above. Measured on 2026-09-06: this bit alone stops nothing - twenty nine
        // writes reached the medium across two runs while it was set - but it is what
        // makes Get-Disk report the medium read only and what makes a volume mounted
        // afterwards come up read only. Without it the disk would say it is writable
        // while the tool claims a write protected medium, which is a device lying about
        // itself in the one product whose whole job is being honest about devices.
        //
        // The inner target composes the answer and one bit of it is overwritten, rather
        // than the whole answer being built here. It carries the block descriptor and
        // the mode pages Windows asked for, and rebuilding those to change a flag would
        // be copying somebody else's work in order to edit it.
        //
        // ⚠️ MODE SENSE(6) IS THE ONE WINDOWS SENDS. The ten byte form is handled too
        // because the command exists and an initiator may use it, not because it was
        // observed - measured, only 0x1A arrived. Its header is longer, so the flag sits
        // one byte further along.
        //
        // 🔴 TWO REASONS TO EDIT A MODE SENSE ANSWER SINCE 2026-09-22, and they are
        // asked together so the library composes the answer once. The write cache bit
        // is a property of the DEVICE, set at login and never re-read, so it is patched
        // whenever the plan says so and not only while a fault is armed - a bit that
        // appeared at arming would be a bit nobody read (DeviceProperties says why).
        bool reportsProtected = FaultBehaviour.ReportsMediumProtected(_activeFault);

        if ((reportsProtected || AdvertisesWriteCache) && ScsiAnswers.IsModeSense(operation))
        {
            SCSIStatusCodeName answered = _inner.ExecuteCommand(commandBytes, lun, data, out response);

            if (answered == SCSIStatusCodeName.Good)
            {
                if (reportsProtected)
                {
                    ScsiAnswers.MarkWriteProtected(response, operation);
                }

                if (AdvertisesWriteCache)
                {
                    ScsiAnswers.MarkWriteCacheEnabled(response, operation);
                }
            }

            return answered;
        }

        // 🔴 THE MEDIUM HONOURING A REQUEST, which no other branch on this path does. A
        // flush request while writes are being withheld commits the cache to the medium
        // and is counted as the application's - measured 2026-09-22, Windows sends one
        // exactly when an application asks for a flush and never on its own during a
        // run. The library would answer Good without doing anything, which is the
        // "swallow" of the 2026-08-17 probe and precisely not this fault.
        //
        // A write carrying the force unit access bit is the per write form of the same
        // request. It is served through the cache and the cache is then committed, so
        // the bytes the initiator asked to be durable are durable when the answer goes
        // back - never observed on this device, honoured anyway, because a device that
        // cached such a write would be lying about the one thing the bit guarantees.
        // The commit takes the rest of the cache with it, as a real device may.
        if (FaultBehaviour.WithholdsDurability(_activeFault))
        {
            if (ScsiAnswers.IsSynchronizeCache(operation))
            {
                Interlocked.Increment(ref _flushRequests);
                _disk.CommitWriteBackCache();
                response = [];
                return SCSIStatusCodeName.Good;
            }

            if (ScsiAnswers.IsForcedUnitAccess(commandBytes))
            {
                SCSIStatusCodeName written = _inner.ExecuteCommand(commandBytes, lun, data, out response);

                if (written == SCSIStatusCodeName.Good)
                {
                    _disk.CommitWriteBackCache();
                }

                CountAcceptedWrite(operation, written, data);
                return written;
            }
        }

        // Each branch below states the length IT needs rather than one check up front
        // covering the longest of them. A single check would refuse a short command that
        // the inner target handles perfectly well, which trades one wrong answer for
        // another.
        // 🔴 A COPY RATHER THAN THE CACHED ARRAY ITSELF. These four answers are built
        // once because the hot path may not allocate - and identity queries are not the
        // hot path. Handing out the array means trusting the library never to trim it to
        // an allocation length or pad it in place, and the failure that would cause is
        // the worst kind this product has: the device keeps working and reports the
        // wrong identity, permanently, for every query after the first.
        //
        // ⚠️ Copying is cheaper to be sure of than reading somebody else's code, and it
        // costs one small allocation on commands Windows sends a handful of times per
        // session. WRITE and READ do not come through here.
        if (operation == ScsiAnswers.InquiryOpcode && commandBytes.Length >= 3)
        {
            bool vitalProductData = (commandBytes[1] & 0x01) != 0;

            if (vitalProductData)
            {
                byte page = commandBytes[2];

                if (page == ScsiAnswers.SupportedPagesPage)
                {
                    response = [.. _supportedPages];
                    return SCSIStatusCodeName.Good;
                }

                if (page == ScsiAnswers.UnitSerialNumberPage)
                {
                    response = [.. _serialPage];
                    return SCSIStatusCodeName.Good;
                }
            }
        }
        else if (operation == ScsiAnswers.ReadCapacity10Opcode)
        {
            response = [.. _capacity10];
            return SCSIStatusCodeName.Good;
        }
        else if (operation == ScsiAnswers.ServiceActionIn16Opcode
                 && commandBytes.Length >= 2
                 && (commandBytes[1] & 0x1F) == ScsiAnswers.ReadCapacity16ServiceAction)
        {
            response = [.. _capacity16];
            return SCSIStatusCodeName.Good;
        }

        // 🔴 THE LIBRARY DOES NOT CHECK THE LENGTH EITHER, AND THAT IS MEASURED RATHER
        // THAN FEARED. On 2026-09-03 a command block carrying only the INQUIRY opcode
        // reached SCSI.InquiryCommand's constructor and came back as an
        // IndexOutOfRangeException. Guarding only the bytes THIS class reads would have
        // left the process exactly as easy to end - the refusal would simply have moved
        // one frame deeper.
        //
        // ⚠️ CATCHING BROADLY HERE IS DELIBERATE AND IS NOT A HABIT TO COPY. This method
        // runs on the library's own threads, where an escaping exception ends the process
        // instead of the request, and the bytes reaching it come from any process on the
        // machine. A refusal is an answer; a dead process is somebody's test run lost.
        // Everywhere else in this product a narrow catch is the rule.
        SCSIStatusCodeName served;

        try
        {
            served = _inner.ExecuteCommand(commandBytes, lun, data, out response);
        }
        catch (Exception failure) when (WorthRefusingRatherThanDyingOn(failure))
        {
            response = [];
            return SCSIStatusCodeName.CheckCondition;
        }

        CountAcceptedWrite(operation, served, data);
        return served;
    }

    /// <summary>Moves the byte counter for a write the device accepted, and the schedule with it.</summary>
    /// <remarks>
    /// 🔴 COUNTED AFTER THE MEDIUM TOOK THE BYTES, AND ONLY THEN - ADR-47. A write that
    /// came back anything but Good did not write, so counting it would let a threshold
    /// be reached by operations the device refused. The refusing branches return long
    /// before this is reached, so they are already excluded; this guards the ones the
    /// library itself turns away.
    ///
    /// ⚠️ ACCEPTED MEANS ACKNOWLEDGED, NOT DURABLE. A write taken into the write back
    /// cache came back Good and moves this counter like any other - the trigger a
    /// scenario keys to bytesWritten is about what the device took, and a device
    /// withholding durability took it. ADR-56 writes that reading down.
    ///
    /// One method for the two places a write can be served from, so that the rule
    /// cannot drift between them. The cost on a device with no schedule is one
    /// comparison of the running total against a field holding MaxValue, which is what
    /// keeps this affordable on a path that runs tens of thousands of times per copied
    /// file (architecture 15b).
    /// </remarks>
    private void CountAcceptedWrite(byte operation, SCSIStatusCodeName served, byte[]? data)
    {
        if (served == SCSIStatusCodeName.Good && ScsiAnswers.IsWrite(operation) && data is not null)
        {
            long written = Interlocked.Add(ref _mediumBytesWritten, data.Length);
            AdvanceSchedule(written);
        }
    }

    /// <summary>Whether a failure from the inner target should become a refusal.</summary>
    /// <remarks>
    /// Named rather than written inline so that the decision has somewhere to be read,
    /// and so that a mutation can express turning it off - a filter written into the
    /// catch clause could only be mutated into something the compiler rejects.
    ///
    /// The two left out are the ones where continuing is not a choice anybody has: the
    /// process is already past saving, and answering a SCSI command on the way down
    /// would be pretending otherwise.
    /// </remarks>
    private static bool WorthRefusingRatherThanDyingOn(Exception failure) =>
        failure is not OutOfMemoryException and not StackOverflowException;
}
