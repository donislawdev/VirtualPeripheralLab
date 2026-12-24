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
/// file. No logging, no allocation beyond the answer itself, and no lock on a command
/// that crosses no threshold - the one lock there is belongs to FaultSwitchboard and is
/// taken once per scheduled switch (ADR-58).
/// </remarks>
internal sealed class VplScsiTarget : SCSITarget
{
    private readonly VirtualSCSITarget _inner;
    private readonly VirtualDisk _disk;
    private readonly DeviceProperties _properties;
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

        // Commands come to these two by a call, from the thread of the target in front of them. A thread of their
        // own would do nothing but keep the device in memory after the run.
        DeviceServer.EndCommands(_inner);
        DeviceServer.EndCommands(this);
        _properties = properties;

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
        AdvertisesWriteCache = properties.AdvertisesWriteCache;

        _switchboard = new FaultSwitchboard(
            ArmUnderSwitchboard, Presence.Leave, () => MediumBytesWritten, ReadCounters);
    }

    /// <summary>Whether the device is there. What answers in its place when it is not is <see cref="PullableTarget"/>'s.</summary>
    internal DevicePresence Presence { get; } = new();

    /// <summary>Every counter a step's effect can rest on, read in one place.</summary>
    /// <remarks>
    /// Called by the switchboard under its lock, once per switch and once when the evidence
    /// closes - never per command (ADR-59). The write cache's two numbers take that cache's own
    /// lock, which is the order arming already takes the two in.
    /// </remarks>
    private FaultCounters ReadCounters() => new(
        ServedOperations,
        RefusedOperations,
        AlteredBytes,
        DelayedOperations,
        UnflushedBytes,
        FlushedBytes,
        FlushRequests,
        FrequencyCandidates,
        FrequencyStrikes);

    private bool Removable { get; }

    /// <summary>Whether MODE SENSE answers carry the write cache enable bit.</summary>
    /// <remarks>
    /// From the plan, like removability, and for the same reason: Windows reads it once
    /// at login. The record on DeviceProperties carries the measurement that made it a
    /// property of the device rather than of the fault.
    /// </remarks>
    private bool AdvertisesWriteCache { get; }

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
            e.Data.VendorIdentification = _properties.Vendor;
            e.Data.ProductIdentification = _properties.Product;
            e.Data.ProductRevisionLevel = _properties.Revision;
        };
    }

    /// <summary>The fault this device is currently behaving as, and everything it needs.</summary>
    /// <remarks>
    /// 🔴 ONE OBJECT, PUBLISHED IN ONE WRITE AND READ ONCE PER COMMAND - ADR-58 (R01c). The
    /// kind, the delay, the frequency, the draw key and the operation index used to be five
    /// fields written one after another, held together by an ordering the comments had to
    /// defend. A command served while a switch happened elsewhere could still read the old
    /// kind beside the new frequency, and spend an index of the new step on an operation of
    /// the old one. Now a command takes one reference and every value it reads belongs to
    /// the same step. The allocation is paid once per switch, never per command.
    ///
    /// ⚠️ A COMMAND IS JUDGED BY THE FAULT ARMED WHEN IT ARRIVED. One held back by latency is
    /// served under that fault even if a switch happens while it sleeps - the same answer
    /// the measurement of 2026-09-07 gave for lifting a fault mid operation, now stated for
    /// every switch rather than only the last one.
    ///
    /// Written only by ArmUnderSwitchboard, which only FaultSwitchboard calls, under its lock.
    /// </remarks>
    private ArmedFault _armed = new(FaultKind.None, delayMs: 0, oneIn: 1, drawKey: 0UL);

    /// <summary>What one armed step asks of every command, frozen at the moment of arming.</summary>
    private sealed class ArmedFault(FaultKind kind, int delayMs, int oneIn, ulong drawKey)
    {
        public readonly FaultKind Kind = kind;

        /// <summary>How long each data operation is held back, in milliseconds.</summary>
        public readonly int DelayMs = delayMs;

        /// <summary>How often the fault strikes, as one in this many.</summary>
        /// <remarks>
        /// One means every operation, which is both the default and what an armed fault with
        /// no modifier carries - so a device that never saw a scenario behaves as it always
        /// did, at the cost of one comparison.
        /// </remarks>
        public readonly int OneIn = oneIn;

        /// <summary>The step's half of a draw, mixed by the core from the seed.</summary>
        /// <remarks>
        /// ⚠️ A NUMBER THIS CLASS CANNOT INTERPRET, and that is deliberate rather than
        /// incidental: the seed and the step number stay in the core, which is what keeps
        /// ADR-48's claim true for the draws as well as for the thresholds.
        /// </remarks>
        public readonly ulong DrawKey = drawKey;

        /// <summary>Which operation of this step this is, counted from zero.</summary>
        /// <remarks>
        /// 🔴 PER STEP, AND NOW IT CANNOT BE ANYTHING ELSE. Format section 9b makes a draw a
        /// function of the step and the index within it, so an index carried across a switch
        /// would make one step's results depend on how much traffic the step before it
        /// happened to see. The index lives in the step's own object, so a new step starts
        /// at zero by construction rather than by a reset somebody has to remember.
        ///
        /// ⚠️ IT COUNTS CANDIDATES, NOT COMMANDS. Only operations the fault could strike
        /// reach it, so the mode sense and inquiry traffic Windows generates cannot shift the
        /// draw. The glossary entry for operationIndex says the same thing from the other end.
        /// </remarks>
        public long OperationIndex;
    }

    /// <summary>How many operations a frequency modifier judged, and how many it let through.</summary>
    /// <remarks>
    /// 🔴 THE PAIR IS THE ONLY EVIDENCE A MODIFIER LEAVES, and neither number is readable
    /// without the other. "Twelve refused" says a fault fired. "Twelve of the sixty one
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

    /// <summary>The schedule's progress on this device, and the only thing that switches it.</summary>
    /// <remarks>
    /// 🔴 EVERY SWITCH GOES THROUGH IT - ADR-58. A write past a threshold, a deferred call
    /// coming back, a schedule being loaded and the device being put down all take its one
    /// lock, and it calls back into ArmUnderSwitchboard while holding it. A write that
    /// crosses nothing pays one comparison and never sees the lock.
    /// </remarks>
    private readonly FaultSwitchboard _switchboard;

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
    public IReadOnlyList<long> FiredAtBytes => _switchboard.ReadFiredAtBytes();

    /// <summary>Whether every scheduled switch has happened.</summary>
    public bool ScheduleIsExhausted => _switchboard.IsExhausted;

    /// <summary>Whether a switch is waiting for somebody to make its system call.</summary>
    public bool DeferredArmingIsDue => _switchboard.DeferredArmingIsDue;

    /// <summary>The fault a waiting switch will become, or None when none waits.</summary>
    /// <remarks>
    /// 🔴 ASKED RATHER THAN ASSUMED, BECAUSE ONE FAULT DEFERS TODAY AND THAT WILL CHANGE.
    /// The thread that finishes these switches knows how to make exactly one system call.
    /// A second deferring fault added to FaultBehaviour without a branch there would
    /// silently get write-protect's call made on its behalf, and the run would report a
    /// fault it never armed - the delayed fuse this project has already named twice. So
    /// the kind travels out and is checked, instead of being taken for granted.
    /// </remarks>
    public FaultKind PendingDeferredFault => _switchboard.PendingDeferredFault;

    /// <summary>The whole entry a waiting switch will become, parameters included, or null.</summary>
    public FaultScheduleEntry? PendingDeferredEntry => _switchboard.PendingDeferredEntry;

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
        _switchboard.ArmDirectly(new FaultScheduleEntry(0, fault, parameters));

    /// <summary>Makes this device behave as one entry of a schedule describes.</summary>
    /// <remarks>
    /// 🔴 THE ONLY WAY A FREQUENCY EVER REACHES THIS DEVICE, and the two argument form
    /// above is not a shortcut to it but a different statement: "this fault, on every
    /// operation". Both leave the device in a coherent state, which is what makes the
    /// pair safe - the short form RESETS the frequency rather than leaving the previous
    /// one behind, so no call site can inherit a modifier it did not ask for.
    ///
    /// Both go through the switchboard's lock, like every scheduled switch, so even a
    /// fault armed by hand has one owner (ADR-58).
    /// </remarks>
    public bool Arm(FaultScheduleEntry entry) => _switchboard.ArmDirectly(entry);

    /// <summary>Makes this device behave as one entry describes. Called only by the switchboard.</summary>
    /// <remarks>
    /// 🔴 RUNS UNDER THE SWITCHBOARD'S LOCK AND NOWHERE ELSE, which is what lets it read the
    /// fault being replaced without a race: no other switch can happen while it runs.
    /// </remarks>
    private bool ArmUnderSwitchboard(FaultScheduleEntry entry)
    {
        FaultKind fault = entry.Kind;
        bool altersContent = FaultBehaviour.AltersContentOnRead(fault);

        if (altersContent && _corruptionRange is null)
        {
            return false;
        }

        // 🔴 SET ON EVERY ARMING, not only when a content fault arrives. The port
        // promises that a second fault REPLACES the first, and a branch that only
        // switched corruption ON would leave it running under write-error - a device
        // returning altered bytes while the run reports a fault that says nothing about
        // content. A schedule of several steps reaches this on every switch.
        _disk.SetCorruption(altersContent ? _corruptionRange : null);

        // 🔴 THE END OF A WITHHOLDING PERIOD LOSES WHAT IS STILL HELD, on every switch out of
        // that fault - to another fault, to None, or to the same fault again, because two
        // steps are two periods. Nothing of it reaches the medium.
        //
        // ⚠️ WHEN IT STOPS ANSWERING READS DEPENDS ON WHAT COMES NEXT. Another step puts the
        // device in another state, so the medium shows at once. None ends the run's faults
        // with the device still attached, and a device shows what it was given until it goes
        // away - the check after reconnecting says when that is (ADR-56, ADR-75).
        //
        // Switching INTO the fault comes after, with the cache already allocated: the
        // executor prepared it when the schedule was accepted, and BeginWithholding
        // refuses to run without one rather than letting the first write fault on a
        // library thread.
        if (FaultBehaviour.WithholdsDurability(_armed.Kind))
        {
            _disk.EndWithholding();

            if (fault != FaultKind.None)
            {
                _disk.LoseWhatWasGivenUp();
            }
        }

        if (FaultBehaviour.WithholdsDurability(fault))
        {
            _disk.BeginWithholding();
        }

        // 🔴 EVERYTHING THE HOT PATH READS LANDS IN ONE WRITE, LAST. A fault that takes no
        // delay carries zero rather than the previous one - same argument as the corruption
        // line above, and the same failure if skipped: a device still waiting under a fault
        // whose report says nothing about waiting. The operation index starts at zero inside
        // the new object, so no step inherits the coordinates of the one before it.
        int delayMs = FaultBehaviour.DelaysOperations(fault) ? entry.Parameters.DelayMs : 0;
        Volatile.Write(ref _armed, new ArmedFault(fault, delayMs, entry.Frequency.OneIn, entry.DrawKey));

        return true;
    }

    /// <summary>
    /// Whether the active fault strikes this operation, counting it either way.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY CANDIDATE IS COUNTED BEFORE THE ANSWER IS DECIDED, and that ordering is
    /// the evidence rather than bookkeeping. A run under one in five has to be able to
    /// say "it struck twelve of the sixty one it could have". Counting only the strikes
    /// would leave a reader unable to tell a modifier that worked from a fault that
    /// barely fired.
    ///
    /// ⚠️ THE COMMON CASE PAYS ONE COMPARISON. A device with no modifier carries OneIn at
    /// one, so this returns before mixing anything - which matters on a path that runs
    /// tens of thousands of times while one file is copied (architecture 15b).
    ///
    /// The index is taken with an interlocked increment. The library serves a target's
    /// commands on one thread (ADR-58), so this is a guard rather than a necessity today -
    /// and a cheap one against a library version that changes that. The SET of indices is
    /// deterministic, their assignment to particular commands follows the order commands
    /// arrive in, which Windows decides - the honest limit of this promise, ADR-55.
    /// </remarks>
    private bool StrikesThisOperation(ArmedFault armed)
    {
        int oneIn = armed.OneIn;

        if (oneIn <= 1)
        {
            return true;
        }

        Interlocked.Increment(ref _frequencyCandidates);
        long index = Interlocked.Increment(ref armed.OperationIndex) - 1;

        if (!CoordinateDraw.Hits(armed.DrawKey, index, new FaultFrequency(oneIn)))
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
    /// 🔴 UNDER THE SWITCHBOARD'S LOCK, AND UNTIL W13 IT WAS NOT. Silencing the schedule was
    /// two plain writes, so a switch on the library's thread that had already taken its
    /// entry armed it AFTER the clearing - a device left faulty by the very call that put
    /// it down (ADR-58). Now a switch either finished before this and is cleared by it, or
    /// arrives after and finds the schedule stopped.
    ///
    /// ⚠️ IT DOES NOT UNDO WHAT ALREADY HAPPENED. FiredAtBytes keeps its record, because
    /// the run reads that as evidence after the device is released and the truth about
    /// what fired does not change when the device goes away.
    /// </remarks>
    public void Disarm() => _switchboard.Stop();

    /// <summary>Stops the schedule and returns everything it recorded, in one moment - ADR-59.</summary>
    /// <remarks>
    /// The same stop Disarm makes, made earlier and with a copy of the record taken under the
    /// same lock. Teardown's Disarm then finds the schedule already stopped.
    /// </remarks>
    internal SwitchboardRecord CloseSchedule() => _switchboard.Close();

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
    /// Every entry is checked against CanCarry first, so the schedule is refused whole or
    /// not at all - a switch that could not arm would otherwise surface on the hot path,
    /// with the application already writing. What happens to entries already due when the
    /// schedule arrives is the switchboard's to say.
    /// </remarks>
    /// <returns><c>false</c> when some entry names a fault this device cannot carry.</returns>
    public bool LoadSchedule(FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        if (!schedule.Entries.All(entry => CanCarry(entry.Kind)))
        {
            return false;
        }

        _switchboard.Load(schedule);
        return true;
    }

    /// <summary>Waits until a deferred switch is due, or until the device goes away.</summary>
    /// <remarks>
    /// A poll would have answered the same question later and less exactly - ADR-48
    /// measured what polling costs. The wait itself is the switchboard's.
    /// </remarks>
    /// <returns><c>false</c> when the wait ended because the device is on its way out.</returns>
    public bool WaitForDeferredArming() => _switchboard.WaitForDeferredArming();

    /// <summary>Finishes a deferred switch once its system call has come back.</summary>
    /// <param name="armed">Whether the system call succeeded and was read back.</param>
    public void CompleteDeferredArming(bool armed) => _switchboard.CompleteDeferredArming(armed);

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

        // One read for the whole command, so every question below is asked of the same
        // step - ADR-58. The reasons are on the field.
        ArmedFault armed = Volatile.Read(ref _armed);

        HoldBackASlowOperation(operation, armed);

        // Each of these answers the command or says it is not its own, and the first answer wins.
        // The order is part of the behaviour: a fault speaks before the healthy device does.
        return RefuseTheWrite(commandBytes, data, armed, out response)
            ?? AnswerModeSense(commandBytes, lun, data, armed, out response)
            ?? HonourDurability(commandBytes, lun, data, armed, out response)
            ?? AnswerIdentity(commandBytes, out response)
            ?? ServeAndCount(commandBytes, lun, data, out response);
    }

    /// <summary>Waits before a data operation is served, while the device is slow.</summary>
    private void HoldBackASlowOperation(byte operation, ArmedFault armed)
    {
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
        if (FaultBehaviour.DelaysOperations(armed.Kind)
            && ScsiAnswers.IsDataOperation(operation)
            && StrikesThisOperation(armed))
        {
            int delayMs = armed.DelayMs;
            if (delayMs > 0)
            {
                Thread.Sleep(delayMs);

                // Counted AFTER the wait, so an operation still sleeping is not yet
                // claimed as delayed. A run reading the counter while one is in flight
                // gets the number it can prove.
                Interlocked.Increment(ref _delayedOperations);
            }
        }
    }

    /// <summary>Refuses a write while the active fault refuses writes, or null when it does not.</summary>
    private SCSIStatusCodeName? RefuseTheWrite(byte[] commandBytes, byte[] data, ArmedFault armed, out byte[] response)
    {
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
        // COST STORY. A device with no fault never reaches it. A device with a fault but
        // no modifier returns from it on one comparison. Only a write under a fault that
        // was asked to strike one in N pays for a mix. Putting it first would charge
        // every command on every device for a feature almost none of them use.
        //
        // ⚠️ AND IT MUST NOT BE DRAWN FOR OPERATIONS THE FAULT WOULD NOT TOUCH ANYWAY.
        // Reads reaching this line are already excluded by IsWrite, so the index counts
        // candidates rather than commands - which is what makes "one write in five" mean
        // one WRITE and not one command of any kind. The glossary entry for
        // operationIndex is the same sentence from the other side.
        if (FaultBehaviour.RefusesWrites(armed.Kind)
            && ScsiAnswers.IsWrite(commandBytes[0])
            && StrikesThisOperation(armed))
        {
            Interlocked.Increment(ref _refusedOperations);

            // The only moment the bytes and the refusal are in one place, so the medium is compared here.
            _disk.NoteRefusedWrite(ScsiAnswers.WriteAddress(commandBytes), data);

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
            response = FaultBehaviour.ReportsMediumProtected(armed.Kind)
                ? SenseDataParameter.GetDataProtectSenseData().GetBytes()
                : SenseDataParameter.GetMediumErrorWriteFaultSenseData().GetBytes();

            return SCSIStatusCodeName.CheckCondition;
        }

        response = [];
        return null;
    }

    /// <summary>Answers MODE SENSE when this device has something of its own to say in it, or null when it does not.</summary>
    private SCSIStatusCodeName? AnswerModeSense(
        byte[] commandBytes, LUNStructure lun, byte[] data, ArmedFault armed, out byte[] response)
    {
        byte operation = commandBytes[0];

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
        // one byte further along. ⚠️ THE LIBRARY DOES NOT ANSWER THE TEN BYTE FORM AT ALL -
        // measured 2026-10-28, a well formed one comes back as a check condition - so the
        // patch never meets a Good answer for it today. It stays for a library that does.
        //
        // 🔴 TWO REASONS TO EDIT A MODE SENSE ANSWER SINCE 2026-09-22, and they are
        // asked together so the library composes the answer once. The write cache bit
        // is a property of the DEVICE, set at login and never re-read, so it is patched
        // whenever the plan says so and not only while a fault is armed - a bit that
        // appeared at arming would be a bit nobody read (DeviceProperties says why).
        bool reportsProtected = FaultBehaviour.ReportsMediumProtected(armed.Kind);

        if ((reportsProtected || AdvertisesWriteCache) && ScsiAnswers.IsModeSense(operation))
        {
            SCSIStatusCodeName answered = InnerOrRefusal(commandBytes, lun, data, out response);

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

        response = [];
        return null;
    }

    /// <summary>Makes withheld writes durable when the initiator asks for it, or null when it did not ask.</summary>
    private SCSIStatusCodeName? HonourDurability(
        byte[] commandBytes, LUNStructure lun, byte[] data, ArmedFault armed, out byte[] response)
    {
        byte operation = commandBytes[0];

        // 🔴 THE MEDIUM HONOURING A REQUEST, which no other branch on this path does. A
        // flush request while writes are being withheld commits the cache to the medium
        // and is counted. With exFAT Windows sends one exactly when an application asks for
        // a flush, with NTFS at least one more on its own - measured 2026-12-22, ADR-71.
        // The library would answer Good without doing anything, which is the
        // "swallow" of the 2026-08-17 probe and precisely not this fault.
        //
        // A write carrying the force unit access bit is the per write form of the same
        // request. It is served through the cache and the cache is then committed, so
        // the bytes the initiator asked to be durable are durable when the answer goes
        // back - never observed on this device, honoured anyway, because a device that
        // cached such a write would be lying about the one thing the bit guarantees.
        // The commit takes the rest of the cache with it, as a real device may.
        if (FaultBehaviour.WithholdsDurability(armed.Kind))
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
                SCSIStatusCodeName written = InnerOrRefusal(commandBytes, lun, data, out response);

                if (written == SCSIStatusCodeName.Good)
                {
                    _disk.CommitWriteBackCache();
                }

                CountAcceptedWrite(operation, written, data);
                return written;
            }
        }

        response = [];
        return null;
    }

    /// <summary>Answers who this device is and how large it is, or null when the command asks something else.</summary>
    private SCSIStatusCodeName? AnswerIdentity(byte[] commandBytes, out byte[] response)
    {
        byte operation = commandBytes[0];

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

        response = [];
        return null;
    }

    /// <summary>Serves everything else through the library, and counts the write when it was one.</summary>
    private SCSIStatusCodeName ServeAndCount(byte[] commandBytes, LUNStructure lun, byte[] data, out byte[] response)
    {
        SCSIStatusCodeName served = InnerOrRefusal(commandBytes, lun, data, out response);

        CountAcceptedWrite(commandBytes[0], served, data);
        return served;
    }

    /// <summary>Hands a command to the inner target, turning anything it throws into a refusal.</summary>
    /// <remarks>
    /// 🔴 THE LIBRARY DOES NOT CHECK THE LENGTH EITHER, AND THAT IS MEASURED RATHER THAN
    /// FEARED. On 2026-09-03 a command block carrying only the INQUIRY opcode reached
    /// SCSI.InquiryCommand's constructor and came back as an IndexOutOfRangeException.
    /// Guarding only the bytes THIS class reads would have left the process exactly as easy
    /// to end - the refusal would simply have moved one frame deeper.
    ///
    /// 🔴 ONE METHOD FOR EVERY CALL INTO THE LIBRARY, AND HAVING THREE CALLS WAS THE DEFECT -
    /// K01, measured 2026-10-28 against the library itself. The guard stood around the last
    /// of them only. MODE SENSE(6) cut to one to five bytes and a WRITE carrying the force
    /// unit access bit cut short both throw the same IndexOutOfRangeException, and both went
    /// to the library unguarded: the first on EVERY device whose plan advertises a write
    /// cache, the second under unflushed-write-cache. A call added here later goes through
    /// this method or it reopens the same hole.
    ///
    /// ⚠️ CATCHING BROADLY HERE IS DELIBERATE AND IS NOT A HABIT TO COPY. This runs on the
    /// library's own threads, where an escaping exception ends the process instead of the
    /// request, and the bytes reaching it come from any process on the machine. A refusal is
    /// an answer, and a dead process is somebody's test run lost. Everywhere else in this
    /// product a narrow catch is the rule.
    /// </remarks>
    private SCSIStatusCodeName InnerOrRefusal(
        byte[] commandBytes, LUNStructure lun, byte[] data, out byte[] response)
    {
        try
        {
            return _inner.ExecuteCommand(commandBytes, lun, data, out response);
        }
        catch (Exception failure) when (WorthRefusingRatherThanDyingOn(failure))
        {
            response = [];
            return SCSIStatusCodeName.CheckCondition;
        }
    }

    /// <summary>Moves the byte counter for a write the device accepted, and the schedule with it.</summary>
    /// <remarks>
    /// 🔴 COUNTED AFTER THE MEDIUM TOOK THE BYTES, AND ONLY THEN - ADR-47. A write that
    /// came back anything but Good did not write, so counting it would let a threshold
    /// be reached by operations the device refused. The refusing branches return long
    /// before this is reached, so they are already excluded. This guards the ones the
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
            _switchboard.Advance(written);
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
