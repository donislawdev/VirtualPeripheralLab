using System.Diagnostics;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// How far one device has got through its fault schedule, and the only thing that switches it.
/// </summary>
/// <remarks>
/// 🔴 ONE OWNER FOR EVERY SWITCH - ADR-58. Four things move a schedule: a write crossing a
/// threshold on the library's thread, a deferred system call coming back on its own thread,
/// and the schedule being loaded and the device being put down, both on the run's thread.
/// Until W13 they wrote the entry index and the threshold as two separate steps with no
/// lock, so one thread could take the next entry against a threshold that was already stale
/// and arm it early, and the thread it overtook could come back and overwrite it with the
/// older entry. Teardown could lose to a switch already under way and leave a fault armed
/// after it. Here every one of them takes the same lock, so the index, the threshold and the
/// armed fault change together or not at all.
///
/// ⚠️ THE LOCK IS TAKEN ONLY ONCE A THRESHOLD HAS BEEN CROSSED. An ordinary write compares its
/// running total with NextThreshold and leaves, exactly as it did before, which is what
/// architecture 15b asks of a path that runs tens of thousands of times per copied file: no
/// lock held longer than it has to be, and here none held at all. The library serves a
/// target's commands on ONE thread - read from the ISCSI 1.5.6 code, ADR-58 - so the hot
/// path's only rivals for this lock are the run's thread and the deferred arming thread, each
/// holding it for a few field writes a handful of times per run.
///
/// 🔴 A TYPE OF ITS OWN SO THAT AN INTERLEAVING CAN BE TESTED WITHOUT A DEVICE. Arming arrives
/// as a callback from the target, so a test can block inside it and put a second thread
/// exactly where the audit's interleaving needs one, with no hook in the product that exists
/// only for tests. The pattern DeferredArmingLoop set in W11.
///
/// It decides nothing. The core froze the schedule into data before the device existed
/// (ADR-48). This compares a counter with a number and hands the target the entry the number
/// belongs to.
/// </remarks>
internal sealed class FaultSwitchboard
{
    private readonly Func<FaultScheduleEntry, bool> _arm;
    private readonly Action _takeTheDeviceAway;
    private readonly Func<long> _bytesWritten;
    private readonly Func<FaultCounters> _counters;
    private readonly Lock _gate = new();

    /// <summary>Raised when a switch is due that the hot path may not finish itself.</summary>
    /// <remarks>
    /// 🔴 NEVER DISPOSED, AND THAT IS THE SAFE DIRECTION RATHER THAN AN OVERSIGHT. The thread
    /// finishing a deferred switch and the teardown that stops it both signal this on their
    /// way out, so tearing it down to be tidy turns a release into an ObjectDisposedException
    /// on a thread where nothing catches. One event per device, for the life of a run that
    /// holds exactly one.
    /// </remarks>
    private readonly ManualResetEventSlim _deferredDue = new(false);

    /// <summary>The switches to perform, written once per load and read under the lock.</summary>
    /// <remarks>
    /// 🔴 DATA HANDED DOWN BY THE CORE, NEVER A DECISION MADE HERE - ADR-48. The index only ever
    /// moves forward, which is why FaultSchedule refuses thresholds that do not strictly
    /// increase and anything after a fault that ends the schedule.
    /// </remarks>
    private FaultScheduleEntry[] _entries = [];

    private long[] _firedAtBytes = [];

    /// <summary>The device's counters at the moment of each switch, one per entry.</summary>
    /// <remarks>
    /// 🔴 RECORDED BESIDE _firedAtBytes AND FOR THE SAME REASON - ADR-59. A step's effect is the
    /// difference between its own switch and the next one, and the moment of a switch exists only
    /// here, under this lock. One snapshot per step, never one per command: the hot path pays
    /// nothing it did not pay before.
    /// </remarks>
    private FaultCounters[] _countersAtSwitch = [];

    /// <summary>The performance counter at the moment of each switch, -1 where none happened.</summary>
    /// <remarks>
    /// 🔴 THE SAME MOMENT AS _firedAtBytes, ON THE RUN'S ONE CLOCK - ADR-62, A3. A byte count says
    /// where in the application's writing a step began, which is what makes a run repeatable (D24).
    /// This says when, so that the monitor's events can be placed before or after it. Read under the
    /// lock, once per switch, never on the path of a write that crosses nothing.
    /// </remarks>
    private long[] _firedAtTicks = [];

    private int _nextEntry;

