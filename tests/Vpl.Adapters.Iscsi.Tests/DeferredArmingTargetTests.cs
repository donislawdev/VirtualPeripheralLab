using ISCSI.Server;
using SCSI;
using Vpl.Adapters.Iscsi;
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
        Task.Run(target.WaitForDeferredArming);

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

        Assert.False(target.DeferredArmingIsDue);

        Write(target, sector: 0, blocks: 4);

        Assert.True(target.DeferredArmingIsDue, "Crossing the threshold raised no request.");
        Assert.Equal(FaultKind.WriteProtect, target.PendingDeferredFault);

        // Nothing has been armed: the medium still takes writes, and the switch has no
        // count against it because it has not happened.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
        Assert.Equal(-1, target.FiredAtBytes[0]);
    }

    /// <summary>
    /// No later switch fires while one is waiting for its system call.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS THE RACE ADR-51 EXISTS FOR AND IT IS NOT HYPOTHETICAL. The call takes
    /// time - the attribute landed 4612 ms into a write on the test machine - and at the
    /// write rates measured there that is tens of megabytes of traffic, more than the
    /// signature preset leaves between its thresholds. A schedule running on would let the
    /// LATER entry arm first and then be overwritten by this one coming back: one step
    /// cancelling another, in an order nobody wrote.
    /// </remarks>
    [Fact]
    public void TheScheduleStandsStillWhileASwitchWaits()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(2 * SectorBytes, FaultKind.WriteProtect),
            At(4 * SectorBytes, FaultKind.WriteError),
        ]));

        Write(target, sector: 0, blocks: 4);
        Assert.True(target.DeferredArmingIsDue);

        // Well past the second threshold, twice, so that neither the crossing write nor
        // the one after it can be the reason nothing happened.
        Write(target, sector: 4, blocks: 8);
        Write(target, sector: 12, blocks: 8);

        Assert.Equal(-1, target.FiredAtBytes[1]);
        Assert.Equal(0, target.RefusedOperations);
        Assert.False(target.ScheduleIsExhausted);

        // And the request is still the FIRST entry's, not something the second replaced.
        Assert.True(target.DeferredArmingIsDue);
        Assert.Equal(FaultKind.WriteProtect, target.PendingDeferredFault);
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

        target.CompleteDeferredArming(armed: true);

        Assert.False(target.DeferredArmingIsDue);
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
        target.CompleteDeferredArming(armed: false);

        Assert.False(target.DeferredArmingIsDue);
        Assert.Equal(-1, target.FiredAtBytes[0]);

        // Nothing is in force, so the medium still takes writes.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
    }

    /// <summary>
    /// The steps after a failed one are not punished for it - the schedule runs on.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE OTHER HALF OF THE TEST ABOVE, AND IT GUARDS THE OPPOSITE MISTAKE. Leaving
    /// the schedule paused after a failure would be the tidy looking choice and would lose
    /// every remaining step of somebody's scenario in silence, for a reason those steps had
    /// no part in.
    /// </remarks>
    [Fact]
    public void AFailedCallDoesNotStopTheStepsAfterIt()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(2 * SectorBytes, FaultKind.WriteProtect),
            At(8 * SectorBytes, FaultKind.WriteError),
        ]));

        Write(target, sector: 0, blocks: 4);
        target.CompleteDeferredArming(armed: false);

        // Past the second threshold, and the step after it fires normally.
        Write(target, sector: 4, blocks: 8);
        Write(target, sector: 12, blocks: 1);

        Assert.True(target.FiredAtBytes[1] >= 0, "The step after the failed one never fired.");
        Assert.True(target.ScheduleIsExhausted);
    }

    /// <summary>
    /// A threshold crossed while the call was in flight is owed the moment it returns.
    /// </summary>
    /// <remarks>
    /// 🔴 WITHOUT THIS THE PAUSE WOULD CHANGE WHICH STEPS RUN, and it is only allowed to
    /// change WHEN. The fault just armed refuses writes, so the counter stops with it - a
    /// step whose threshold was passed during the call would then be waiting for a write
    /// that can never arrive, and would be reported as never fired. Crossing means firing,
    /// exactly as it does when one command carries past two thresholds at once.
    /// </remarks>
    [Fact]
    public void AThresholdCrossedDuringTheCallIsOwedAtOnce()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(2 * SectorBytes, FaultKind.WriteProtect),
            At(4 * SectorBytes, FaultKind.WriteError),
        ]));

        Write(target, sector: 0, blocks: 4);

        // The application crosses the second threshold while the call is still out.
        Write(target, sector: 4, blocks: 8);

        target.CompleteDeferredArming(armed: true);

        // Both switches have happened, without another command arriving to drive them.
        Assert.True(target.FiredAtBytes[0] >= 0, "The deferred switch did not take.");
        Assert.True(target.FiredAtBytes[1] >= 0, "The switch owed during the call was lost.");
        Assert.True(target.ScheduleIsExhausted);
    }

    /// <summary>
    /// A device on its way out is not armed by a call that comes back too late.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS THE SHAPE OF OBS-49 ONE LEVEL DOWN. Teardown clears the read only
    /// attribute; a switch arming after that would leave the target claiming a protected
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
        Assert.True(target.DeferredArmingIsDue);

        target.Disarm();
        target.CompleteDeferredArming(armed: true);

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
    /// because nothing else would have found it. The first entry can already be due when
    /// the schedule is loaded - this run formats the medium, and that writing moves the
    /// same counter - so the executor finishes it on its own thread. The signal it raised
    /// is still standing at that point, and a thread started afterwards for the NEXT
    /// deferred switch would wake at once, find nothing due, and go home. The remaining
    /// switch would then wait forever with nobody listening.
    /// </remarks>
    [Fact]
    public async Task FinishingASwitchClearsTheSignalItWasRaisedWith()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(0, FaultKind.WriteProtect),
            At(4 * SectorBytes, FaultKind.WriteProtect),
        ]));

        // Due the moment it was loaded, and finished here the way the executor does it.
        Assert.True(target.DeferredArmingIsDue);
        target.CompleteDeferredArming(armed: true);

        Assert.True(target.DeferredArmingIsAhead, "The second switch went missing.");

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
    /// The negative control for the property the executor starts a thread on. Without it
    /// the answer could be true for every schedule and every run would pay for a thread
    /// that had nothing to wait for - and nothing would notice, because a thread waiting
    /// on an event that never fires looks exactly like one that is not needed.
    /// </remarks>
    [Fact]
    public void ASchedulePlanningNoSystemCallOwesNoThread()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([
            At(0, FaultKind.WriteError),
            At(4 * SectorBytes, FaultKind.Latency),
        ]));

        Assert.False(target.DeferredArmingIsAhead);
        Assert.False(target.DeferredArmingIsDue);
        Assert.Equal(FaultKind.None, target.PendingDeferredFault);
    }

    /// <summary>A switch already behind the index is not counted as still owed.</summary>
    /// <remarks>
    /// ⚠️ THE INDEX ONLY MOVES FORWARD, so a deferred entry already finished can never
    /// come round again - and a property that looked at the whole schedule instead of what
    /// is left would keep a thread alive for the rest of the run with nothing to do.
    /// </remarks>
    [Fact]
    public void AFinishedSwitchIsNoLongerAhead()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(0, FaultKind.WriteProtect)]));

        Assert.True(target.DeferredArmingIsDue);
        target.CompleteDeferredArming(armed: true);

        Assert.False(target.DeferredArmingIsAhead);
    }
}
