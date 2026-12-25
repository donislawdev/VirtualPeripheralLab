using System.Collections.Concurrent;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The one owner of every switch, and the interleavings it exists to close.
/// </summary>
/// <remarks>
/// 🔴 EVERY RACE HERE IS PUT EXACTLY WHERE IT HURTS, NOT HOPED FOR - W13, ADR-58. Arming is
/// a callback, so a test blocks inside it while the switchboard holds its lock, and sends a
/// second thread at the switchboard in that moment. Without the lock the second thread gets
/// in and its arming finishes first. With it, the second thread waits and the order of the
/// armings is the order of the schedule. A stress test would find the same defect only
/// sometimes, and a mutation removing the lock would survive at random.
///
/// ⚠️ WHAT THIS DOES NOT SHOW: that the library serves commands on one thread, which is a
/// reading of its code (ADR-58), nor anything about the real arming of a device - that is
/// ScheduledFaultTargetTests and DeferredArmingTargetTests.
/// </remarks>
public sealed class FaultSwitchboardTests
{
    /// <summary>How long a blocked arming is allowed to wait before the test calls it stuck.</summary>
    /// <remarks>
    /// Every wait of this length ends on a signal, so a green run never spends it. Measured
    /// 2026-12-22: on a machine busy with other work a task from the pool took more than four
    /// seconds to start, and the test called a healthy switch stuck.
    /// </remarks>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>How long a thread that should be waiting is watched for not finishing.</summary>
    /// <remarks>
    /// A thread that gets past a lock it should wait on does so in microseconds, so a fifth
    /// of a second is a wide margin. The test then ends the wait deliberately, which is what
    /// proves the thread was there and blocked rather than not yet started.
    /// </remarks>
    private static readonly TimeSpan Watch = TimeSpan.FromMilliseconds(200);

    private static FaultScheduleEntry At(long thresholdBytes, FaultKind kind) =>
        new(thresholdBytes, kind, FaultParameters.None);

    /// <summary>A switchboard whose arming of one fault blocks until the test lets it go.</summary>
    private sealed class Rig
    {
        private readonly FaultKind? _blockOn;

        public Rig(FaultKind? blockOn, long bytesWritten = 0)
        {
            _blockOn = blockOn;
            BytesWritten = bytesWritten;
            Switchboard = new FaultSwitchboard(Arm, () => TimesTakenAway++, () => BytesWritten, () => Counters);
        }

        public FaultSwitchboard Switchboard { get; }

        /// <summary>How many times the switchboard took the device away.</summary>
        public int TimesTakenAway { get; private set; }

        /// <summary>What the device's byte count answers when the switchboard asks.</summary>
        public long BytesWritten { get; set; }

        /// <summary>What the device's counters answer when the switchboard asks.</summary>
        public FaultCounters Counters { get; set; }

        /// <summary>What arming does to the counters, so a test can tell "before" from "after" it.</summary>
        public Func<FaultCounters, FaultCounters> ArmingChanges { get; set; } = counters => counters;

        /// <summary>The faults armed, in the order their arming FINISHED.</summary>
        public ConcurrentQueue<FaultKind> Armed { get; } = new();

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        private bool Arm(FaultScheduleEntry entry)
        {
            if (entry.Kind == _blockOn && !Entered.IsSet)
            {
                Entered.Set();
                Assert.True(Release.Wait(Patience), "The test never released the blocked arming.");
            }

            Counters = ArmingChanges(Counters);
            Armed.Enqueue(entry.Kind);
            return true;
        }
    }

    private static FaultCounters Served(long operations) =>
        new(operations, 0, 0, 0, 0, 0, 0, 0, 0);

    private static async Task<bool> Settled(Task task, TimeSpan within)
    {
        Task first = await Task.WhenAny(task, Task.Delay(within, TestContext.Current.CancellationToken));
        return first == task;
    }