    /// <summary>The byte count at which the next switch happens.</summary>
    /// <remarks>
    /// 🔴 A CACHED COPY OF _entries[_nextEntry].ThresholdBytes, AND IT EXISTS FOR THE HOT PATH
    /// ALONE. Every accepted write has to ask "is it time yet", which on a device with nothing
    /// left to do must cost one comparison against a field already in cache - not a lock, an
    /// array bounds check and an indexed load. MaxValue means "never again", so an exhausted,
    /// paused or empty schedule takes the same single compare.
    ///
    /// ⚠️ WRITTEN ONLY UNDER THE LOCK, READ WITHOUT IT. A reader that sees a stale value either
    /// enters the lock for nothing and finds the switch already made, or misses a threshold
    /// for one command and meets it on the next one - which is the overshoot floor ADR-48
    /// already accepts, not a new one.
    /// </remarks>
    private long _nextThreshold = long.MaxValue;

    /// <summary>The entry waiting for a system call to be made for it, or -1.</summary>
    private int _deferredEntry = -1;

    /// <summary>When the device went away on the waiting entry's account, or null when that entry does not take it away.</summary>
    private long? _goneAtTicks;

    /// <summary>Set once the device is on its way out, so nothing switches after it.</summary>
    private volatile bool _stopped;

    /// <param name="arm">
    /// Makes the device behave as one entry. Called under the lock, and only from here.
    /// </param>
    /// <param name="takeTheDeviceAway">
    /// Makes the device absent. Called under the lock, on the write that crossed the threshold.
    /// </param>
    /// <param name="bytesWritten">The medium's accepted byte count, read at the moment of effect.</param>
    /// <param name="counters">The device's cumulative counters, read at the moment of effect.</param>
    public FaultSwitchboard(
        Func<FaultScheduleEntry, bool> arm,
        Action takeTheDeviceAway,
        Func<long> bytesWritten,
        Func<FaultCounters> counters)
    {
        ArgumentNullException.ThrowIfNull(arm);
        ArgumentNullException.ThrowIfNull(takeTheDeviceAway);
        ArgumentNullException.ThrowIfNull(bytesWritten);
        ArgumentNullException.ThrowIfNull(counters);

        _arm = arm;
        _takeTheDeviceAway = takeTheDeviceAway;
        _bytesWritten = bytesWritten;
        _counters = counters;
    }

    /// <summary>The byte count at which the next switch happens. MaxValue means never again.</summary>
    public long NextThreshold => Volatile.Read(ref _nextThreshold);

    /// <summary>
    /// The byte count at which each switch actually happened, or -1 if it has not happened yet.
    /// </summary>
    /// <remarks>
    /// 🔴 A COPY, NEVER THE WORKING ARRAY - R09. Handing out the array itself let a reader count
    /// the switches in one moment and print them in another, with a switch landing in between.
    /// Read a few times per run, so the allocation costs nothing that matters.
    /// </remarks>
    public IReadOnlyList<long> ReadFiredAtBytes() => [.. Volatile.Read(ref _firedAtBytes)];

    /// <summary>Whether every switch has happened.</summary>
    public bool IsExhausted => Volatile.Read(ref _nextEntry) >= Volatile.Read(ref _entries).Length;

    /// <summary>Whether a switch is waiting for somebody to make its system call.</summary>
    public bool DeferredArmingIsDue => Volatile.Read(ref _deferredEntry) >= 0;

    /// <summary>The fault a waiting switch will become, or None when none waits.</summary>
    public FaultKind PendingDeferredFault => PendingDeferredEntry?.Kind ?? FaultKind.None;

    /// <summary>The whole entry a waiting switch will become, or null when none waits.</summary>
    /// <remarks>
    /// The kind alone was enough while the only deferred fault took no parameters. no-space
    /// takes freeBytes, and the system call it owes cannot be made without it (ADR-65).
    /// </remarks>
    public FaultScheduleEntry? PendingDeferredEntry
    {
        get
        {
            lock (_gate)
            {
                return _deferredEntry >= 0 ? _entries[_deferredEntry] : null;
            }
        }
    }

    /// <summary>How many switches in a schedule will owe a system call of their own.</summary>
    /// <remarks>
    /// 🔴 COUNTED FROM THE DATA, NEVER FROM THE LIVE INDEX - R01b, ADR-58. The executor used to
    /// ask "is a switch due" and then "is one still ahead", two reads of a state the library's
    /// thread moves in between. A write crossing the threshold between the two made the first
    /// answer false because it came too early and the second false because the index had
    /// already passed the entry - no thread was started, and write-protect waited for nobody,
    /// in silence. A count of the schedule cannot move, so there is nothing to race.
    /// </remarks>
    public static int DeferredSwitchesIn(FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        return schedule.Entries.Count(entry => FaultBehaviour.NeedsDeferredArming(entry.Kind));
    }

