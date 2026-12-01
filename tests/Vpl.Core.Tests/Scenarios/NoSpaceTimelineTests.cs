using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// What the timeline reader makes of a no-space step - ADR-65 point 6.
/// </summary>
/// <remarks>
/// 🔴 THE FIRST FAULT WHOSE STEP DEPENDS ON THE DEVICE BLOCK, so half of these tests build a
/// device beside the timeline. A no-space step on a device with no file system has nothing to
/// fill, and one asking for more free space than the device holds asks for nothing - both are
/// refused when the scenario is read, not discovered at arming with an application running.
/// </remarks>
public sealed class NoSpaceTimelineTests
{
    private const long DeviceSize = 67108864;

    private static DocumentMap Scenario(string? fileSystem, string? sizeBytes, params DocumentNode[] steps)
    {
        var device = new List<DocumentField>();

        if (sizeBytes is not null)
        {
            device.Add(DocumentField.Of("sizeBytes", sizeBytes));
        }

        if (fileSystem is not null)
        {
            device.Add(DocumentField.Of("fileSystem", fileSystem));
        }

        return DocumentMap.Of(
            new DocumentField("device", DocumentMap.Of([.. device])),
            new DocumentField("timeline", DocumentSequence.Of(steps)));
    }

    private static DocumentMap OnExFat(params DocumentNode[] steps) =>
        Scenario("exFAT", DeviceSize.ToString(CultureInfo.InvariantCulture), steps);

    private static DocumentField At(long thresholdBytes) =>
        new("on", DocumentMap.Of(DocumentField.Of(
            "bytesWritten", thresholdBytes.ToString(CultureInfo.InvariantCulture))));

    private static DocumentMap NoSpace(params DocumentField[] more) =>
        DocumentMap.Of([At(1048576), DocumentField.Of("apply", "no-space"), .. more]);

    private static DocumentField With(params DocumentField[] parameters) =>
        new("with", DocumentMap.Of(parameters));

