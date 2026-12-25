using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The switch that cannot finish where it was decided, and what the schedule does meanwhile.
/// </summary>
/// <remarks>
/// 🔴 EVERY MECHANISM HERE IS REACHABLE WITHOUT A DEVICE, WHICH IS THE POINT OF THE FILE.
/// The one thing this arrangement really needs hardware for is the system call itself -
/// Windows holding a disk read only - and that is exactly the part the target does not
/// make. It raises a request and waits to be told how it went, so the deciding, the
/// pausing, the recording and the giving up are all testable here. ADR-49 built the shape
/// and ADR-51 settled the two questions it left: the schedule stands still, and the count
/// is taken at the moment of EFFECT.
///
/// ⚠️ WHAT IS STILL NOT COVERED HERE, SAID PLAINLY: whether SetAttributes actually holds
/// the disk, how long it takes, and which error code the application then gets. Those are
/// measured on the test machine, catalogue sections 3f and 3h.3.
///
/// 🔴 TWO TESTS LEFT THIS FILE IN W13, AND BOTH ASSERTED A DEFECT. "A threshold crossed
/// during the call is owed at once" and "a failed call does not stop the steps after it"
/// built a schedule with a step AFTER write-protect and called its firing correct - which is
/// R07: the step fired only inside the system call, on a disk still read only. Since ADR-58
/// nothing may follow write-protect and FaultSchedule.Of refuses such a schedule
/// (FaultScheduleTests), so what those tests watched cannot be built any more. The pause
/// itself is guarded in FaultSwitchboardTests, where it shows as the threshold going to
/// "never again". Three more were rewritten around write-protect being last, and the
/// property "is a deferred switch still ahead" gave way to a count read from the schedule.
/// </remarks>
public sealed class DeferredArmingTargetTests
{
    private const string Serial = "VPLTESTSERIAL03";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    /// <summary>How long a wait may take before the test calls it stuck.</summary>
    /// <remarks>
    /// Generous, because it is a timeout on a machine under load rather than a
    /// measurement. A wait that is wrong is wrong immediately and never at four seconds.
    /// </remarks>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    private static VplScsiTarget NewTarget() => new(
        new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        },
        Serial);

    private static byte[] WriteBlocks(int sector, int blocks) =>
    [
        0x2A, 0,
        (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
        0,
        (byte)(blocks >> 8), (byte)blocks,
        0,
    ];

    private static SCSIStatusCodeName Write(VplScsiTarget target, int sector, int blocks) =>
        target.ExecuteCommand(
            WriteBlocks(sector, blocks),
            new LUNStructure(0),
            new byte[blocks * SectorBytes],
            out _);

    private static FaultScheduleEntry At(long thresholdBytes, FaultKind kind) =>
        new(thresholdBytes, kind, FaultParameters.None);

    /// <summary>Runs a wait off this thread so a wrong one cannot hang the suite.</summary>
    private static Task<bool> WaitingFor(VplScsiTarget target) =>
        Task.Run(target.Schedule.WaitForDeferredArming);

    /// <summary>Whether a wait has finished within the time allowed.</summary>
    /// <remarks>
    /// Raced against a timer rather than blocked on, so that a wait which never ends fails
    /// the test instead of hanging the suite - and so that "it has not finished yet" is an
    /// answer this file can assert rather than a deadlock it has to avoid.
    /// </remarks>
    private static async Task<bool> Settled(Task<bool> waiting, TimeSpan within)
    {
        Task first = await Task.WhenAny(
            waiting,
            Task.Delay(within, TestContext.Current.CancellationToken));

        return first == waiting;
    }

    /// <summary>
    /// Crossing the threshold raises a request and changes nothing about the device.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ASSERTION THAT MATTERS IS THE ABSENCE OF AN EFFECT, not the flag. A version
    /// that armed the target half here and then made the system call would pass any test
    /// asking "is it due" - and would be the half armed fault ADR-49 refuses, whose result
    /// looks correct. So the next write has to come back Good, and the count has to stay
    /// empty, because nothing has happened yet.
    /// </remarks>
    [Fact]
    public void CrossingTheThresholdOnlyAsksAndArmsNothing()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Assert.False(target.Schedule.DeferredArmingIsDue);

        Write(target, sector: 0, blocks: 4);

        Assert.True(target.Schedule.DeferredArmingIsDue, "Crossing the threshold raised no request.");
        Assert.Equal(FaultKind.WriteProtect, target.Schedule.PendingDeferredFault);

        // Nothing has been armed: the medium still takes writes, and the switch has no
        // count against it because it has not happened.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
        Assert.Equal(-1, target.FiredAtBytes[0]);
    }

    /// <summary>
    /// While a switch waits for its system call, more writes record nothing and arm nothing.
    /// </summary>
    /// <remarks>
    /// 🔴 THE CALL TAKES TIME AND THE APPLICATION DOES NOT WAIT FOR IT - about 100 ms through
    /// the product, catalogue 3h.6, which at the measured write rates is megabytes. Writes in
    /// that window must neither claim the switch has happened nor raise a second request.
    /// </remarks>
    [Fact]
    public void WritesWhileASwitchWaitsRecordNothingAndArmNothing()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Write(target, sector: 0, blocks: 4);
        Assert.True(target.Schedule.DeferredArmingIsDue);

        // Well past the threshold, twice, so that neither the crossing write nor the one
        // after it can be the reason nothing happened.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 8));
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 12, blocks: 8));

        Assert.Equal(-1, target.FiredAtBytes[0]);
        Assert.Equal(0, target.RefusedOperations);
        Assert.True(target.Schedule.DeferredArmingIsDue);
        Assert.Equal(FaultKind.WriteProtect, target.Schedule.PendingDeferredFault);
    }

    /// <summary>
    /// Finishing the switch arms it and records where the writing had actually got.
    /// </summary>
    /// <remarks>
    /// 🔴 THE COUNT IS TAKEN AT THE MOMENT OF EFFECT - ADR-51 - AND THIS TEST MAKES THE
    /// TWO MOMENTS DIFFERENT ON PURPOSE. The medium goes on accepting bytes while the
    /// system call runs, so recording the count from the decision would hide everything
    /// the deferral cost. The assertion is a strict inequality rather than a value: the
    /// exact number belongs to whatever the caller wrote, the RELATION is the contract.
    /// </remarks>
    [Fact]
    public void FinishingTheSwitchArmsItAndRecordsWhereTheWritingHadGot()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Write(target, sector: 0, blocks: 4);
        long atTheDecision = target.MediumBytesWritten;

        // The application keeps going while somebody else makes the call.
        Write(target, sector: 4, blocks: 8);
        long beforeTheAnswer = target.MediumBytesWritten;

        target.Schedule.CompleteDeferredArming(armed: true);

        Assert.False(target.Schedule.DeferredArmingIsDue);
        Assert.Equal(beforeTheAnswer, target.FiredAtBytes[0]);
        Assert.True(
            target.FiredAtBytes[0] > atTheDecision,
            $"Recorded {target.FiredAtBytes[0]} at the decision instead of the effect.");

        // And the device is now behaving as the fault: write-protect refuses writes.
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 12, blocks: 1));
    }

    /// <summary>
    /// A system call that failed arms nothing and leaves the count empty.
    /// </summary>
    /// <remarks>
    /// ADR-49: half of write-protect under its full name is a different experiment whose
    /// result looks correct, so a failed second half means the step did not happen at all.
    /// ⚠️ The empty count is the reporting half of that, and it is what a reader sees.
    /// </remarks>
    [Fact]
    public void AFailedCallArmsNothingAndLeavesTheCountEmpty()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Write(target, sector: 0, blocks: 4);
        target.Schedule.CompleteDeferredArming(armed: false);

        Assert.False(target.Schedule.DeferredArmingIsDue);
        Assert.Equal(-1, target.FiredAtBytes[0]);

        // Nothing is in force, so the medium still takes writes.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
    }

    /// <summary>
    /// A step before write-protect hands over to it, and nothing is left to switch after.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SHAPE THE SIGNATURE PRESET HAS, and since ADR-58 the only shape a schedule with
    /// write-protect may have: write-protect last. The earlier step is armed on the target's
    /// own path, the deferred one waits for its call, and once the call comes back the
    /// device refuses writes and the schedule is done - with the count taken at the effect.
    /// </remarks>
    [Fact]
    public void AStepBeforeWriteProtectHandsOverToItAndNothingComesAfter()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(0, FaultKind.Latency),
            At(2 * SectorBytes, FaultKind.WriteProtect),
        ]));

        Assert.Equal(0, target.FiredAtBytes[0]);

        Write(target, sector: 0, blocks: 4);
        Assert.True(target.Schedule.DeferredArmingIsDue);

        // The application keeps writing while the call is out.
        Write(target, sector: 4, blocks: 8);
        long beforeTheAnswer = target.MediumBytesWritten;

        target.Schedule.CompleteDeferredArming(armed: true);

        Assert.Equal(beforeTheAnswer, target.FiredAtBytes[1]);
        Assert.True(target.Schedule.IsExhausted);
        Assert.False(target.Schedule.DeferredArmingIsDue);
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 12, blocks: 1));
    }

    /// <summary>
    /// A device on its way out is not armed by a call that comes back too late.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS THE SHAPE OF OBS-49 ONE LEVEL DOWN. Teardown clears the read only
    /// attribute. A switch arming after that would leave the target claiming a protected
    /// medium on a device the run has already finished reporting on, and the next run
    /// inherits the mess. The executor waits for the thread as well, so this is the belt
    /// to that brace - and both are needed, because the wait can time out.
    /// </remarks>
    [Fact]
    public void ASwitchThatComesBackAfterTeardownArmsNothing()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Write(target, sector: 0, blocks: 4);
        Assert.True(target.Schedule.DeferredArmingIsDue);

        target.Disarm();
        target.Schedule.CompleteDeferredArming(armed: true);

        Assert.Equal(-1, target.FiredAtBytes[0]);
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
    }

    /// <summary>The wait ends when a switch comes due, and says so.</summary>
    [Fact]
    public async Task TheWaitEndsWhenASwitchComesDue()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Task<bool> waiting = WaitingFor(target);

        Assert.False(
            await Settled(waiting, TimeSpan.FromMilliseconds(200)),
            "The wait ended before anything was due.");

        Write(target, sector: 0, blocks: 4);

        Assert.True(await Settled(waiting, Patience), "The wait did not end when the switch came due.");
        Assert.True(await waiting, "The wait ended without reporting work to do.");
    }

    /// <summary>The wait ends when the device goes away, and says there is nothing to do.</summary>
    /// <remarks>
    /// 🔴 THE RETURN VALUE IS THE WHOLE ASSERTION. A wait that ended but claimed work would
    /// send a system call at a disk the run has released - and teardown would be waiting
    /// for a thread that had gone back to sleep.
    /// </remarks>
    [Fact]
    public async Task TheWaitEndsWhenTheDeviceGoesAway()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        Task<bool> waiting = WaitingFor(target);

        target.Disarm();

        Assert.True(await Settled(waiting, Patience), "Teardown left the wait standing.");
        Assert.False(await waiting, "The wait reported work to do on a device being put down.");
    }

    /// <summary>
    /// A switch finished on the arming thread does not leave the next wait pre-woken.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS A DEFECT THAT EXISTED AND WAS FIXED BEFORE IT SHIPPED, kept as a test
    /// because nothing else would have found it. The entry can already be due when the
    /// schedule is loaded - this run formats the medium, and that writing moves the same
    /// counter - so the executor finishes it on its own thread. The signal it raised used
    /// to stay standing, and a thread waiting afterwards woke at once, found nothing due,
    /// and went home.
    ///
    /// ⚠️ ONE ENTRY SINCE W13. The original had a second write-protect after the first,
    /// which ADR-58 no longer allows. The executor starts no thread once the only deferred
    /// switch is finished, so this guards the switchboard's own promise rather than a path
    /// the executor takes today.
    /// </remarks>
    [Fact]
    public async Task FinishingASwitchClearsTheSignalItWasRaisedWith()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(0, FaultKind.WriteProtect)]));

        // Due the moment it was loaded, and finished here the way the executor does it.
        Assert.True(target.Schedule.DeferredArmingIsDue);
        target.Schedule.CompleteDeferredArming(armed: true);

        Task<bool> waiting = WaitingFor(target);

        Assert.False(
            await Settled(waiting, TimeSpan.FromMilliseconds(200)),
            "The wait ended at once on a signal that belonged to a switch already finished.");

        // 🔴 THE SECOND HALF IS WHAT MAKES THE FIRST ONE MEAN ANYTHING. A wait that had
        // not begun would also fail to finish in 200 ms, so on its own the assertion above
        // could pass for the wrong reason. Ending it deliberately proves the thread was
        // there and blocked - which is exactly the state the defect would have skipped.
        target.Disarm();

        Assert.True(await Settled(waiting, Patience), "Teardown left the wait standing.");
        Assert.False(await waiting, "The wait reported work to do on a device being put down.");
    }

    /// <summary>Nothing owes a system call when no fault in the schedule defers.</summary>
    /// <remarks>
    /// The negative control for the count the executor starts a thread on. Without it the
    /// answer could be positive for every schedule and every run would pay for a thread
    /// that had nothing to wait for - and nothing would notice, because a thread waiting
    /// on an event that never fires looks exactly like one that is not needed.
    /// </remarks>
    [Fact]
    public void ASchedulePlanningNoSystemCallOwesNoThread()
    {
        FaultSchedule schedule = FaultSchedule.Of([
            At(0, FaultKind.WriteError),
            At(4 * SectorBytes, FaultKind.Latency),
        ]);

        Assert.Equal(0, FaultSwitchboard.DeferredSwitchesIn(schedule));

        VplScsiTarget target = NewTarget();
        target.LoadSchedule(schedule);

        Assert.False(target.Schedule.DeferredArmingIsDue);
        Assert.Equal(FaultKind.None, target.Schedule.PendingDeferredFault);
    }

    /// <summary>The calls a schedule owes are counted from the schedule, whatever the device did.</summary>
    /// <remarks>
    /// 🔴 THE COUNT CANNOT MOVE, WHICH IS ITS WHOLE PURPOSE - R01b, ADR-58. The executor used
    /// to ask the live target twice, and a write between the two questions left write-protect
    /// waiting for a thread nobody started. A number read from the schedule is the same
    /// before the write and after it, and the executor subtracts the one it finished itself.
    /// </remarks>
    [Fact]
    public void TheCallsOwedAreCountedFromTheScheduleWhateverTheDeviceDid()
    {
        FaultSchedule schedule = FaultSchedule.Of([
            At(0, FaultKind.Latency),
            At(2 * SectorBytes, FaultKind.WriteProtect),
        ]);

        Assert.Equal(1, FaultSwitchboard.DeferredSwitchesIn(schedule));

        VplScsiTarget target = NewTarget();
        target.LoadSchedule(schedule);
        Write(target, sector: 0, blocks: 4);
        target.Schedule.CompleteDeferredArming(armed: true);

        Assert.Equal(1, FaultSwitchboard.DeferredSwitchesIn(schedule));
    }
}
