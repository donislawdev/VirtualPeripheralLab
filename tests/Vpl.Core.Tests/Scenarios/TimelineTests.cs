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

    /// <summary>
    /// A fault that takes no parameters refuses a `with` block rather than ignoring it.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS TEST WAS CALLED FaultParametersAreRefusedBecauseNothingReadsThem UNTIL
    /// 2026-09-07, and the old name became false rather than merely dated: parameters
    /// ARE read now. What survives is the narrower and more important claim - write-error
    /// has had no parameters since ADR-12, so a block here describes something the fault
    /// does not have, and accepting it would let a file say one thing while the run does
    /// another.
    /// </remarks>
    [Fact]
    public void AFaultWithNoParametersRefusesAWithBlock()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("scope", "DCIM/**")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ParametersNotSupported, only.RefusalKeys);
    }

    /// <summary>latency with a delay inside the measured range is carriable.</summary>
    /// <remarks>
    /// 🔴 THE ASSERTION IS ON THE VALUE THAT ARRIVES, NOT ON THE FLAG. A reader that
    /// accepted the step and dropped the number would build a device asked to be slow
    /// and told nothing about how slow - and IsCarriable would be true either way. The
    /// number is the whole experiment for this fault.
    /// </remarks>
    [Fact]
    public void LatencyWithADelayInsideTheMeasuredRangeIsCarriable()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", "250")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(only.IsCarriable, string.Join(", ", only.RefusalKeys));
        Assert.Equal(FaultKind.Latency, only.Kind);
        Assert.Equal(250, only.Parameters.DelayMs);
    }

    /// <summary>latency without a delay is refused rather than given a default.</summary>
    /// <remarks>
    /// 🔴 THE OPPOSITE CHOICE FROM ADR-29, AND ON PURPOSE. silent-corruption without a
    /// range gets a NAMED stand in, because the missing parameter is WHERE and the report
    /// can say which sectors it picked. Here the missing parameter is HOW MUCH, and any
    /// number chosen would be this tool deciding the size of somebody's experiment while
    /// the report showed a run that looked complete.
    /// </remarks>
    [Fact]
    public void LatencyWithoutADelayIsRefusedRatherThanDefaulted()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "latency")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.LatencyNeedsDelay, only.RefusalKeys);

        // 🔴 AND NOTHING CAME THROUGH. A refusal beside a parameter block that was half
        // read is the shape of value nobody remembers to distrust.
        Assert.Equal(0, only.Parameters.DelayMs);
    }

    /// <summary>An EMPTY `with` block is the same as no delay at all.</summary>
    /// <remarks>
    /// 🔴 THE BLOCK IS EMPTY ON PURPOSE, AND THE FIRST VERSION OF THIS TEST GOT IT WRONG
    /// IN A WAY ONLY THE MUTATION REGISTRY SAW. It used `with: { operations: 10 }`, which
    /// never reaches the branch this test is named after - an unrecognised key refuses
    /// the step earlier, so the assertion passed for the wrong reason and the mutant
    /// SURVIVED. The empty block is the only shape that gets here: a `with` that is
    /// present, is a mapping, and names nothing this fault takes.
    ///
    /// ⚠️ It is also the shape somebody actually writes, by deleting the parameter and
    /// leaving the key behind.
    /// </remarks>
    [Fact]
    public void LatencyWithAWithBlockThatOmitsTheDelayIsRefused()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of())));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.LatencyNeedsDelay, only.RefusalKeys);
        Assert.Equal(0, only.Parameters.DelayMs);
    }

    /// <summary>
    /// A number too large to be a delay is reported as OUT OF RANGE, not as "not a number".
    /// </summary>
    /// <remarks>
    /// ⚠️ FOUND BY READING RATHER THAN BY A FAILURE, and it is a message defect rather
    /// than a behaviour one - both values are refused either way. Parsing into the width
    /// the field uses made anything above that width fail as "not a whole number", which
    /// is a sentence somebody would read twice while looking at a perfectly good integer.
    /// The parse is wider than the field so that the size complaint can be about size.
    /// </remarks>
    [Theory]
    [InlineData("99999999999")]
    [InlineData("-99999999999")]
    public void ADelayTooLargeForTheFieldIsReportedAsOutOfRange(string delay)
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", delay)))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.DelayOutOfRange, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.DelayIsNotAWholeNumber, only.RefusalKeys);
    }

    /// <summary>
    /// 🔴 A PARAMETER THIS VERSION DOES NOT TAKE REFUSES THE STEP, RATHER THAN BEING
    /// IGNORED THE WAY AN UNKNOWN DOCUMENT FIELD IS.
    /// </summary>
    /// <remarks>
    /// The catalogue gives latency two parameters, delayMs and operations, and this
    /// version reads one. A file asking for both, honoured halfway, would delay EVERY
    /// operation instead of the ten it asked for, report success, and carry the name of
    /// an experiment nobody ran. Section 3b of the format promises unknown fields are
    /// ignored; its own exception already excludes closed value vocabularies, and a
    /// fault's parameters are that one level down.
    /// </remarks>
    [Fact]
    public void ADelayBesideAParameterThisVersionDoesNotTakeIsRefused()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(
                    DocumentField.Of("delayMs", "250"),
                    DocumentField.Of("operations", "10")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ParameterNotSupported, only.RefusalKeys);
    }

    /// <summary>Delays outside the measured range are refused at both ends.</summary>
    /// <remarks>
    /// ⚠️ ZERO IS ON THE REFUSED SIDE AND IT IS THE INTERESTING ONE. A fault armed with
    /// no delay does nothing, so a run carrying it would report a fault as requested and
    /// prove nothing while looking complete - which is the silence inviolable rule 1
    /// forbids. The bounds come from FaultLimits rather than from numbers typed here, so
    /// raising the ceiling after another measurement cannot leave this test behind.
    /// </remarks>
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("20001")]
    public void ADelayOutsideTheMeasuredRangeIsRefused(string delay)
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", delay)))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.DelayOutOfRange, only.RefusalKeys);
    }

    /// <summary>The negative control for the pair above: both bounds are accepted.</summary>
    /// <remarks>
    /// 🔴 WITHOUT THIS, A READER THAT REFUSED EVERY DELAY WOULD PASS EVERY TEST ABOVE.
    /// The bounds are read from FaultLimits, so the range being tested is the range the
    /// product enforces rather than a copy of it.
    /// </remarks>
    [Fact]
    public void BothEndsOfTheMeasuredRangeAreAccepted()
    {
        foreach (int delay in new[]
        {
            FaultLimits.SmallestLatencyDelayMs,
            FaultLimits.LargestMeasuredLatencyDelayMs,
        })
        {
            DocumentMap document = WithTimeline(
                Step(
                    StartTrigger(),
                    DocumentField.Of("apply", "latency"),
                    new DocumentField("with", DocumentMap.Of(
                        DocumentField.Of("delayMs", delay.ToString())))));

            TimelineStep only = Assert.Single(Timeline.Read(document));

            Assert.True(only.IsCarriable, $"{delay} ms: {string.Join(", ", only.RefusalKeys)}");
            Assert.Equal(delay, only.Parameters.DelayMs);
        }
    }

    /// <summary>A delay that is not a whole number is refused with its own reason.</summary>
    [Theory]
    [InlineData("fast")]
    [InlineData("250ms")]
    [InlineData("2.5")]
    public void ADelayThatIsNotAWholeNumberIsRefused(string delay)
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", delay)))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.DelayIsNotAWholeNumber, only.RefusalKeys);
    }

    /// <summary>A `with` block that is not a mapping is refused as such.</summary>
    [Fact]
    public void AWithBlockThatIsNotAMappingIsRefused()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "latency"),
                DocumentField.Of("with", "250")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ParametersAreNotAMapping, only.RefusalKeys);
    }

    /// <summary>
    /// 🔴 AN UNRECOGNISED FAULT IS NOT ALSO JUDGED ON ITS PARAMETERS.
    /// </summary>
    /// <remarks>
    /// Whether a `with` block is right cannot be answered without knowing which fault it
    /// describes. Saying "this fault takes no parameters" about a name we do not
    /// recognise puts a sentence in the report that nothing supports - and the two ways
    /// of being wrong are not equal, because one more run after fixing a typo costs a
    /// person a minute and a false claim costs them their trust in the tool.
    ///
    /// The block is still REFUSED, just not diagnosed: a step refused only for its name
    /// would come back refused again for something visible in the same file.
    /// </remarks>
    [Fact]
    public void AnUnknownFaultIsRefusedForItsNameWithoutJudgingItsParameters()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "no-such-fault"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", "250")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.FaultNotSupported, only.RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.ParametersNotSupported, only.RefusalKeys);

        // The diagnosing keys are the ones that would be claims about a fault nobody
        // recognised, so none of them may appear.
        Assert.DoesNotContain(TimelineRefusalKeys.ParameterNotSupported, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.LatencyNeedsDelay, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.DelayOutOfRange, only.RefusalKeys);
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
        // product as the gap closes.
        //
        // ⚠️ WHY THE FIRST STEP IS STILL REFUSED CHANGED ON 2026-09-07 WITHOUT THIS TEST
        // NOTICING, and that is worth leaving written down. It used to be refused
        // because latency could not be injected at all; it is refused now because the
        // fault takes a delay and this step names none. Same colour, different fact - so
        // the reason is asserted below rather than left to the flag.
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

        // 🔴 AND IT IS OUT OF REACH FOR THE REASON THIS VERSION ACTUALLY HAS. Asserting
        // only that it was refused would keep passing if latency stopped being
        // injectable again, which is the regression this file could least afford to miss.
        Assert.Contains(TimelineRefusalKeys.LatencyNeedsDelay, steps[0].RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.FaultNotSupported, steps[0].RefusalKeys);
    }
}
