using System.Runtime.Versioning;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Arms the faults of one device, and makes the system calls that some of them owe.</summary>
/// <remarks>
/// One per attempt to create a device. The schedule itself runs inside the target. Here is what the
/// target cannot do on its own path: ask Windows to hold the medium read only, fill the volume, and
/// make Windows notice that the device has gone.
/// </remarks>
/// <param name="drive">This run's disk at the moment of asking.</param>
/// <param name="ballast">What fills the volume for no-space.</param>
[SupportedOSPlatform("windows")]
internal sealed class FaultArming(Func<OurDrive> drive, VolumeBallast ballast)
{
    /// <summary>How long teardown waits for a system call still in flight, in ms.</summary>
    /// <remarks>
    /// Named rather than written as a number at the join, and generous rather than tight.
    /// The only measurement there is says the read only attribute landed 4612 ms into a
    /// write on the test machine (catalogue 3h.3), which is when it happened rather than
    /// how long the call took - so the honest budget is one that a slow storage service
    /// cannot exhaust. Expiring here prints a sentence about a broken machine.
    /// </remarks>
    private const int DeferredArmingShutdownMs = 30_000;

    /// <summary>How long the evidence waits for Windows to answer about a device that has gone.</summary>
    /// <remarks>Longer than <see cref="DiskRemoval"/> itself waits, so that running out means a call that hangs.</remarks>
    private static readonly TimeSpan RemovalPatience = TimeSpan.FromSeconds(15);

    /// <summary>The thread that makes the system calls a hot path may not make.</summary>
    /// <remarks>
    /// A thread of its own rather than the pool: it spends its whole life blocked on one
    /// wait, which is exactly what a pool thread must not be used for. Background, so that
    /// a call wedged in the storage service can never keep the process alive after the run
    /// has said everything it has to say.
    /// </remarks>
    private Thread? _deferredArming;

    /// <summary>What went wrong finishing a deferred switch, or null when nothing did.</summary>
    /// <remarks>
    /// 🔴 REPORTED AFTERWARDS BECAUSE IT HAPPENS AFTER THE ANSWER WAS GIVEN. ArmSchedule
    /// returns while the application is still to be launched. A switch keyed to a
    /// threshold fails, if it fails, in the middle of somebody else's run with nobody
    /// left to return a value to. Inviolable rule 1 does not stop applying because the
    /// moment is inconvenient, so the failure is kept and read back with the counters.
    ///
    /// Volatile: written on the thread above, read on the run's own.
    /// </remarks>
    private volatile string? _deferredArmingProblem;

    /// <summary>The answer behind <see cref="MediumReportedProtected"/>.</summary>
    /// <remarks>
    /// Volatile since P6c-2: a switch armed by a threshold sets this on the deferred
    /// arming thread, and the run reads it on its own before releasing the device.
    /// </remarks>
    private volatile bool _mediumReportedProtected;

    private volatile bool _askedToProtect;

    /// <summary>The answer behind <see cref="DeviceReportedGone"/>, volatile for the reason above.</summary>
    private volatile bool _deviceReportedGone;

    /// <summary>
    /// Whether Windows was ever asked to hold the medium read only, so it may do so still - also when the
    /// answer said no, or never came.
    /// </summary>
    public bool MediumMayBeProtected => _askedToProtect;

    /// <summary>What stopped a switch that owed a system call, or null when nothing did.</summary>
    public string? DeferredArmingProblem => _deferredArmingProblem;

    /// <summary>Whether the system, asked back, held the medium read only.</summary>
    /// <remarks>
    /// Read back from the system at arming time rather than asked for again here, and
    /// the reason is the same one that puts the other three counters behind properties:
    /// this is consulted after the device has been released, when there is nothing left
    /// to ask and every question answers as though the run had done nothing.
    /// </remarks>
    public bool MediumReportedProtected => _mediumReportedProtected;

    /// <summary>Whether the system, asked back, no longer showed this run's disk once abrupt-disconnect was due.</summary>
    public bool DeviceReportedGone => _deviceReportedGone;