    /// <summary>Takes a schedule and applies every switch the counter has already reached.</summary>
    /// <remarks>
    /// The entry at threshold zero, if there is one, is applied here rather than on the first
    /// write - a device meant to be faulty from the start must be faulty before the first
    /// operation. And not only that one: the run has already partitioned and formatted the
    /// medium, which moves this very counter (catalogue 3h.5), so a low threshold can be due
    /// the moment the schedule arrives.
    ///
    /// Everything a previous schedule left behind - a waiting entry, the stopped flag, a
    /// raised signal - is cleared, because this is the one place a second schedule could
    /// arrive and it would otherwise inherit the first one's ending.
    /// </remarks>
    public void Load(FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        lock (_gate)
        {
            FaultScheduleEntry[] entries = [.. schedule.Entries];
            long[] firedAtBytes = new long[entries.Length];
            Array.Fill(firedAtBytes, -1L);

            Volatile.Write(ref _entries, entries);
            Volatile.Write(ref _firedAtBytes, firedAtBytes);
            _countersAtSwitch = new FaultCounters[entries.Length];
            _firedAtTicks = new long[entries.Length];
            Array.Fill(_firedAtTicks, -1L);
            Volatile.Write(ref _nextEntry, 0);
            Volatile.Write(ref _deferredEntry, -1);
            _stopped = false;
            _deferredDue.Reset();
            Volatile.Write(ref _nextThreshold, entries.Length > 0 ? entries[0].ThresholdBytes : long.MaxValue);

            AdvanceUnderGate(_bytesWritten());
        }
    }

    /// <summary>Applies every switch the counter has now reached.</summary>
    /// <remarks>
    /// 🔴 THE COMPARISON IS THE WHOLE COST OF A WRITE THAT CROSSES NOTHING, and it stays
    /// outside the lock for that reason. Only a write past the threshold pays for the lock,
    /// once per step.
    /// </remarks>
    public void Advance(long written)
    {
        if (written < Volatile.Read(ref _nextThreshold))
        {
            return;
        }

        lock (_gate)
        {
            AdvanceUnderGate(written);
        }
    }

    /// <remarks>
    /// 🔴 A LOOP RATHER THAN ONE STEP, because a single command can carry enough bytes to cross
    /// two thresholds at once. Stopping after one would leave the device behaving as a step
    /// the scenario had already moved past, and the next switch would wait for a write that
    /// may never come.
    /// </remarks>
    private void AdvanceUnderGate(long written)
    {
        while (!_stopped && written >= _nextThreshold && _nextEntry < _entries.Length)
        {
            int next = _nextEntry;
            FaultScheduleEntry entry = _entries[next];
            Volatile.Write(ref _nextEntry, next + 1);

            if (FaultBehaviour.NeedsDeferredArming(entry.Kind))
            {
                // 🔴 THE SCHEDULE STOPS HERE UNTIL SOMEBODY ELSE FINISHES - ADR-51, and the pause
                // is the whole point rather than caution. The system call this switch owes
                // takes time - about 100 ms measured through the product, catalogue 3h.6 - and
                // a schedule running on through it would let a later entry arm first and be
                // overwritten when this one came back.
                //
                // ⚠️ IT COSTS NOTHING TO STAND STILL. MaxValue here is the same single write an
                // exhausted schedule already makes, so the hot path pays no instruction for the
                // pause, and the signal is paid once per switch rather than per command.
                //
                // Nothing is armed and no count is recorded: this entry has not fired yet, and
                // saying that it has is exactly what it must not do.
                //
                // 🔴 EXCEPT THAT A DEVICE TO BE PULLED OUT IS GONE FROM HERE ON - ADR-76. The write
                // that crossed the threshold is the last one taken, on a fast machine and on a slow
                // one. What waits is Windows noticing, and it is marked as waiting first, so nobody
                // can see the device gone with nothing waiting (FaultArming.WaitForTheRemoval).
                _goneAtTicks = null;
                Volatile.Write(ref _nextThreshold, long.MaxValue);
                Volatile.Write(ref _deferredEntry, next);

                if (FaultBehaviour.TakesTheDeviceAway(entry.Kind))
                {
                    _takeTheDeviceAway();
                    _goneAtTicks = Stopwatch.GetTimestamp();
                }

                _deferredDue.Set();
                return;
            }

            // Recorded one instruction before the switch, which for every fault armed on this
            // path is the moment it takes effect. ADR-51 puts the count at the moment of
            // EFFECT rather than of decision, and here the two are the same pair of writes.
            // The counters go with it, BEFORE the arming: everything up to here belongs to the
            // step this one replaces (ADR-59).
            Volatile.Write(ref _firedAtBytes[next], written);
            _countersAtSwitch[next] = _counters();
            _firedAtTicks[next] = Stopwatch.GetTimestamp();
            Volatile.Write(ref _nextThreshold, ThresholdAfter(next));

            // Arming cannot fail here: every entry was checked against CanCarry before the
            // schedule was accepted, which is the whole reason that check is separate.
            _arm(entry);
        }
    }

