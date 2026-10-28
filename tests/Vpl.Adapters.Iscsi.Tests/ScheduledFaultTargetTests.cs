using ISCSI.Server;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The byte counter a bytesWritten trigger runs on, and the schedule it drives.
/// </summary>
/// <remarks>
/// 🔴 THIS FILE EXISTS BECAUSE THE ALTERNATIVE WAS A MEASUREMENT MACHINE. Everything
/// here happens on the hot path of a device that has to be created, attached and written
/// to before any of it is reachable - which is exactly the shape ADR-43 had to repair
/// once already, where a whole report's worth of fields had no guard because the only way
/// to see them was to build a real device. The target is constructible in a unit test, so
/// the counting, the switching and the disarming are all reachable here, and only the
/// SCSI plumbing needs hardware.
///
/// ⚠️ WHAT IS STILL NOT COVERED HERE, SAID PLAINLY: whether Windows sends the commands
/// this file synthesises, and how many bytes it puts in them. Those are measured on the
/// test machine, catalogue section 3h.
/// </remarks>
public sealed class ScheduledFaultTargetTests
{
    private const string Serial = "VPLTESTSERIAL02";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private static VplScsiTarget NewTarget(long diskBytes = DiskBytes) => new(
        new VirtualDisk(diskBytes, SectorBytes),
        new DeviceProperties
        {
            SizeBytes = diskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        },
        Serial);

    /// <summary>WRITE(10) of one block at the given sector.</summary>
    private static byte[] WriteBlocks(int sector, int blocks) =>
    [
        0x2A, 0,
        (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
        0,
        (byte)(blocks >> 8), (byte)blocks,
        0,
    ];

    /// <summary>Sends one write and hands back what the target answered.</summary>
    private static SCSIStatusCodeName Write(VplScsiTarget target, int sector, int blocks) =>
        target.ExecuteCommand(
            WriteBlocks(sector, blocks),
            new LUNStructure(0),
            new byte[blocks * SectorBytes],
            out _);

    private static FaultSchedule ScheduleOf(params FaultScheduleEntry[] entries) =>
        FaultSchedule.Of(entries);

    private static FaultScheduleEntry At(long thresholdBytes, FaultKind kind) =>
        new(thresholdBytes, kind, FaultParameters.None);

    [Fact]
    public void ADeviceThatHasWrittenNothingCountsNothing()
    {
        VplScsiTarget target = NewTarget();

        Assert.Equal(0, target.MediumBytesWritten);
    }

    [Fact]
    public void TheCounterFollowsTheBytesTheMediumTook()
    {
        VplScsiTarget target = NewTarget();

        Write(target, sector: 0, blocks: 4);

        Assert.Equal(4 * SectorBytes, target.MediumBytesWritten);
    }

    /// <summary>
    /// 🔴 A REFUSED WRITE DOES NOT COUNT - ADR-47, AND THE CONSEQUENCE IS NAMED THERE.
    /// </summary>
    /// <remarks>
    /// Counting refused writes would let a threshold be reached by operations the device
    /// turned away, so a later step would fire on a medium that had accepted nothing. The
    /// price of the other direction is written into ADR-47: under a fault refusing every
    /// write the counter stops, and steps keyed to it never fire. That is the device
    /// telling the truth, and the report says where the counter stood.
    /// </remarks>
    [Fact]
    public void ARefusedWriteDoesNotMoveTheCounter()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.WriteError, FaultParameters.None);

        SCSIStatusCodeName answered = Write(target, sector: 0, blocks: 4);