    /// <summary>Arms every fault of the schedule, or says which reason stopped it.</summary>
    public InjectOutcome ArmSchedule(VplScsiTarget target, FaultSchedule schedule)
    {
        if (schedule.IsEmpty)
        {
            // A device with nothing scheduled is a legitimate request - the walking
            // skeleton has relied on it since E4 - and saying so beats arming None and
            // calling it success.
            return InjectOutcome.Success();
        }

        // 🔴 REFUSING WHAT WE CANNOT DELIVER IS THE POINT OF THIS BRANCH. The catalogue
        // names more faults than this adapter carries out. A fault silently ignored
        // would leave the run reporting "no fault injected" while looking exactly like
        // a run where the application simply never wrote anything - two very different
        // findings collapsed into one sentence.
        //
        // ⚠️ EVERY ENTRY, NOT THE FIRST. A schedule half checked would arm cleanly and
        // then meet an impossible entry mid-run, on the hot path, with the application
        // already writing and nobody left to tell.
        if (!schedule.Entries.All(entry => CanBeInjected(entry.Kind)))
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.FaultNotSupported);
        }

        // 🔴 THE CACHE IS ALLOCATED HERE, BEFORE THE DEVICE IS HANDED TO ANYBODY. It is a
        // shadow the size of the medium, and a device near the memory ceiling can fail
        // to get one - which has to be a sentence now, not a fault on a library thread
        // at the first threshold with the application already writing.
        if (schedule.Entries.Any(entry => FaultBehaviour.WithholdsDurability(entry.Kind))
            && !target.TryPrepareWriteBackCache())
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.WriteBackCacheNotAllocatable);
        }

        // 🔴 COUNTED FROM THE SCHEDULE, BEFORE ANYTHING CAN MOVE - R01b, ADR-58. This used to
        // ask the live target "is a switch due" and then "is one still ahead", and a write
        // landing between the two answers made both false: no thread was started and
        // write-protect waited for nobody, with nothing in the report. The schedule's own
        // count cannot change under us.
        int deferredOwed = FaultSwitchboard.DeferredSwitchesIn(schedule);

        // Arming reports back rather than being assumed to work. silent-corruption acts
        // on a range, and a device with no whole sector has none - arming it silently
        // would leave the run claiming a fault that could never fire.
        if (!target.LoadSchedule(schedule))
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.FaultHasNowhereToBite);
        }

        // 🔴 A SWITCH ALREADY DUE IS FINISHED HERE, ON THIS THREAD, so that the caller
        // still gets a verdict before anybody is handed the device. That is why the
        // synchronous path survives P6c-2 rather than everything moving to the thread
        // below: a fault that could not be armed at all has to be reportable now.
        //
        // ⚠️ "DUE AT LOAD" IS NOT ONLY THE start: true CASE, and assuming it was would be
        // the defect. This run has already partitioned and formatted the medium, and that
        // writing moves the very counter a threshold is measured against - 54 784 bytes
        // before the application wrote anything, measured 2026-09-07 (catalogue 3h.5). A
        // low threshold is therefore satisfied the moment the schedule is loaded.
        int deferredFinished = 0;

        if (target.Schedule.DeferredArmingIsDue)
        {
            InjectOutcome first = FinishDeferredArming(target);

            if (!first.Armed)
            {
                return first;
            }

            deferredFinished = 1;
        }

        // 🔴 THE THREAD EXISTS ONLY WHERE SOMETHING STILL OWES A SYSTEM CALL. A run whose
        // faults all arm on the target's own path starts nothing and waits on nothing. A
        // switch that comes due after the question above finds the thread already started
        // and its signal standing, so nothing that crosses a threshold now can be missed.
        if (deferredOwed > deferredFinished)
        {
            StartDeferredArming(target);
        }

        return InjectOutcome.Success();
    }

    /// <summary>The faults this adapter carries out.</summary>
    private static bool CanBeInjected(FaultKind kind) => kind is
        FaultKind.WriteError or FaultKind.SilentCorruption or FaultKind.WriteProtect
        or FaultKind.Latency or FaultKind.UnflushedWriteCache or FaultKind.NoSpace
        or FaultKind.AbruptDisconnect;

    private void StartDeferredArming(VplScsiTarget target)
    {
        _deferredArming = new Thread(() => RunDeferredArming(target))
        {
            IsBackground = true,
            Name = "vpl-deferred-arming",
        };

        _deferredArming.Start();
    }

    /// <summary>Waits until Windows has answered about a device that has gone. A device that is there is not waited for.</summary>
    /// <remarks>
    /// 🔴 THE ONE SYSTEM CALL THE EVIDENCE WAITS FOR - ADR-76. An application that ends on its first error
    /// ends in the same moment Windows takes the disk away, before this tool has asked whether it did.
    /// Without the wait, whether the step counts would depend on which of the two came first. With it no
    /// number moves: a device that is not there takes no bytes and counts nothing.
    /// </remarks>
    public static void WaitForTheRemoval(VplScsiTarget target)
    {
        if (target.Presence.IsGone)
        {
            _ = SpinWait.SpinUntil(() => target.Schedule.PendingDeferredFault != FaultKind.AbruptDisconnect, RemovalPatience);
        }
    }

    /// <summary>Takes every fault off a device that stays, so that Windows can write out what it still holds.</summary>
    /// <remarks>
    /// For the check after reconnecting. The schedule stopped with the evidence, and what is left is the
    /// read only state write-protect gave the disk, which the teardown would only take off later.
    /// </remarks>
    /// <returns>False when a fault may still be in force.</returns>
    public bool LetTheMediumTakeWrites(VplScsiTarget? target)
    {
        target?.Disarm();

        return WaitUntilStopped() && (!MediumMayBeProtected || WindowsStorage.SetDiskReadOnly(drive(), false));
    }

    /// <summary>Takes off the disk the read only state write-protect gave it, and remembers that it did.</summary>
    /// <remarks>
    /// For a session, where the device goes on after the fault. A run asks about the protection again once its
    /// evidence has closed, which is why <see cref="LetTheMediumTakeWrites"/> leaves the answer as it was.
    /// </remarks>
    /// <returns>False when the disk may still be read only.</returns>
    public bool TakeTheProtectionOff()
    {
        if (_askedToProtect && !WindowsStorage.SetDiskReadOnly(drive(), false))
        {
            return false;
        }

        _askedToProtect = false;
        _mediumReportedProtected = false;
        return true;
    }

    /// <summary>Forgets how the last schedule went, so that the next one speaks for itself alone.</summary>
    /// <remarks>Only once nothing of the last one can still be in flight.</remarks>
    public void ForgetTheLastSchedule()
    {
        _deferredArmingProblem = null;
        _deviceReportedGone = false;
    }

    /// <summary>Waits until no system call of a switch can still be in flight, or says that one is.</summary>
    /// <remarks>
    /// The target has to be disarmed first, which is what tells the thread to stop. This waits for it
    /// to have stopped.
    /// </remarks>
    /// <returns>False when the thread was still in a call after a generous wait.</returns>
    public bool WaitUntilStopped()
    {
        if (_deferredArming is not { } arming)
        {
            return true;
        }

        if (!arming.Join(DeferredArmingShutdownMs))
        {
            return false;
        }

        _deferredArming = null;
        return true;
    }

    /// <summary>Waits for switches that owe a system call, and makes it for them.</summary>
    /// <remarks>
    /// The target is passed in rather than read from the field, which teardown clears.
    /// Reading it per iteration would race the very shutdown this loop is meant to obey,
    /// and the loop already has a proper way to be told to stop.
    ///
    /// The loop itself lives in DeferredArmingLoop since W11, so that its thread boundary -
    /// nothing may escape this thread - has a test that needs no device.
    /// </remarks>
    private void RunDeferredArming(VplScsiTarget target) =>
        DeferredArmingLoop.Serve(target, FinishDeferredArming, problem => _deferredArmingProblem = problem);

    /// <summary>Makes the system call one waiting switch owes, and tells the target.</summary>
    /// <remarks>
    /// 🔴 THE KIND IS CHECKED RATHER THAN TAKEN FOR GRANTED. Three faults defer since ADR-76
    /// and FaultBehaviour.NeedsDeferredArming is the single place that says which - a fourth
    /// one added there without a branch here would silently have write-protect's system
    /// call made on its behalf, and the run would report a fault it never armed. Refusing
    /// by name costs three lines and removes a defect with a delayed fuse.
    /// </remarks>
    private InjectOutcome FinishDeferredArming(VplScsiTarget target)
    {
        if (target.Schedule.PendingDeferredEntry is { Kind: FaultKind.NoSpace } noSpace)
        {
            // The ballast first and the switch second, the order write-protect keeps below: the
            // step counts as fired only once the volume is as full as asked (ADR-51, ADR-65).
            InjectOutcome filled = ballast.Lay(noSpace.Parameters.FreeBytes);
            target.Schedule.CompleteDeferredArming(filled.Armed);
            return filled;
        }

        if (target.Schedule.PendingDeferredFault == FaultKind.AbruptDisconnect)
        {
            InjectOutcome gone = ConfirmTheDeviceIsGone();
            target.Schedule.CompleteDeferredArming(gone.Armed);
            return gone;
        }

        if (target.Schedule.PendingDeferredFault != FaultKind.WriteProtect)
        {
            target.Schedule.CompleteDeferredArming(armed: false);
            return InjectOutcome.NotSupported(AdapterMessageKeys.FaultNotSupported);
        }

        // 🔴 THE SECOND HALF OF write-protect, AND WITHOUT IT THE FAULT IS A LABEL. The
        // target answers MODE SENSE with the write protect bit, which makes the medium say
        // it is protected and makes any volume mounted afterwards come up read only. It
        // refuses nothing to a volume ALREADY mounted - measured on 2026-09-06, twenty
        // nine writes reached the medium across two runs with that bit set, surviving a
        // UNIT ATTENTION, a rescan, an offline and online cycle, and a drive letter
        // removed and re added. Catalogue section 3f.
        //
        // 🔴 THE CALL COMES FIRST AND THE TARGET STATE SECOND - ADR-49, and the order is
        // measured rather than careful. Both halves lit at once would deliver whichever
        // gate the write happened to meet: 21 ERROR_NOT_READY from the Windows attribute
        // or 1117 ERROR_IO_DEVICE from the target. This way the application sees 21,
        // because the attribute stands above the target, and the same scenario reports the
        // same code on every machine - which is what D24 asks for. Catalogue 3h.3.
        InjectOutcome outcome = ProtectTheMedium();
        target.Schedule.CompleteDeferredArming(outcome.Armed);
        return outcome;
    }

    /// <summary>
    /// Makes the system hold this run's medium as read only, and checks that it did.
    /// </summary>
    /// <remarks>
    /// 🔴 SET, THEN ASK BACK. The call answering zero says the request was accepted, and
    /// a report resting on that would be describing the tool's own intention - the shape
    /// of defect this project already paid for on hardware, where a release said it had
    /// succeeded without checking and left a disk attached.
    ///
    /// A refusal here leaves the fault UNARMED as far as the caller is concerned, even
    /// though the target is already answering MODE SENSE with the bit set. That is the
    /// honest direction: the half that bites did not happen, so nothing may claim the
    /// medium is protected. The bit costs nothing while the device is held and goes away
    /// with it.
    /// </remarks>
    private InjectOutcome ProtectTheMedium()
    {
        OurDrive ours = drive();

        if (!ours.Appeared)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
        }

        _askedToProtect = true;

        if (!WindowsStorage.SetDiskReadOnly(ours, true))
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
        }

        // Null means the question could not be asked at all, which is not the same as an
        // answer of no - and neither one earns a claim that the medium is protected.
        _mediumReportedProtected = WindowsStorage.ReadDiskIsReadOnly(ours) == true;

        return _mediumReportedProtected
            ? InjectOutcome.Success()
            : InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
    }

    /// <summary>Makes Windows notice that the device has gone, and checks that it did.</summary>
    /// <remarks>
    /// The device itself went away on the write that crossed the threshold (ADR-76). A disk that stays
    /// on the list after that is not the fault the scenario asked for: programs would go on seeing a
    /// disk that answers nothing, which no stick pulled out of a port looks like.
    /// </remarks>
    private InjectOutcome ConfirmTheDeviceIsGone()
    {
        OurDrive ours = drive();
        _deviceReportedGone = ours.Appeared && DiskRemoval.Confirm(ours.Serial, ours.Number);

        return _deviceReportedGone
            ? InjectOutcome.Success()
            : InjectOutcome.NotSupported(AdapterMessageKeys.DiskStayedAfterTheDeviceWent);
    }
}