    /// <summary>Waits until a deferred switch is due, or until the device goes away.</summary>
    /// <remarks>
    /// 🔴 A BLOCKING WAIT ON A THREAD THAT IS NOT SERVING COMMANDS. That is the arrangement
    /// ADR-49 describes: the hot path may not block, so it raises a request and returns, and
    /// somebody with nothing else to do waits here instead.
    /// </remarks>
    /// <returns><c>false</c> when the wait ended because the device is on its way out.</returns>
    public bool WaitForDeferredArming()
    {
        _deferredDue.Wait();
        _deferredDue.Reset();

        // Both halves are asked, because the wait ends for two different reasons and only one
        // of them has work in it. Teardown signals the same event to be let go of.
        return !_stopped && Volatile.Read(ref _deferredEntry) >= 0;
    }

    /// <summary>Finishes a deferred switch once its system call has come back.</summary>
    /// <remarks>
    /// 🔴 THE COUNT IS READ HERE, NOT WHERE THE DECISION WAS TAKEN - ADR-51. Between the two the
    /// medium went on accepting bytes, and that difference is the only visible evidence of
    /// what the deferral cost.
    ///
    /// ⚠️ A FAILED CALL ARMS NOTHING AND STILL LETS THE SCHEDULE GO ON. ADR-49 settled the first
    /// half: half of write-protect under its full name is a different experiment whose result
    /// looks correct. The entries after this one asked for nothing that just failed.
    ///
    /// Finishing with nothing waiting is ignored, so a second completion - the deferred loop
    /// finishing a switch whose call threw - is harmless.
    /// </remarks>
    /// <param name="armed">Whether the system call succeeded and was read back.</param>
    public void CompleteDeferredArming(bool armed)
    {
        lock (_gate)
        {
            int waiting = _deferredEntry;

            if (waiting < 0)
            {
                return;
            }

            Volatile.Write(ref _deferredEntry, -1);

            // Teardown got here first. The device is being put down, so nothing may start
            // behaving as a fault now - and the schedule it would resume is already silenced.
            if (_stopped)
            {
                return;
            }

            // 🔴 CLEARED BEFORE THE THRESHOLD BELOW IS RESTORED, AND THAT ORDER IS THE WHOLE OF
            // IT. The only other thing that raises this event is a switch coming due, which
            // cannot happen until that threshold is back - so clearing here can never swallow a
            // request, while clearing afterwards could.
            _deferredDue.Reset();

            if (armed)
            {
                Volatile.Write(ref _firedAtBytes[waiting], _bytesWritten());
                _countersAtSwitch[waiting] = _counters();
                _firedAtTicks[waiting] = _goneAtTicks ?? Stopwatch.GetTimestamp();
                _arm(_entries[waiting]);
            }

            Volatile.Write(ref _nextThreshold, ThresholdAfter(waiting));

            // 🔴 ASKED AGAIN RATHER THAN LEFT TO THE NEXT WRITE. A threshold crossed while the
            // call was in flight would otherwise wait for a write that may never arrive. Since
            // ADR-58 write-protect ends the schedule, so after it this finds MaxValue and asks
            // nothing - it stays for a deferred fault that does not.
            AdvanceUnderGate(_bytesWritten());
        }
    }

    /// <summary>Arms one entry outside any schedule, under the same lock as every switch.</summary>
    /// <returns><c>false</c> when the device cannot carry the fault at all.</returns>
    public bool ArmDirectly(FaultScheduleEntry entry)
    {
        lock (_gate)
        {
            return _arm(entry);
        }
    }

    /// <summary>The entry whose moment has not come yet, or whose system call is still under way. Null when nothing waits.</summary>
    public FaultScheduleEntry? WaitingEntry
    {
        get
        {
            lock (_gate)
            {
                int waiting = _deferredEntry >= 0 ? _deferredEntry : _nextEntry;
                return waiting < _entries.Length ? _entries[waiting] : null;
            }
        }
    }

