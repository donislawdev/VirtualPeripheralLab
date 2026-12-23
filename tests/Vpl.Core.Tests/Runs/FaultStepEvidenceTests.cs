using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Each timeline step judged on its own period - the source of faultsInjected.
/// </summary>
/// <remarks>
/// 🔴 THESE ARE THE CASES THE OLD ARITHMETIC GOT WRONG - ADR-59, R08, OBS-79. faultsInjected was
/// 0 or 1, judged on the whole run's counters, so three working steps reported one, a step of
/// the same kind as an earlier one inherited its refusals, and a step switched at the same byte
/// as the next one borrowed its neighbour's effect. Every finding is a pure function of recorded
/// numbers, so no device is needed (architecture 5).
///
/// ⚠️ WHAT THIS DOES NOT SHOW: that the executor records those numbers at the right moments -
/// that is FaultSwitchboardTests - nor that the run calls the close once the application has
/// ended, which only a run on the test machine shows (ADR-33).
/// </remarks>
public sealed class FaultStepEvidenceTests
{
    /// <remarks>The name is only carried, never judged, so the kind's own spelling is enough here.</remarks>
    private static TimelineStep Step(FaultKind kind, long thresholdBytes) =>
        TimelineStep.Carriable(
            kind.ToString(), kind, FaultParameters.None, FaultFrequency.Always,
            thresholdBytes == 0 ? FaultTrigger.AtStart : FaultTrigger.AfterBytesWritten(thresholdBytes));

    private static TimelineStep Refused(long thresholdBytes) =>
        TimelineStep.Refused("write-eror", FaultTrigger.AfterBytesWritten(thresholdBytes), ["error.timeline.unknownFault"]);

    private static FaultCounters Counted(long served = 0, long refused = 0, long delayed = 0, long altered = 0) =>
        new(served, refused, altered, delayed, 0, 0, 0, 0, 0);

    private static ClosedEvidence Closed(
        FaultCounters atClose,
        long bytesWritten,
        long[] firedAt,
        FaultCounters[] atSwitch,
        bool mediumProtected = false,
        string? problem = null) =>
        new(atClose, bytesWritten, firedAt, atSwitch, new FaultStateReading(mediumProtected), problem);

    /// <summary>The signature preset, every step working, counts three - not one.</summary>
    /// <remarks>
    /// 🔴 THE NUMBERS ARE THE PRESET RUN OF W13 ON THE TEST MACHINE (preset, new binary): latency
    /// from 1 051 648, write-error from 4 000 768, write-protect from 8 651 264, medium held read
    /// only. That run reported faultsInjected 1 of 3 and exit code 12.
    /// </remarks>
    [Fact]
    public void EveryStepOfThePresetThatWorkedCounts()
    {
        IReadOnlyList<TimelineStep> timeline =
        [
            Step(FaultKind.Latency, 1_000_000),
            Step(FaultKind.WriteError, 4_000_000),
            Step(FaultKind.WriteProtect, 8_000_000),
        ];

        ClosedEvidence closed = Closed(
            Counted(served: 990, refused: 82, delayed: 300),
            8_651_264,
            [1_051_648, 4_000_768, 8_651_264],
            [Counted(served: 20), Counted(served: 320, delayed: 300), Counted(served: 900, refused: 82, delayed: 300)],
            mediumProtected: true);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        Assert.All(steps, step => Assert.Equal(FaultStepFinding.TookEffect, step.Finding));
        Assert.Equal(3, steps.Count(step => step.TookEffect));
        Assert.Equal(new[] { 1, 2, 3 }, steps.Select(step => step.Step));
        Assert.Equal(Counted(served: 300, delayed: 300), steps[0].Counters);
        Assert.Equal(Counted(served: 580, refused: 82), steps[1].Counters);
    }

    /// <summary>A step of the same kind as an earlier one does not inherit its refusals.</summary>
    [Fact]
    public void AStepDoesNotInheritAnEarlierStepsRefusals()
    {
        IReadOnlyList<TimelineStep> timeline =
        [
            Step(FaultKind.WriteError, 100),
            Step(FaultKind.WriteError, 200),
        ];

        // Every refusal happened in the first step's period. On the whole run's counters the
        // second step would read as having refused fifty.
        ClosedEvidence closed = Closed(
            Counted(served: 30, refused: 50),
            300,
            [150, 250],
            [Counted(), Counted(served: 10, refused: 50)]);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        Assert.Equal(FaultStepFinding.TookEffect, steps[0].Finding);
        Assert.Equal(FaultStepFinding.NoEffect, steps[1].Finding);
        Assert.Equal(0, steps[1].Counters.RefusedOperations);
    }

    /// <summary>A step replaced at the same moment it switched did not take effect, and says why.</summary>
    /// <remarks>
    /// 🔴 OBS-73 VARIANT (b) FALLS OUT OF THIS. The system's own writes crossed both thresholds
    /// before the application started, both steps switched at load, and the first one never met
    /// an operation.
    /// </remarks>
    [Fact]
    public void AStepReplacedBeforeAnyOperationIsNamedForIt()
    {
        IReadOnlyList<TimelineStep> timeline =
        [
            Step(FaultKind.Latency, 1_000_000),
            Step(FaultKind.WriteError, 4_000_000),
        ];

        ClosedEvidence closed = Closed(
            Counted(served: 500, refused: 7),
            45_000_000,
            [45_000_000, 45_000_000],
            [Counted(served: 400), Counted(served: 400)]);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        Assert.Equal(FaultStepFinding.ReplacedBeforeAnyOperation, steps[0].Finding);
        Assert.Equal(FaultStepFinding.TookEffect, steps[1].Finding);
    }

