using System.Diagnostics;
using ISCSI.Server;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// What an armed delay does to the commands arriving at the device, and to which ones.
/// </summary>
/// <remarks>
/// 🔴 THE COUNTER IS THE INSTRUMENT, NOT THE CLOCK, IN ALL BUT ONE TEST HERE. Which
/// operations a delay covers is a decision, and a decision has to be measurable without
/// a stopwatch: a timing assertion on a loaded machine reports the machine. The target
/// counts what it held back, so "an INQUIRY is not delayed" is an exact zero rather than
/// a duration somebody has to interpret.
///
/// The one timing test is sound in the only direction that matters: a sleep never returns
/// EARLY, so a lower bound on elapsed time cannot flake in the direction that would make
/// a broken delay look fine.
///
/// Reachable at all because this test assembly sees the adapter's internals. Before that,
/// the hot path was code only a real device could exercise - which is how the "is any
/// fault active" defect survived until hardware found it.
/// </remarks>
public sealed class LatencyTargetTests
{
    private const string Serial = "VPLTESTSERIAL01";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private static VplScsiTarget NewTarget() => new(
        new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        },
        Serial);

    /// <summary>READ(10) of one block at the start of the medium.</summary>
    private static byte[] ReadOneBlock() => [0x28, 0, 0, 0, 0, 0, 0, 0, 1, 0];

    /// <summary>A standard INQUIRY, which is identity rather than data.</summary>
    private static byte[] Inquiry() => [0x12, 0, 0, 0, 36, 0];

    private static void Send(VplScsiTarget target, byte[] command) =>
        target.ExecuteCommand(command, new LUNStructure(0), [], out _);

    /// <summary>An armed delay holds a data operation back and counts it.</summary>
    [Fact]
    public void AnArmedDelayHoldsBackADataOperation()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1));

        Send(target, ReadOneBlock());

        Assert.Equal(1, target.DelayedOperations);
    }

    /// <summary>
    /// 🔴 AN IDENTITY COMMAND IS NOT DELAYED, AND THIS IS THE MEASURED HALF.
    /// </summary>
    /// <remarks>
    /// Delaying every command was tried on the test machine on 2026-09-07: a single
    /// login spent FORTY FOUR of its forty nine delayed operations on commands that are
    /// not reads or writes. Those are the tool's own attach path, so a fault describing
    /// a slow MEDIUM would have been paid for by the tool logging in - at the top of the
    /// allowed range, roughly a quarter of an hour of it.
    ///
    /// ⚠️ THIS IS THE TEST THAT GOES RED IF SOMEBODY WIDENS IsDataOperation TO
    /// EVERYTHING, and the one above goes red if they narrow it to nothing. Neither
    /// alone would catch both directions.
    /// </remarks>
    [Fact]
    public void AnArmedDelayDoesNotHoldBackAnIdentityCommand()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1));

        Send(target, Inquiry());

        Assert.Equal(0, target.DelayedOperations);
    }

    /// <summary>A device with no fault armed delays nothing.</summary>
    /// <remarks>
    /// The negative control for the whole file. Without it, a target that delayed every
    /// data operation unconditionally would pass the first test.
    /// </remarks>
    [Fact]
    public void ADeviceWithNoFaultDelaysNothing()
    {
        VplScsiTarget target = NewTarget();

        Send(target, ReadOneBlock());

        Assert.Equal(0, target.DelayedOperations);
    }

    /// <summary>
    /// 🔴 DISARMING STOPS THE DELAY, AND THE ASSERTION IS ON THE ABSENCE OF EFFECT.
    /// </summary>
    /// <remarks>
    /// The teardown releases a device through the same socket it armed, so a delay that
    /// outlived its fault would make every release slow - and the release is where this
    /// project has already left a disk attached once. Asserting a flag would not catch
    /// it: what matters is that the operation after the disarm was NOT held back.
    /// </remarks>
    [Fact]
    public void DisarmingStopsTheDelayReachingLaterOperations()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1));
        Send(target, ReadOneBlock());

        long whileArmed = target.DelayedOperations;

        target.Arm(FaultKind.None, FaultParameters.None);
        Send(target, ReadOneBlock());
        Send(target, ReadOneBlock());

        Assert.Equal(1, whileArmed);
        Assert.Equal(whileArmed, target.DelayedOperations);
    }

    /// <summary>
    /// Arming a fault that takes no delay clears the one before it.
    /// </summary>
    /// <remarks>
    /// 🔴 THE SAME CONTRACT THE CORRUPTION RANGE HAS, FOR THE SAME REASON. The port
    /// promises a second fault REPLACES the first. A delay left behind under write-error
    /// would make that device slow as well as refusing, which is a device doing something
    /// the report says nothing about. Unreachable today because a run injects once, and
    /// the contract is what has to be true rather than the current call pattern.
    /// </remarks>
    [Fact]
    public void ArmingAFaultThatTakesNoDelayClearsTheOneBefore()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1));
        target.Arm(FaultKind.WriteError, FaultParameters.None);

        Send(target, ReadOneBlock());

        Assert.Equal(0, target.DelayedOperations);
    }

    /// <summary>
    /// The wait is real, not just counted.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONLY TIMING ASSERTION HERE, AND IT CANNOT FLAKE IN THE DANGEROUS
    /// DIRECTION. A counter that was incremented without any waiting would satisfy every
    /// other test in this file while delivering a device that is not slow at all - the
    /// evidence would be a number with nothing behind it. Thread.Sleep never returns
    /// early, so the lower bound holds on any machine; a slow machine only ever makes
    /// this pass more comfortably.
    /// </remarks>
    [Fact]
    public void TheDelayIsSpentWaitingRatherThanOnlyCounted()
    {
        const int DelayMs = 200;

        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs));

        var clock = Stopwatch.StartNew();
        Send(target, ReadOneBlock());
        clock.Stop();

        Assert.True(
            clock.ElapsedMilliseconds >= DelayMs - 20,
            $"A {DelayMs} ms delay took {clock.ElapsedMilliseconds} ms, so nothing waited.");
        Assert.Equal(1, target.DelayedOperations);
    }

    /// <summary>Every data operation is held back, not only the first.</summary>
    /// <remarks>
    /// A fault whose shape in the catalogue is a PERIOD holds until it is lifted. One
    /// that fired once would be a moment shaped fault under a period shaped name, and the
    /// report would not tell them apart.
    /// </remarks>
    [Fact]
    public void EveryDataOperationIsHeldBackWhileTheFaultIsArmed()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1));

        Send(target, ReadOneBlock());
        Send(target, ReadOneBlock());
        Send(target, ReadOneBlock());

        Assert.Equal(3, target.DelayedOperations);
    }

    /// <summary>
    /// A command is judged by the fault armed when it arrived, even if a switch lands while
    /// it is held back.
    /// </summary>
    /// <remarks>
    /// 🔴 R01c, ADR-58: a command reads the armed fault ONCE. The write below is held back by
    /// latency, and write-error is armed from another thread while it sleeps. Read once, the
    /// write is served - the device was slow when the command arrived and it finishes as
    /// such. Read again after the sleep, it would be refused by a fault that was not armed
    /// when it came in, judged by a kind and a frequency that could belong to two different
    /// steps - the mixture the single read exists to prevent.
    ///
    /// ⚠️ THE ONE TIMING DEPENDENCE IS GENEROUS AND CHECKED: the switch lands a tenth of a
    /// second into a one second hold, and the test asserts the hold had not ended by then -
    /// otherwise it would prove nothing and says so.
    /// </remarks>
    [Fact]
    public async Task ACommandIsJudgedByTheFaultArmedWhenItArrived()
    {
        byte[] writeOneBlock = [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0];
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.Latency, new FaultParameters(DelayMs: 1000));

        Task<SCSIStatusCodeName> held = Task.Run(
            () => target.ExecuteCommand(writeOneBlock, new LUNStructure(0), new byte[SectorBytes], out _),
            TestContext.Current.CancellationToken);

        await Task.Delay(100, TestContext.Current.CancellationToken);
        target.Arm(FaultKind.WriteError, FaultParameters.None);
        Assert.False(held.IsCompleted, "The held write finished before the switch landed, so this proves nothing.");

        Assert.Equal(SCSIStatusCodeName.Good, await held);
        Assert.Equal(0, target.RefusedOperations);
    }
}