    /// <summary>Stops the schedule and leaves the fault that acts now as it is.</summary>
    /// <remarks>
    /// For a session, where a person may change their mind about a fault that still waits (ADR-78). A deferred
    /// switch whose system call is under way finds the schedule stopped and arms nothing, and what the call did is
    /// for the caller to take back, once the thread that makes it has ended.
    /// </remarks>
    public void CallOff()
    {
        lock (_gate)
        {
            SilenceUnderGate();
        }

        _deferredDue.Set();
    }

    /// <summary>Stops the schedule and the active fault together, for good.</summary>
    /// <remarks>
    /// 🔴 ONE LOCK FOR BOTH HALVES, OR THE RACE STAYS OPEN - ADR-51 and ADR-58. Silencing the
    /// schedule and clearing the fault as separate steps left two windows: a deferred switch
    /// that had already read "not stopped" arming after the clearing, and a hot path switch
    /// that had already taken its entry arming after it. Under the lock, any switch either
    /// finished before this - and is cleared by the line below - or arrives after and finds
    /// the schedule stopped.
    ///
    /// ⚠️ IT DOES NOT UNDO WHAT ALREADY HAPPENED. ReadFiredAtBytes keeps its record, because the run
    /// reads that as evidence after the device is released.
    /// </remarks>
    public void Stop()
    {
        lock (_gate)
        {
            StopUnderGate();
        }

        // Woken last, once there is nothing left for it to do. It reads the flag above and
        // leaves.
        _deferredDue.Set();
    }

    /// <summary>Stops the schedule and hands back everything it recorded, in one moment.</summary>
    /// <remarks>
    /// 🔴 THE EVIDENCE CLOSES HERE - ADR-59, R09. Stopping and copying under one lock means no
    /// switch can land between them: one that finished before is in the copy, one that arrives
    /// after finds the schedule stopped. The arrays handed back are copies, so nothing that
    /// happens to this device during teardown can change what the run reports.
    ///
    /// ⚠️ THE COUNTERS ARE READ AFTER THE STOP, NOT BEFORE IT. Stopping arms None, which ends an
    /// unflushed-write-cache period by dropping the cache - and the port counts held plus dropped,
    /// so that moves bytes inside the sum without changing it. Read the other way round, the
    /// snapshot would describe a device still behaving as its last step.
    ///
    /// Teardown stops the switchboard again later, and stopping twice changes nothing.
    /// </remarks>
    public SwitchboardRecord Close()
    {
        SwitchboardRecord record;

        lock (_gate)
        {
            StopUnderGate();
            record = new SwitchboardRecord(
                [.. _firedAtBytes], [.. _countersAtSwitch], _counters(), _bytesWritten(), [.. _firedAtTicks]);
        }

        _deferredDue.Set();
        return record;
    }

    private void StopUnderGate()
    {
        SilenceUnderGate();

        // Arm(None) is the port's own contract - a second fault replaces the first - used
        // for its identity rather than for a new mechanism.
        _arm(new FaultScheduleEntry(0, FaultKind.None, FaultParameters.None));
    }

    /// <summary>Nothing in the schedule can take effect any more. The fault that acts is not touched.</summary>
    private void SilenceUnderGate()
    {
        _stopped = true;
        Volatile.Write(ref _nextThreshold, long.MaxValue);
        Volatile.Write(ref _nextEntry, _entries.Length);
    }

    private long ThresholdAfter(int entry) =>
        entry + 1 < _entries.Length ? _entries[entry + 1].ThresholdBytes : long.MaxValue;
}

/// <summary>What a switchboard had recorded at the moment it was closed.</summary>
/// <param name="FiredAtBytes">A copy of the byte count at each switch, -1 where none happened.</param>
/// <param name="CountersAtSwitch">A copy of the counters at each switch, zero where none happened.</param>
/// <param name="Counters">The device's counters at the moment of closing.</param>
/// <param name="MediumBytesWritten">The medium's accepted byte count at that moment.</param>
/// <param name="FiredAtTicks">A copy of the performance counter at each switch, -1 where none happened.</param>
internal readonly record struct SwitchboardRecord(
    IReadOnlyList<long> FiredAtBytes,
    IReadOnlyList<FaultCounters> CountersAtSwitch,
    FaultCounters Counters,
    long MediumBytesWritten,
    IReadOnlyList<long> FiredAtTicks);
