using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// What the timeline asks for, against what this version can carry out.
/// </summary>
/// <remarks>
/// 🔴 THE REFUSALS CARRY THE WEIGHT HERE. A reader that recognised write-error and
/// shrugged at the rest of the step would build a device refusing EVERY write from
/// the start, while the scenario asked for one write in five after 4 MB. Same name,
/// different experiment, and nothing anywhere saying so.
/// </remarks>
public sealed class TimelineTests
{
    private static DocumentMap Step(params DocumentField[] fields) => DocumentMap.Of(fields);

    private static DocumentMap WithTimeline(params DocumentNode[] steps) =>
        DocumentMap.Of(new DocumentField("timeline", DocumentSequence.Of(steps)));

    private static DocumentField StartTrigger() =>
        new("on", DocumentMap.Of(DocumentField.Of("start", "true")));

    [Fact]
    public void AFaultThisVersionInjectsAtStartIsCarriable()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        TimelineStep only = Assert.Single(steps);
        Assert.True(only.IsCarriable);
        Assert.Equal(FaultKind.WriteError, only.Kind);
        Assert.Equal("write-error", only.FaultName);
    }

    /// <summary>
    /// The step the signature scenario actually carries, and it trips three blockers
    /// at once. Reporting one of them would send somebody through three runs to learn
    /// what one run can say.
    /// </summary>
    [Fact]
    public void TheSignatureScenarioStepNamesEveryBlockerAtOnce()
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of("bytesWritten", "4000000"))),
                DocumentField.Of("apply", "write-error"),
                new DocumentField("modifiers", DocumentMap.Of(
                    new DocumentField("frequency", DocumentMap.Of(DocumentField.Of("oneIn", "5")))))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ModifiersNotSupported, only.RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);

        // The fault itself is one we know, so THAT must not be among the complaints -
        // otherwise the message would send somebody hunting a typo they did not make.
        Assert.DoesNotContain(TimelineRefusalKeys.FaultNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void AFaultThisVersionCannotInjectIsNamedAsSuch()
    {
        // A real catalogue entry, and one that stays out of reach until there is a way
        // to control when the cache is flushed. It was silent-corruption here until
        // that fault became injectable - the assertion had to move to a name still in
        // the gap, because the property is "the gap is refused", not "this name is".
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "unflushed-write-cache")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.FaultNotSupported, only.RefusalKeys);

        // The name the scenario used survives the refusal. A report quoting an enum
        // value would be quoting something the author never wrote.
        Assert.Equal("unflushed-write-cache", only.FaultName);
    }

    /// <summary>
    /// The second injectable fault is carriable at start, and carries its OWN kind.
    /// </summary>
    /// <remarks>
    /// The kind is asserted rather than just carriability, because a step that reads as
    /// runnable while naming the wrong fault would arm write-error for a scenario
    /// asking for silent-corruption - a device refusing every write where the author
    /// asked for one that quietly returns wrong bytes.
    /// </remarks>
    [Fact]
    public void SilentCorruptionAtStartIsCarriableAndKeepsItsOwnKind()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "silent-corruption")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(
            only.IsCarriable,
            "Refused for: " + string.Join(", ", only.RefusalKeys));
        Assert.Equal(FaultKind.SilentCorruption, only.Kind);
    }

    [Theory]
    [InlineData("bytesWritten", "1000")]
    [InlineData("bytesRead", "1000")]
    [InlineData("afterMs", "500")]
    [InlineData("processExited", "true")]
    public void EveryTriggerBesidesStartIsRefused(string trigger, string value)
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of(trigger, value))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void AStepWithNoTriggerAtAllIsRefusedRatherThanTreatedAsStart()
    {
        // Silence is not consent here. Assuming "start" for a step that named no
        // trigger would run a fault at a moment the author never chose.
        DocumentMap document = WithTimeline(Step(DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void StartSetToFalseIsNotAStartTrigger()
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of("start", "false"))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void StartCarryingASecondConditionIsNotAStartTrigger()
    {
        // "start plus something else" is a compound this version cannot honour, and
        // treating it as plain start would drop the half it does not understand.
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(
                    DocumentField.Of("start", "true"),
                    DocumentField.Of("bytesWritten", "1000"))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void FaultParametersAreRefusedBecauseNothingReadsThem()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("scope", "DCIM/**")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ParametersNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void ClearingAFaultIsRefusedBecauseNothingCanLiftOne()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("clear", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ClearNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void AStepApplyingNothingIsRefused()
    {
        DocumentMap document = WithTimeline(Step(StartTrigger()));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.StepAppliesNothing, only.RefusalKeys);
    }

    [Fact]
    public void AStepThatIsNotAMappingIsRefusedRatherThanSkipped()
    {
        DocumentMap document = WithTimeline(new DocumentScalar("write-error"));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.StepIsNotAMapping, only.RefusalKeys);
    }

    [Fact]
    public void ADocumentWithNoTimelineReadsAsNoSteps()
    {
        // A scenario asking for a device and no faults is legitimate, and the walking
        // skeleton already depends on it. Absence is not an error here.
        DocumentMap document = DocumentMap.Of(
            new DocumentField("device", DocumentMap.Of(DocumentField.Of("sizeBytes", "1024"))));

        Assert.Empty(Timeline.Read(document));
    }

    [Fact]
    public void EveryStepIsReadRatherThanStoppingAtTheFirstRefusal()
    {
        // Three steps, mirroring the signature scenario. A reader that stopped at the
        // first problem would leave two thirds of the file unexamined and the report
        // would understate how much has to change.
        //
        // ⚠️ THE THIRD STEP FLIPPED TO CARRIABLE ON 2026-09-06, when write-protect became
        // injectable, and the mirror is kept rather than the fault swapped for one that
        // is still refused. What this test guards is that every step is READ, and a
        // fixture tracking the real scenario keeps saying something true about the
        // product as the gap closes. latency is what is left.
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "latency")),
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")),
            Step(StartTrigger(), DocumentField.Of("apply", "write-protect")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.Equal(3, steps.Count);
        Assert.False(steps[0].IsCarriable);
        Assert.True(steps[1].IsCarriable);
        Assert.True(steps[2].IsCarriable);

        // The refusal that remains names the fault the scenario spelled, so a reader
        // sees which of the three is still out of reach rather than a bare count.
        Assert.Equal("latency", steps[0].FaultName);
    }
}