        Assert.Equal(SCSIStatusCodeName.CheckCondition, answered);
        Assert.Equal(0, target.MediumBytesWritten);
    }

    /// <summary>
    /// A switch records the target's own counters, and closing the schedule stops it with a
    /// record that later writes do not move.
    /// </summary>
    /// <remarks>
    /// 🔴 ADR-59, AND THE TARGET'S HALF OF IT. FaultSwitchboardTests prove the moments with
    /// counters a test supplies; this proves the counters handed in are the target's - the
    /// write that crossed the threshold was served before the switch, so the snapshot holds it,
    /// and the refusal after the switch belongs to the step's period, not to the snapshot.
    /// </remarks>
    [Fact]
    public void ASwitchRecordsTheTargetsCountersAndTheCloseStopsTheSchedule()
    {
        VplScsiTarget target = NewTarget();
        Assert.True(target.LoadSchedule(ScheduleOf(At(2 * SectorBytes, FaultKind.WriteError))));

        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 2));
        long servedAtSwitch = target.ServedOperations;
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 2, blocks: 1));

        SwitchboardRecord record = target.CloseSchedule();

        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 1));
        Assert.Equal(new long[] { 2 * SectorBytes }, record.FiredAtBytes);
        Assert.Equal(servedAtSwitch, record.CountersAtSwitch[0].ServedOperations);
        Assert.Equal(0, record.CountersAtSwitch[0].RefusedOperations);
        Assert.Equal(1, record.Counters.RefusedOperations);
        Assert.Equal(servedAtSwitch, record.Counters.ServedOperations);
    }

    /// <summary>A schedule whose first entry sits at zero is armed before anything runs.</summary>
    [Fact]
    public void AScheduleStartingAtZeroIsArmedBeforeTheFirstWrite()
    {
        VplScsiTarget target = NewTarget();

        Assert.True(target.LoadSchedule(ScheduleOf(At(0, FaultKind.WriteError))));

        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 0, blocks: 1));
        Assert.Equal(1, target.RefusedOperations);
    }

    /// <summary>
    /// A switch waits for its threshold, and the writes before it are served normally.
    /// </summary>
    /// <remarks>
    /// 🔴 THE NEGATIVE HALF IS THE HALF THAT MATTERS. A target arming everything the
    /// moment it is handed a schedule would pass any test that only checked the fault
    /// eventually bit - and it would turn every triggered scenario into a start armed one,
    /// silently, which is the failure the whole trigger exists to avoid.
    /// </remarks>
    [Fact]
    public void AScheduledSwitchWaitsForItsThreshold()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(ScheduleOf(At(4 * SectorBytes, FaultKind.WriteError)));

        // Below the threshold: served, and the fault has not started.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 2));
        Assert.Equal(0, target.RefusedOperations);
        Assert.False(target.ScheduleIsExhausted);

        // The write that crosses it is served too - the crossing is only known once the
        // bytes have been taken - and the one after it is refused.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 2, blocks: 2));
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 4, blocks: 1));
        Assert.Equal(1, target.RefusedOperations);
        Assert.True(target.ScheduleIsExhausted);
    }

    /// <summary>The switch is recorded at the count it happened, not the one asked for.</summary>
    /// <remarks>
    /// 🔴 THE OVERSHOOT IS REAL AND MEASURED - 11 to 18 KB on the test machine, catalogue
    /// section 3h.4 - because a command is known to have crossed only once it has been
    /// served. Reporting the requested threshold would describe the tool's intention while
    /// the device did something else.
    /// </remarks>
    [Fact]
    public void TheSwitchIsRecordedAtTheCountItActuallyHappened()
    {
        VplScsiTarget target = NewTarget();
        long threshold = 3 * SectorBytes;
        target.LoadSchedule(ScheduleOf(At(threshold, FaultKind.WriteError)));

        // One command of four sectors carries the counter past a three sector threshold.
        Write(target, sector: 0, blocks: 4);

        Assert.Equal(4 * SectorBytes, target.FiredAtBytes[0]);
        Assert.True(
            target.FiredAtBytes[0] > threshold,
            "The recorded count must be where the device actually switched, not the request.");
    }

    /// <summary>
    /// One command carrying enough bytes applies EVERY switch it crossed, not just one.
    /// </summary>
    /// <remarks>
    /// 🔴 THE REASON THE SWITCHBOARD ADVANCES IN A LOOP. Stopping after one would leave the device
    /// behaving as a step the scenario had already moved past, and the next switch would
    /// wait for a write that may never come - on a run whose application had just finished
    /// its last big copy, that is every remaining step lost in silence.
    /// </remarks>
    [Fact]
    public void OneCommandCrossingTwoThresholdsAppliesBoth()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(ScheduleOf(
            At(SectorBytes, FaultKind.Latency),
            At(2 * SectorBytes, FaultKind.WriteError)));

        Write(target, sector: 0, blocks: 8);

        Assert.True(target.ScheduleIsExhausted);
        Assert.True(target.FiredAtBytes[0] >= 0, "The first switch was skipped.");
        Assert.True(target.FiredAtBytes[1] >= 0, "The second switch was skipped.");

        // The LAST one is the one in force, so the device refuses rather than delays.
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(target, sector: 8, blocks: 1));
    }

    /// <summary>
    /// 🔴 DISARMING STOPS THE SCHEDULE AS WELL AS THE FAULT.
    /// </summary>
    /// <remarks>
    /// Teardown drives the device through the same socket it armed - dismounting a volume
    /// and releasing a disk both write. A schedule left live would cross its next
    /// threshold during that, and arm a fault on a device the run has already finished
    /// reporting on. The counter that drives it is the very thing teardown provokes.
    /// </remarks>
    [Fact]
    public void DisarmingStopsTheScheduleAndNotOnlyTheActiveFault()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(ScheduleOf(At(SectorBytes, FaultKind.WriteError)));

        target.Disarm();

        // 🔴 TWO WRITES, AND THE SECOND ONE IS THE TEST. A switch is applied AFTER the
        // command that crossed its threshold has been served, so a single write past the
        // threshold comes back Good even on a device whose schedule is still live - the
        // arming lands at the end of it. Measured by a mutation that SURVIVED the one
        // write version of this test on 2026-09-07: the schedule was running again and
        // nothing here could tell.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 8));
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 8, blocks: 8));
        Assert.Equal(0, target.RefusedOperations);

        // And the schedule still says it is finished, which is what the report reads.
        Assert.True(target.ScheduleIsExhausted);
    }

    /// <summary>
    /// A schedule naming a fault this device cannot carry is refused whole.
    /// </summary>
    /// <remarks>
    /// ⚠️ REFUSED HERE RATHER THAN WHEN THE THRESHOLD ARRIVES, and that is the whole
    /// reason CanCarry is separate from Arm. The moment a threshold is crossed is on the
    /// hot path with the application already running and nobody left to tell - so an
    /// impossible entry has to be found while somebody is still reading messages.
    /// </remarks>
    [Fact]
    public void AScheduleNamingAFaultWithNowhereToBiteIsRefusedWhole()
    {
        // Smaller than one sector, so silent-corruption has no whole sector to alter.
        VplScsiTarget target = NewTarget(diskBytes: 256);

        bool loaded = target.LoadSchedule(ScheduleOf(
            At(0, FaultKind.WriteError),
            At(512, FaultKind.SilentCorruption)));

        Assert.False(loaded);

        // 🔴 AND NOTHING OF IT WAS APPLIED. A schedule half loaded would leave the device
        // refusing writes under a run that was told the injection failed.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 1));
        Assert.Equal(0, target.RefusedOperations);
    }

    /// <summary>The negative control: a device with no schedule switches nothing.</summary>
    [Fact]
    public void ADeviceWithNoScheduleNeverSwitches()
    {
        VplScsiTarget target = NewTarget();

        Write(target, sector: 0, blocks: 8);

        Assert.True(target.ScheduleIsExhausted);
        Assert.Equal(0, target.RefusedOperations);
        Assert.Equal(0, target.DelayedOperations);
        Assert.Empty(target.FiredAtBytes);
    }

    /// <summary>
    /// A write the LIBRARY turns away does not count either.
    /// </summary>
    /// <remarks>
    /// A different path from the fault refusing above: this write is turned away by the
    /// library rather than by us, and bytes nobody took must not move a threshold.
    ///
    /// ⚠️ IT DOES NOT REACH THE "was it served" CHECK, AND SAYING SO HERE IS THE POINT.
    /// Measured on 2026-09-07 with a mutation that removed that check and SURVIVED twice:
    /// a truncated WRITE(10) makes the inner target THROW, so the answer comes from the
    /// catch clause, which returns before the counter is ever reached. There is no way
    /// from a test to make the library answer a write with anything but success or an
    /// exception - so the check guards a state this suite cannot produce. It stays in the
    /// code because it is cheap and correct; its mutation entry was removed, with the
    /// reason written into the registry rather than left as a surviving mutant.
    /// </remarks>
    [Fact]
    public void AWriteTheLibraryTurnsAwayDoesNotMoveTheCounter()
    {
        VplScsiTarget target = NewTarget();

        // Opcode present, the rest of the command block missing.
        SCSIStatusCodeName answered = target.ExecuteCommand(
            [0x2A, 0, 0], new LUNStructure(0), new byte[SectorBytes], out _);

        Assert.Equal(SCSIStatusCodeName.CheckCondition, answered);
        Assert.Equal(0, target.MediumBytesWritten);
    }

    /// <summary>
    /// ⚠️ MEASURED AND DELIBERATELY LEFT AS IT IS: a write PAST THE END of the device is
    /// answered Good and counted.
    /// </summary>
    /// <remarks>
    /// 🔴 THE MEDIUM SILENTLY DROPS IT - the write path takes the command, stores nothing,
    /// and reports success. That is not an accident of this test: it is what makes the
    /// lying capacity fault work at all, measured long before this slice, where an
    /// application wrote 90 MB to a device holding 64 and was told every byte landed.
    ///
    /// So the counter follows WHAT THE APPLICATION WAS TOLD, which on such a device is
    /// more than what the medium holds. This test exists to pin that down rather than to
    /// approve of it - OBS-57 carries the open question of whether a threshold should
    /// count bytes the medium admitted dropping.
    /// </remarks>
    [Fact]
    public void AWritePastTheEndIsCountedBecauseTheMediumSaysItSucceeded()
    {
        VplScsiTarget target = NewTarget();

        // 1 MiB device is 2048 sectors, so sector 4000 is past its end.
        SCSIStatusCodeName answered = Write(target, sector: 4000, blocks: 1);

        Assert.Equal(SCSIStatusCodeName.Good, answered);
        Assert.Equal(SectorBytes, target.MediumBytesWritten);
    }
}
