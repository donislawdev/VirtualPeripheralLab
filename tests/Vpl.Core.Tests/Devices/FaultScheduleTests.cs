using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// The invariant the executor's forward index depends on.
/// </summary>
/// <remarks>
/// 🔴 THE SCENARIO READER ALREADY REFUSES A BADLY ORDERED TIMELINE, WITH A MESSAGE THAT
/// NAMES THE STEP. This type guards the same property against a caller INSIDE the product
/// - a future run planner, a repro file reader, a test - because the executor walks the
/// list with a single index that only moves forward. Handed a schedule whose thresholds go
/// backwards it would apply the later entry and skip the earlier one silently, and nothing
/// downstream could tell that had happened.
///
/// So the failure here is a throw rather than a refusal: a person's mistake gets a
/// sentence, a caller's mistake gets a stack.
/// </remarks>
public sealed class FaultScheduleTests
{
    private static FaultScheduleEntry At(long thresholdBytes, FaultKind kind = FaultKind.WriteError) =>
        new(thresholdBytes, kind, FaultParameters.None);

    [Fact]
    public void AScheduleWithRisingThresholdsIsAccepted()
    {
        FaultSchedule schedule = FaultSchedule.Of([At(0), At(1000), At(4000)]);

        Assert.Equal(3, schedule.Entries.Count);
        Assert.True(schedule.StartsArmed);
        Assert.False(schedule.IsEmpty);
    }

    [Fact]
    public void AnEmptyScheduleIsEmptyAndArmsNothing()
    {
        FaultSchedule schedule = FaultSchedule.Of([]);

        Assert.True(schedule.IsEmpty);
        Assert.False(schedule.StartsArmed);
    }

    /// <summary>A schedule whose first switch waits does not claim to start armed.</summary>
    /// <remarks>
    /// The negative control for StartsArmed. Without it that property could return true
    /// for every non empty schedule and the reports would describe a device as armed from
    /// the first byte while it was waiting for a threshold.
    /// </remarks>
    [Fact]
    public void AScheduleWhoseFirstSwitchWaitsDoesNotStartArmed()
    {
        FaultSchedule schedule = FaultSchedule.Of([At(1000)]);

        Assert.False(schedule.StartsArmed);
        Assert.False(schedule.IsEmpty);
    }

    [Theory]
    [InlineData(1000, 1000)]
    [InlineData(4000, 1000)]
    [InlineData(0, 0)]
    public void AScheduleWhoseThresholdsDoNotAdvanceIsRejected(long first, long second)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => FaultSchedule.Of([At(first), At(second)]));

        Assert.Contains("strictly increase", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANegativeThresholdIsRejected()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => FaultSchedule.Of([At(-1)]));

        Assert.Contains("may not be negative", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>Nothing may follow write-protect, whatever it is.</summary>
    /// <remarks>
    /// 🔴 THE TYPE'S HALF OF ADR-58, behind the reader's refusal. A schedule built by hand
    /// with a step after write-protect would reach an executor that could fire that step
    /// only inside the system call protecting the medium - and then call it active on a
    /// disk still read only. Every kind is tried after it, write-protect included, so a
    /// second protection is refused for the same reason as anything else.
    /// </remarks>
    [Theory]
    [InlineData(FaultKind.WriteError)]
    [InlineData(FaultKind.Latency)]
    [InlineData(FaultKind.SilentCorruption)]
    [InlineData(FaultKind.UnflushedWriteCache)]
    [InlineData(FaultKind.WriteProtect)]
    public void NothingMayFollowWriteProtect(FaultKind after)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => FaultSchedule.Of([At(1000, FaultKind.WriteProtect), At(2000, after)]));

        Assert.Contains("ends the schedule", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>write-protect last, after anything, is a schedule like any other.</summary>
    /// <remarks>The shape of the signature preset, and the negative control for the theory above.</remarks>
    [Fact]
    public void WriteProtectLastIsAccepted()
    {
        FaultSchedule schedule = FaultSchedule.Of([
            At(1000, FaultKind.Latency),
            At(4000, FaultKind.WriteError),
            At(8000, FaultKind.WriteProtect),
        ]);

        Assert.Equal(3, schedule.Entries.Count);
    }

    /// <summary>
    /// The schedule keeps its own copy of the entries it was handed.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONE THING A "READ ONLY LIST" DOES NOT PROMISE. The caller may still hold the
    /// underlying list and mutate it afterwards - and the executor reads this on the hot
    /// path, where a schedule changing under it would switch faults at moments nothing
    /// recorded. ADR-48 calls the schedule immutable. This is what makes that true rather
    /// than merely written down.
    /// </remarks>
    [Fact]
    public void TheScheduleDoesNotSeeLaterChangesToTheListItWasGiven()
    {
        var entries = new List<FaultScheduleEntry> { At(0), At(1000) };

        FaultSchedule schedule = FaultSchedule.Of(entries);
        entries.Add(At(2000));
        entries[0] = At(0, FaultKind.SilentCorruption);

        Assert.Equal(2, schedule.Entries.Count);
        Assert.Equal(FaultKind.WriteError, schedule.Entries[0].Kind);
    }
}