    [Fact]
    public void LeavingFreeBytesOutAsksForAFullVolume()
    {
        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace())));

        Assert.True(step.IsCarriable, string.Join(", ", step.RefusalKeys));
        Assert.Equal(FaultKind.NoSpace, step.Kind);
        Assert.Equal(0, step.Parameters.FreeBytes);
    }

    [Fact]
    public void FreeBytesTravelsToTheSchedule()
    {
        IReadOnlyList<TimelineStep> steps = Timeline.Read(OnExFat(NoSpace(With(DocumentField.Of("freeBytes", "1060921")))));

        FaultScheduleEntry entry = Assert.Single(Timeline.ScheduleFor(steps, seed: 1).Entries);

        Assert.Equal(FaultKind.NoSpace, entry.Kind);
        Assert.Equal(1060921, entry.Parameters.FreeBytes);
        Assert.Equal(0, entry.Parameters.DelayMs);
        Assert.Equal(1048576, entry.ThresholdBytes);
    }

    /// <summary>Both ends of the range are allowed, and one byte past either is not.</summary>
    [Theory]
    [InlineData("0", true)]
    [InlineData("67108864", true)]
    [InlineData("-1", false)]
    [InlineData("67108865", false)]
    [InlineData("99999999999999999999", false)]
    public void FreeBytesRunsFromZeroToTheDeviceSize(string freeBytes, bool carriable)
    {
        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace(With(DocumentField.Of("freeBytes", freeBytes))))));

        Assert.Equal(carriable, step.IsCarriable);

        if (!carriable)
        {
            // A number too large for the field is a SIZE, never "not a whole number".
            Assert.Equal(new[] { TimelineRefusalKeys.FreeBytesOutOfRange }, step.RefusalKeys);
        }
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1e6")]
    [InlineData("lots")]
    public void FreeBytesThatIsNotAWholeNumberIsRefusedAsOne(string freeBytes)
    {
        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace(With(DocumentField.Of("freeBytes", freeBytes))))));

        Assert.Equal(new[] { TimelineRefusalKeys.FreeBytesIsNotAWholeNumber }, step.RefusalKeys);
    }

    /// <summary>A size the device block does not give leaves only the sign to judge.</summary>
    /// <remarks>
    /// Such a device cannot be created, and that is refused in the device block's own words.
    /// Refusing the step as well would answer one missing field with a complaint about another.
    /// </remarks>
    [Fact]
    public void WithNoKnownSizeOnlyTheSignIsJudged()
    {
        TimelineStep step = Assert.Single(Timeline.Read(
            Scenario("exFAT", sizeBytes: null, NoSpace(With(DocumentField.Of("freeBytes", "999999999999"))))));

        Assert.True(step.IsCarriable, string.Join(", ", step.RefusalKeys));
    }

    /// <summary>The block is as closed as latency's: a key it does not take refuses the step.</summary>
    [Fact]
    public void AParameterNoSpaceDoesNotTakeRefusesTheStep()
    {
        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace(With(
            DocumentField.Of("freeBytes", "0"), DocumentField.Of("delayMs", "250"))))));

        Assert.Equal(new[] { TimelineRefusalKeys.ParameterNotSupported }, step.RefusalKeys);
    }

    [Fact]
    public void AWithBlockThatIsNotAMappingIsRefused()
    {
        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace(DocumentField.Of("with", "0")))));

        Assert.Equal(new[] { TimelineRefusalKeys.ParametersAreNotAMapping }, step.RefusalKeys);
    }

    /// <summary>freeBytes belongs to no-space and to no other fault.</summary>
    [Fact]
    public void FreeBytesOnAnotherFaultIsRefused()
    {
        DocumentMap latency = DocumentMap.Of(
            At(1048576),
            DocumentField.Of("apply", "latency"),
            With(DocumentField.Of("delayMs", "250"), DocumentField.Of("freeBytes", "0")));

        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(latency)));

        Assert.Equal(new[] { TimelineRefusalKeys.ParameterNotSupported }, step.RefusalKeys);
    }

    /// <summary>A device with no file system has no volume to fill.</summary>
    /// <remarks>
    /// RAW, a device block without fileSystem, and no device block at all are three ways of
    /// saying the same thing, and every one of them is refused with the sentence that names
    /// the line to change. exFAT is the positive control in the same table.
    /// </remarks>
    [Theory]
    [InlineData("RAW", true, false)]
    [InlineData(null, true, false)]
    [InlineData(null, false, false)]
    [InlineData("exFAT", true, true)]
    [InlineData("NTFS", true, true)]
    [InlineData("FAT32", true, true)]
    public void NoSpaceNeedsAFileSystemOnTheDevice(string? fileSystem, bool hasDeviceBlock, bool carriable)
    {
        DocumentMap document = hasDeviceBlock
            ? Scenario(fileSystem, DeviceSize.ToString(CultureInfo.InvariantCulture), NoSpace())
            : DocumentMap.Of(new DocumentField("timeline", DocumentSequence.Of(NoSpace())));

        TimelineStep step = Assert.Single(Timeline.Read(document));

        Assert.Equal(carriable, step.IsCarriable);

        if (!carriable)
        {
            Assert.Equal(new[] { TimelineRefusalKeys.FaultNeedsAFileSystem }, step.RefusalKeys);
        }
    }

    /// <summary>A fault that is a state of the volume takes no frequency.</summary>
    [Fact]
    public void AFrequencyOnNoSpaceIsRefused()
    {
        DocumentField frequency = new("modifiers", DocumentMap.Of(
            new DocumentField("frequency", DocumentMap.Of(DocumentField.Of("oneIn", "5")))));

        TimelineStep step = Assert.Single(Timeline.Read(OnExFat(NoSpace(frequency))));

        Assert.Equal(new[] { TimelineRefusalKeys.FrequencyNotApplicable }, step.RefusalKeys);
    }

    /// <summary>Nothing may follow no-space - ADR-65 point 4.</summary>
    [Fact]
    public void AStepAfterNoSpaceIsRefusedWithItsOwnReason()
    {
        DocumentMap later = DocumentMap.Of(At(2097152), DocumentField.Of("apply", "write-error"));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(OnExFat(NoSpace(), later));

        Assert.True(steps[0].IsCarriable, string.Join(", ", steps[0].RefusalKeys));
        Assert.Equal(new[] { TimelineRefusalKeys.StepAfterScheduleEnd }, steps[1].RefusalKeys);
    }

    /// <summary>A step before no-space runs, which is the order the signature preset uses.</summary>
    [Fact]
    public void AStepBeforeNoSpaceIsCarriedAndBothReachTheSchedule()
    {
        DocumentMap earlier = DocumentMap.Of(
            new DocumentField("on", DocumentMap.Of(DocumentField.Of("bytesWritten", "524288"))),
            DocumentField.Of("apply", "latency"),
            With(DocumentField.Of("delayMs", "250")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(OnExFat(earlier, NoSpace()));
        FaultSchedule schedule = Timeline.ScheduleFor(steps, seed: 1);

        Assert.Equal(
            new[] { FaultKind.Latency, FaultKind.NoSpace },
            schedule.Entries.Select(entry => entry.Kind).ToArray());
    }
}