    /// <summary>The last step with no operation in its period had no effect - it was not replaced.</summary>
    [Fact]
    public void TheLastStepWithNoOperationHadNoEffect()
    {
        ClosedEvidence closed = Closed(Counted(served: 10), 200, [150], [Counted(served: 10)]);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge([Step(FaultKind.Latency, 100)], closed);

        Assert.Equal(FaultStepFinding.NoEffect, steps[0].Finding);
    }

    /// <summary>A step that never switched says whether its threshold was reached.</summary>
    /// <remarks>
    /// Two reasons with opposite repairs: the application wrote less than the file expected, or
    /// the switch was due and did not complete - a system call that failed, or one still out when
    /// the evidence closed.
    /// </remarks>
    [Theory]
    [InlineData(7_500_000L, FaultStepFinding.ThresholdNotReached)]
    [InlineData(8_200_000L, FaultStepFinding.SwitchNotCompleted)]
    [InlineData(8_000_000L, FaultStepFinding.SwitchNotCompleted)]
    public void AStepThatNeverSwitchedSaysWhetherItsThresholdWasReached(long bytesWritten, FaultStepFinding expected)
    {
        IReadOnlyList<TimelineStep> timeline =
        [
            Step(FaultKind.Latency, 1_000_000),
            Step(FaultKind.WriteProtect, 8_000_000),
        ];

        ClosedEvidence closed = Closed(
            Counted(served: 100, delayed: 90), bytesWritten, [1_000_100, -1], [Counted(served: 10), default]);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        Assert.Equal(FaultStepFinding.TookEffect, steps[0].Finding);
        Assert.Equal(expected, steps[1].Finding);
        Assert.Null(steps[1].FiredAtBytes);
    }

    /// <summary>write-protect is judged by the state of the medium, as it always was.</summary>
    [Theory]
    [InlineData(true, FaultStepFinding.TookEffect)]
    [InlineData(false, FaultStepFinding.NoEffect)]
    public void WriteProtectIsJudgedByTheMediumsState(bool mediumProtected, FaultStepFinding expected)
    {
        ClosedEvidence closed = Closed(Counted(served: 3), 60_000, [54_784], [Counted(served: 3)], mediumProtected);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge([Step(FaultKind.WriteProtect, 0)], closed);

        Assert.Equal(expected, steps[0].Finding);
    }

    /// <summary>A refused step is in the list, numbered as a person reads the file, and never injected.</summary>
    [Fact]
    public void ARefusedStepKeepsItsPlaceAndItsNumber()
    {
        IReadOnlyList<TimelineStep> timeline =
        [
            Refused(100),
            Step(FaultKind.WriteError, 200),
        ];

        // The schedule holds one entry: the carriable second step.
        ClosedEvidence closed = Closed(Counted(refused: 4), 300, [250], [Counted()]);

        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        Assert.Equal(FaultStepFinding.RefusedByReader, steps[0].Finding);
        Assert.Equal(1, steps[0].Step);
        Assert.Equal(2, steps[1].Step);
        Assert.Equal(FaultStepFinding.TookEffect, steps[1].Finding);
        Assert.Equal(250, steps[1].FiredAtBytes);
    }

    /// <summary>Without a device every carriable step says so, and none is injected.</summary>
    [Fact]
    public void WithoutADeviceEveryCarriableStepSaysSo()
    {
        IReadOnlyList<FaultStepEvidence> steps =
            FaultStepEvidence.Judge([Refused(100), Step(FaultKind.Latency, 200)], evidence: null);

        Assert.Equal(new[] { FaultStepFinding.RefusedByReader, FaultStepFinding.NoDevice }, steps.Select(step => step.Finding));
        Assert.DoesNotContain(steps, step => step.TookEffect);
    }

    /// <summary>A device that never received the schedule says so, not "no device".</summary>
    [Fact]
    public void ADeviceThatNeverReceivedTheScheduleSaysSo()
    {
        IReadOnlyList<FaultStepEvidence> steps =
            FaultStepEvidence.Judge([Step(FaultKind.WriteError, 100)], ClosedEvidence.Nothing);

        Assert.Equal(FaultStepFinding.NotArmed, steps[0].Finding);
    }

    /// <summary>The difference of two snapshots is what happened between them.</summary>
    [Fact]
    public void TheDifferenceOfTwoSnapshotsIsWhatHappenedBetween()
    {
        var earlier = new FaultCounters(1, 2, 3, 4, 5, 6, 7, 8, 9);
        var later = new FaultCounters(11, 12, 13, 14, 15, 16, 17, 18, 19);

        Assert.Equal(new FaultCounters(10, 10, 10, 10, 10, 10, 10, 10, 10), later.Since(earlier));
        Assert.True(Counted(refused: 1).AnyOperation);
        Assert.False(default(FaultCounters).AnyOperation);
    }
}