    /// <summary>
    /// A write crossing the next threshold waits for the switch in progress, and the two
    /// armings land in the order the schedule wrote them.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS R01a. Until W13 the second thread took the next entry while the first was
    /// still on its way to arming the earlier one, armed it, and was then overwritten by the
    /// older fault coming back - the device ending up as a step the scenario had already
    /// moved past, with both steps reported as fired.
    /// </remarks>
    [Fact]
    public async Task ACrossingWaitsForTheSwitchInProgressAndTheOrderHolds()
    {
        var rig = new Rig(blockOn: FaultKind.Latency);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.Latency), At(200, FaultKind.WriteError)]));

        Task first = Task.Run(() => rig.Switchboard.Advance(150), TestContext.Current.CancellationToken);
        Assert.True(rig.Entered.Wait(Patience, TestContext.Current.CancellationToken), "The first switch never reached its arming.");

        Task second = Task.Run(() => rig.Switchboard.Advance(250), TestContext.Current.CancellationToken);

        Assert.False(await Settled(second, Watch), "The second crossing did not wait for the switch in progress.");

        rig.Release.Set();

        Assert.True(await Settled(Task.WhenAll(first, second), Patience), "The switches never finished.");
        Assert.Equal(new[] { FaultKind.Latency, FaultKind.WriteError }, rig.Armed.ToArray());
        Assert.Equal(new long[] { 150, 250 }, rig.Switchboard.ReadFiredAtBytes());
        Assert.True(rig.Switchboard.IsExhausted);
    }

    /// <summary>Stopping during a switch leaves the device behaving as no fault.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE RACE THE AUDIT DID NOT HAVE (U4 in the W13 analysis). Disarm silenced the
    /// schedule with two plain writes, so a switch that had already taken its entry armed it
    /// after the teardown's own clearing - latency during a dismount and a logout, or a
    /// fault on a device the run had finished reporting on.
    /// </remarks>
    [Fact]
    public async Task StoppingDuringASwitchLeavesNoFaultBehind()
    {
        var rig = new Rig(blockOn: FaultKind.Latency);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.Latency)]));

        Task crossing = Task.Run(() => rig.Switchboard.Advance(150), TestContext.Current.CancellationToken);
        Assert.True(rig.Entered.Wait(Patience, TestContext.Current.CancellationToken), "The switch never reached its arming.");

        Task stopping = Task.Run(rig.Switchboard.Stop, TestContext.Current.CancellationToken);

        Assert.False(await Settled(stopping, Watch), "Stopping did not wait for the switch in progress.");

        rig.Release.Set();

        Assert.True(await Settled(Task.WhenAll(crossing, stopping), Patience), "The switch or the stop never finished.");
        Assert.Equal(new[] { FaultKind.Latency, FaultKind.None }, rig.Armed.ToArray());
    }

    /// <summary>A fault armed by hand waits for a switch in progress, like any switch.</summary>
    [Fact]
    public async Task ArmingByHandWaitsForASwitchInProgress()
    {
        var rig = new Rig(blockOn: FaultKind.Latency);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.Latency)]));

        Task crossing = Task.Run(() => rig.Switchboard.Advance(150), TestContext.Current.CancellationToken);
        Assert.True(rig.Entered.Wait(Patience, TestContext.Current.CancellationToken), "The switch never reached its arming.");

        Task byHand = Task.Run(
            () => rig.Switchboard.ArmDirectly(At(0, FaultKind.WriteError)),
            TestContext.Current.CancellationToken);

        Assert.False(await Settled(byHand, Watch), "Arming by hand did not wait for the switch in progress.");

        rig.Release.Set();

        Assert.True(await Settled(Task.WhenAll(crossing, byHand), Patience), "The armings never finished.");
        Assert.Equal(new[] { FaultKind.Latency, FaultKind.WriteError }, rig.Armed.ToArray());
    }

    /// <summary>While a switch waits for its system call, the threshold says "never again".</summary>
    /// <remarks>
    /// 🔴 TWO REASONS, AND THE SECOND ONE IS NEW IN W13. The pause of ADR-51 keeps any later
    /// entry from arming while the call is out. And since the lock is taken whenever a write
    /// is past the threshold, a threshold left at the waiting entry's own value would send
    /// every following write into the lock for nothing - the hot path paying per command for
    /// a switch that happens once.
    /// </remarks>
    [Fact]
    public void WhileASwitchWaitsTheThresholdIsNeverAgain()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteProtect)]));

        Assert.Equal(100, rig.Switchboard.NextThreshold);

        rig.Switchboard.Advance(150);

        Assert.True(rig.Switchboard.DeferredArmingIsDue);
        Assert.Equal(long.MaxValue, rig.Switchboard.NextThreshold);
        Assert.Empty(rig.Armed);
    }

    /// <summary>A schedule loaded after a stop runs, instead of inheriting the stop.</summary>
    [Fact]
    public void LoadingAgainForgetsHowTheLastScheduleEnded()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError)]));
        rig.Switchboard.Stop();

        rig.Switchboard.Load(FaultSchedule.Of([At(0, FaultKind.Latency)]));

        Assert.Equal(new[] { FaultKind.None, FaultKind.Latency }, rig.Armed.ToArray());
        Assert.Equal(new long[] { 0 }, rig.Switchboard.ReadFiredAtBytes());
    }

    /// <summary>A write that crosses nothing arms nothing and leaves the threshold where it was.</summary>
    [Fact]
    public void AWriteBelowTheThresholdChangesNothing()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError)]));

        rig.Switchboard.Advance(99);

        Assert.Empty(rig.Armed);
        Assert.Equal(100, rig.Switchboard.NextThreshold);
        Assert.Equal(new long[] { -1 }, rig.Switchboard.ReadFiredAtBytes());
    }

    /// <summary>Each switch records the device's counters as they stood just before its arming.</summary>
    /// <remarks>
    /// 🔴 BEFORE, NOT AFTER - ADR-59. Everything the device did up to the switch belongs to the
    /// step being replaced, so a snapshot taken after the arming would hand the new step
    /// whatever the arming itself moved - a write back cache dropped, for one. The rig's arming
    /// adds a thousand served operations to make the two moments impossible to confuse.
    /// </remarks>
    [Fact]
    public void EachSwitchRecordsTheCountersBeforeItsArming()
    {
        var rig = new Rig(blockOn: null) { ArmingChanges = counters => counters with { ServedOperations = counters.ServedOperations + 1000 } };
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError), At(200, FaultKind.Latency)]));

        rig.Counters = Served(5);
        rig.Switchboard.Advance(150);

        rig.Counters = Served(1012);
        rig.Switchboard.Advance(250);

        SwitchboardRecord record = rig.Switchboard.Close();

        Assert.Equal(new[] { Served(5), Served(1012) }, record.CountersAtSwitch);
        Assert.Equal(new long[] { 150, 250 }, record.FiredAtBytes);
    }

    /// <summary>A deferred switch records its counters when its call comes back, like any switch.</summary>
    [Fact]
    public void ADeferredSwitchRecordsItsCountersWhenItFinishes()
    {
        var rig = new Rig(blockOn: null) { ArmingChanges = counters => counters with { ServedOperations = counters.ServedOperations + 1000 } };
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteProtect)]));
        rig.Switchboard.Advance(150);

        rig.Counters = Served(40);
        rig.BytesWritten = 2_300_000;
        rig.Switchboard.CompleteDeferredArming(armed: true);

        SwitchboardRecord record = rig.Switchboard.Close();

        Assert.Equal(new[] { Served(40) }, record.CountersAtSwitch);
        Assert.Equal(new long[] { 2_300_000 }, record.FiredAtBytes);
    }

    /// <summary>Closing stops the schedule, and the record it hands back does not move after.</summary>
    /// <remarks>
    /// 🔴 THIS IS R09 - ADR-59. A threshold crossed after the evidence closed - the system writing
    /// once the application has ended - switches nothing and changes nothing in what the run
    /// reports. The counters in the record are read AFTER the stop's arming of None, which is the
    /// moment the last period ended.
    /// </remarks>
    [Fact]
    public void ClosingStopsTheScheduleAndTheRecordStaysAsItWas()
    {
        var rig = new Rig(blockOn: null) { ArmingChanges = counters => counters with { ServedOperations = counters.ServedOperations + 1 } };
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError), At(200, FaultKind.Latency)]));
        rig.Switchboard.Advance(150);

        SwitchboardRecord record = rig.Switchboard.Close();
        rig.Switchboard.Advance(250);

        Assert.Equal(new[] { FaultKind.WriteError, FaultKind.None }, rig.Armed.ToArray());
        Assert.Equal(new long[] { 150, -1 }, record.FiredAtBytes);
        Assert.Equal(new long[] { 150, -1 }, rig.Switchboard.ReadFiredAtBytes());
        Assert.Equal(Served(2), record.Counters);
    }

    /// <summary>A system call coming back after the evidence closed switches nothing.</summary>
    [Fact]
    public void ADeferredSwitchFinishingAfterTheCloseIsNotRecorded()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteProtect)]));
        rig.Switchboard.Advance(150);

        SwitchboardRecord record = rig.Switchboard.Close();
        rig.Switchboard.CompleteDeferredArming(armed: true);

        Assert.Equal(new[] { FaultKind.None }, rig.Armed.ToArray());
        Assert.Equal(new long[] { -1 }, record.FiredAtBytes);
        Assert.Equal(new long[] { -1 }, rig.Switchboard.ReadFiredAtBytes());
    }

    /// <summary>The switch positions handed out are a copy, not the array the switchboard writes.</summary>
    [Fact]
    public void TheSwitchPositionsHandedOutDoNotChangeUnderTheReader()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError)]));

        IReadOnlyList<long> seen = rig.Switchboard.ReadFiredAtBytes();
        rig.Switchboard.Advance(150);

        Assert.Equal(new long[] { -1 }, seen);
        Assert.Equal(new long[] { 150 }, rig.Switchboard.ReadFiredAtBytes());
    }

    /// <summary>A person who changes their mind about what waits keeps what acts now.</summary>
    [Fact]
    public void CallingOffStopsWhatWaitsAndLeavesWhatActs()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteError), At(200, FaultKind.Latency)]));
        rig.Switchboard.Advance(150);
        Assert.Equal(FaultKind.Latency, rig.Switchboard.WaitingEntry?.Kind);

        rig.Switchboard.CallOff();
        rig.Switchboard.Advance(250);

        Assert.Equal(new[] { FaultKind.WriteError }, rig.Armed.ToArray());
        Assert.Null(rig.Switchboard.WaitingEntry);
        Assert.False(rig.Switchboard.WaitForDeferredArming());
    }

    /// <summary>A system call that comes back after the calling off arms nothing, and the next schedule still works.</summary>
    [Fact]
    public void ASwitchUnderWayWhenItIsCalledOffArmsNothing()
    {
        var rig = new Rig(blockOn: null);
        rig.Switchboard.Load(FaultSchedule.Of([At(100, FaultKind.WriteProtect)]));
        rig.Switchboard.Advance(150);
        Assert.Equal(FaultKind.WriteProtect, rig.Switchboard.WaitingEntry?.Kind);

        rig.Switchboard.CallOff();
        rig.Switchboard.CompleteDeferredArming(armed: true);
        Assert.Empty(rig.Armed);

        rig.Switchboard.Load(FaultSchedule.Of([At(0, FaultKind.Latency)]));
        Assert.Equal(new[] { FaultKind.Latency }, rig.Armed.ToArray());
    }
}
