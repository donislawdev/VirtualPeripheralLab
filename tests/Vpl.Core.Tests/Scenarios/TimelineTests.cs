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
    /// <summary>A seed for the tests whose subject is not the seed.</summary>
    /// <remarks>
    /// ⚠️ NAMED RATHER THAN WRITTEN AS A BARE NUMBER, so that a reader can tell these
    /// assertions apart from the ones where the value matters. Every test using this one
    /// asks about thresholds, ordering or refusals - none of them draws anything, because
    /// no step here carries a frequency. The tests that DO care about the seed live in
    /// CoordinateDrawTests and say so in their names.
    /// </remarks>
    private const long AnySeed = 1;

    private static DocumentMap Step(params DocumentField[] fields) => DocumentMap.Of(fields);

    private static DocumentMap WithTimeline(params DocumentNode[] steps) =>
        DocumentMap.Of(new DocumentField("timeline", DocumentSequence.Of(steps)));

    private static DocumentField StartTrigger() =>
        new("on", DocumentMap.Of(DocumentField.Of("start", "true")));

    private static DocumentField BytesWrittenTrigger(long thresholdBytes) =>
        new("on", DocumentMap.Of(DocumentField.Of(
            "bytesWritten", thresholdBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    /// <summary>
    /// The write cache bit is asked for by exactly the timelines that carry a step
    /// withholding durability - and only a step that can run.
    /// </summary>
    /// <remarks>
    /// 🔴 THREE CASES, AND THE THIRD IS THE ONE A SHORTCUT WOULD GET WRONG. A step naming
    /// the fault but refused - here for carrying a modifier it does not accept - will
    /// never be armed, and a device advertising a cache for it would change the traffic
    /// of a run that then injects nothing. The bit follows what will be armed, not what
    /// was written.
    /// </remarks>
    [Fact]
    public void OnlyACarriableStepWithholdingDurabilityAsksForAWriteBackCache()
    {
        DocumentMap withholding = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "unflushed-write-cache")));
        DocumentMap latency = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", "250")))));
        DocumentMap refused = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "unflushed-write-cache"),
                new DocumentField("modifiers", DocumentMap.Of(
                    new DocumentField("frequency", DocumentMap.Of(DocumentField.Of("oneIn", "5")))))));

        Assert.True(Timeline.AsksForAWriteBackCache(Timeline.Read(withholding)));
        Assert.False(Timeline.AsksForAWriteBackCache(Timeline.Read(latency)));
        Assert.False(
            Timeline.AsksForAWriteBackCache(Timeline.Read(refused)),
            "A refused step asked the device to advertise a cache for a fault that will never be armed.");
        Assert.False(Timeline.AsksForAWriteBackCache([]));
    }

    /// <summary>The write cache fault takes no parameters, and a `with` block refuses the step.</summary>
    /// <remarks>
    /// holdBytes and holdMs are catalogue parameters this version does not read. A step
    /// carrying them has to be told rather than run without them (ADR-45). The reader
    /// already refuses every `with` on a fault that takes none, so this pins that the
    /// fifth fault is on the right side of that rule.
    /// </remarks>
    [Fact]
    public void UnflushedWriteCacheWithAWithBlockIsRefused()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "unflushed-write-cache"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("holdBytes", "1048576")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ParametersNotSupported, only.RefusalKeys);
    }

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
    /// A step blocked more than one way names every reason at once, not the first found.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS TEST WAS PINNED TO THE SIGNATURE SCENARIO UNTIL 2026-09-07 AND DECAYED
    /// TWICE IN TWO DAYS. Its step tripped an unsupported fault, an unreadable parameter
    /// block and an unsupported trigger. Delivering latency took two of those away and
    /// delivering the bytesWritten trigger took the third. Each time the test went red
    /// for a change that was correct, which is the cheap failure - the expensive one is
    /// that between those slices it was silently asserting less than its name claims.
    ///
    /// 🔴 THE FIXTURE IS NOW BUILT FROM BLOCKERS NO SLICE CAN EVER REMOVE, and that is a
    /// stricter bar than the one applied last time. A made up FAULT name is permanent -
    /// the vocabulary is closed (D20) - and so is a made up TRIGGER name, for the same
    /// reason. The previous rebuild kept only the first of those and paired it with
    /// `bytesWritten`, which was already on the roadmap. Two durable blockers are worth
    /// more than three where one is a feature waiting to land.
    ///
    /// Two is enough to prove the property. "Every reason" versus "the first one found"
    /// is decided at two, not at three.
    /// </remarks>
    [Fact]
    public void AStepBlockedSeveralWaysNamesEveryReasonAtOnce()
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(
                    DocumentField.Of("not-a-real-trigger-and-never-will-be", "true"))),
                DocumentField.Of("apply", "not-a-real-fault-and-never-will-be")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);

        // 🔴 AN EQUALITY, NOT A CONTAINS. Two Contains assertions pass just as happily on
        // a step that reported five reasons, three of them invented - and this method is
        // the one place that would notice.
        Assert.True(
            only.RefusalKeys.Count == 2,
            "Expected exactly two reasons, got: " + string.Join(", ", only.RefusalKeys));
        Assert.Contains(TimelineRefusalKeys.FaultNotSupported, only.RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    /// <summary>
    /// The signature scenario's first step, which this version can now carry out whole.
    /// </summary>
    /// <remarks>
    /// 🔴 A PROGRESS MARKER, AND DELIBERATELY A TEST RATHER THAN A SENTENCE IN A DOCUMENT.
    /// It replaces the assertion above, which used to track the same step and could not
    /// do both jobs at once: a fixture that measures a durable property must not move,
    /// and a fixture that measures progress must. Keeping them apart is what stops the
    /// property test from weakening every time a feature lands.
    ///
    /// The step asks for latency after a million bytes, with a delay. All three parts are
    /// understood as of 2026-09-07, so it is carriable - and if any of them regresses,
    /// this goes red naming which.
    /// </remarks>
    [Fact]
    public void TheSignatureScenariosFirstStepIsNowCarriable()
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of("bytesWritten", "1000000"))),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", "250")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(
            only.IsCarriable,
            "Refused for: " + string.Join(", ", only.RefusalKeys));
        Assert.Equal(FaultKind.Latency, only.Kind);
        Assert.Equal(250, only.Parameters.DelayMs);
        Assert.Equal(1000000, only.Trigger!.Value.ThresholdBytes);
    }

    /// <summary>A fault name this version does not resolve is refused, by name.</summary>
    /// <remarks>
    /// 🔴 THE FIXTURE IS INVENTED ON PURPOSE, AND THIS IS THE THIRD TIME THE TEST HAS HAD
    /// TO SAY SO. It was silent-corruption until that fault became injectable, then
    /// unflushed-write-cache until 2026-09-22 did the same - each time the assertion
    /// moved to a name still in the gap, and each time a slice delivering a fault went
    /// red on a test about something else. The property is "a name the reader cannot
    /// resolve is refused and quoted back", not "this catalogue entry is refused", and a
    /// name no version will ever resolve is the one fixture no slice can expire. The
    /// catalogue gap itself is pinned where it belongs, in FaultNamesTests, as a marker
    /// that is meant to go red.
    /// </remarks>
    [Fact]
    public void AFaultThisVersionCannotInjectIsNamedAsSuch()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "a-fault-no-version-will-ever-inject")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.FaultNotSupported, only.RefusalKeys);

        // The name the scenario used survives the refusal. A report quoting an enum
        // value would be quoting something the author never wrote.
        Assert.Equal("a-fault-no-version-will-ever-inject", only.FaultName);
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

    /// <remarks>
    /// ⚠️ `bytesWritten` LEFT THIS LIST ON 2026-09-07 and its own tests are below. The
    /// rest stay because they ask about things the device executor cannot see at all -
    /// bytes read are not counted, a wall clock is refused by D24, and a process is
    /// something the monitor would have to watch. **They are not one feature away.**
    /// </remarks>
    [Theory]
    [InlineData("bytesRead", "1000")]
    [InlineData("afterMs", "500")]
    [InlineData("processExited", "true")]
    [InlineData("fileClosed", "DCIM/**")]
    public void EveryTriggerBesidesStartAndBytesWrittenIsRefused(string trigger, string value)
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of(trigger, value))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.TriggerNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void ABytesWrittenTriggerIsCarriedWithItsThreshold()
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(4000000), DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(
            only.IsCarriable,
            "Refused for: " + string.Join(", ", only.RefusalKeys));
        Assert.Equal(4000000, only.Trigger!.Value.ThresholdBytes);
        Assert.False(only.Trigger!.Value.IsAtStart);
    }

    /// <summary>
    /// Zero is refused, because `start: true` already means it.
    /// </summary>
    /// <remarks>
    /// 🔴 NOT A PEDANTRY - IT KEEPS ONE MEANING TO ONE SPELLING. A device that has
    /// accepted no bytes has already passed a threshold of zero, so the two would be the
    /// same instruction written twice, and every report quoting the step back would have
    /// to pick one of them. The type downstream relies on this: a threshold of zero
    /// inside FaultTrigger can only have come from `start`.
    /// </remarks>
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-4000000")]
    public void AThresholdThatIsNotPositiveIsRefused(string threshold)
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of("bytesWritten", threshold))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ThresholdOutOfRange, only.RefusalKeys);
    }

    [Theory]
    [InlineData("banana")]
    [InlineData("4.5")]
    [InlineData("1e6")]
    [InlineData("99999999999999999999999")]
    public void AThresholdThatIsNotAWholeNumberOfBytesIsRefused(string threshold)
    {
        DocumentMap document = WithTimeline(
            Step(
                new DocumentField("on", DocumentMap.Of(DocumentField.Of("bytesWritten", threshold))),
                DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ThresholdIsNotAWholeNumber, only.RefusalKeys);
    }

    /// <summary>
    /// A trigger naming two conditions is refused rather than having one of them picked.
    /// </summary>
    /// <remarks>
    /// The format says nowhere whether two keys mean "and" or "or", so honouring either
    /// would run an experiment the file does not describe. Same reasoning that keeps the
    /// `with` block closed per fault (ADR-45).
    /// </remarks>
    [Fact]
    public void ATriggerNamingTwoConditionsIsRefused()
    {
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
    /// A timeline whose thresholds do not advance is refused, and the LATER step is named.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONLY REFUSAL IN THIS READER THAT NEEDS A NEIGHBOUR. bytesWritten counts from
    /// the beginning of the run, not from the previous step, so a step that fires no later
    /// than its predecessor is already due when that predecessor arrives - it replaces it
    /// instantly and the earlier fault is never the device's state.
    ///
    /// ⚠️ SORTING WAS REJECTED. It would run the file in an order nobody wrote and report
    /// success, which is the failure this project names most often.
    /// </remarks>
    [Theory]
    [InlineData(1000, 1000)]
    [InlineData(4000, 1000)]
    public void AThresholdThatDoesNotAdvanceRefusesTheLaterStep(long first, long second)
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(first), DocumentField.Of("apply", "write-error")),
            Step(BytesWrittenTrigger(second), DocumentField.Of("apply", "silent-corruption")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.True(
            steps[0].IsCarriable,
            "The FIRST step is not the problem and must not be blamed: "
            + string.Join(", ", steps[0].RefusalKeys));
        Assert.Contains(TimelineRefusalKeys.TriggerDoesNotAdvance, steps[1].RefusalKeys);
    }

    [Fact]
    public void TwoStepsAtStartAreRefusedBecauseTheFirstCouldNeverBeTheState()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")),
            Step(StartTrigger(), DocumentField.Of("apply", "silent-corruption")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.True(steps[0].IsCarriable);
        Assert.Contains(TimelineRefusalKeys.TriggerDoesNotAdvance, steps[1].RefusalKeys);
    }

    /// <summary>
    /// A step refused for one reason still says when it wanted to fire.
    /// </summary>
    /// <remarks>
    /// 🔴 LOAD BEARING FOR THE NEIGHBOUR CHECK ABOVE. If a refused step dropped its
    /// trigger, the step after it would be compared against a threshold further back and
    /// told about a problem that is not in the file. The asymmetry with Parameters, which
    /// a refused step deliberately does NOT carry, is written on the property itself.
    /// </remarks>
    [Fact]
    public void ARefusedStepStillCarriesWhenItMeantToFire()
    {
        DocumentMap document = WithTimeline(
            Step(
                BytesWrittenTrigger(4000),
                DocumentField.Of("apply", "not-a-real-fault-and-never-will-be")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Equal(4000, only.Trigger!.Value.ThresholdBytes);
    }

    /// <summary>
    /// A step refused for its name still moves the reference the next step is compared to.
    /// </summary>
    /// <remarks>
    /// 🔴 THE HALF OF THE NEIGHBOUR RULE THAT HAD NO TEST until W10, written before the
    /// change that could have broken it. The author meant the unknown fault to happen at
    /// 4000, so a step at 3000 written after it is out of order whatever the first step's
    /// name turned out to be. A reader comparing against carriable steps only would accept
    /// it and report one problem where the file has two.
    /// </remarks>
    [Fact]
    public void AStepRefusedForItsNameStillPushesTheReferenceForward()
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(4000), DocumentField.Of("apply", "not-a-real-fault-and-never-will-be")),
            Step(BytesWrittenTrigger(3000), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.Contains(TimelineRefusalKeys.FaultNotSupported, steps[0].RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.TriggerDoesNotAdvance, steps[1].RefusalKeys);
    }

    /// <summary>
    /// A step refused for going back does not drag the reference back with it.
    /// </summary>
    /// <remarks>
    /// 🔴 W10, AND UNTIL THEN THIS WAS A CRASH WITH A DEVICE ATTACHED. The reference used
    /// to follow every parsed trigger, so 100, 50, 75 refused the 50 and then compared the
    /// 75 against it - accepted, and the schedule became 100, 75. FaultSchedule.Of refuses
    /// that by throwing, and `run` built the schedule after the device existed. The third
    /// step is behind the first one, which is the only comparison that matters: by the
    /// time 100 fires, 75 is long due.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepRefusedForGoingBackDoesNotPullTheReferenceBack(bool middleStepIsStart)
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(100), DocumentField.Of("apply", "write-error")),
            Step(
                middleStepIsStart ? StartTrigger() : BytesWrittenTrigger(50),
                DocumentField.Of("apply", "write-error")),
            Step(BytesWrittenTrigger(75), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.True(steps[0].IsCarriable, string.Join(", ", steps[0].RefusalKeys));
        Assert.Contains(TimelineRefusalKeys.TriggerDoesNotAdvance, steps[1].RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.TriggerDoesNotAdvance, steps[2].RefusalKeys);
    }

    /// <summary>
    /// Whatever the reader accepts, the schedule can be built from, and it holds exactly the
    /// steps that are ahead of everything written before them.
    /// </summary>
    /// <remarks>
    /// 🔴 THE INVARIANT RATHER THAN AN EXAMPLE OF IT. FaultSchedule.Of throws on thresholds
    /// that do not strictly increase and says the reader guarantees they will. This table
    /// is that guarantee asked directly, over shapes a person can write: going back once,
    /// going back twice, start after a threshold, a refused name in the middle, equal
    /// thresholds. Each row also pins WHICH thresholds survive, so a reader that kept the
    /// schedule buildable by refusing too much would fail here as well.
    ///
    /// Notation, kept to one string per side so a row reads as the file would: a number is
    /// a bytesWritten step applying write-error, `s` is a start step, a trailing `x` makes
    /// the step name a fault nobody knows, a trailing `p` makes it apply write-protect.
    ///
    /// ⚠️ THE `p` ROWS SINCE W13 (ADR-58): FaultSchedule.Of throws on anything after
    /// write-protect as well, so the same guarantee now covers that refusal too.
    /// </remarks>
    [Theory]
    [InlineData("100,50,75", "100")]
    [InlineData("100,s,50", "100")]
    [InlineData("1000,500,750,2000", "1000,2000")]
    [InlineData("4000x,3000,3500", "")]
    [InlineData("4000x,3000,5000", "5000")]
    [InlineData("s,100x,50,200", "0,200")]
    [InlineData("s,s,100", "0,100")]
    [InlineData("300,200,100", "300")]
    [InlineData("100,100,200", "100,200")]
    [InlineData("100p,200", "100")]
    [InlineData("100,200p,300,400", "100,200")]
    [InlineData("100,200p,150", "100,200")]
    [InlineData("100,200,300p", "100,200,300")]
    public void EveryTimelineTheReaderAcceptsBuildsASchedule(string written, string scheduled)
    {
        DocumentMap document = WithTimeline([.. written.Split(',').Select(StepFromNotation)]);

        FaultSchedule schedule = Timeline.ScheduleFor(Timeline.Read(document), AnySeed);

        string actual = string.Join(
            ',',
            schedule.Entries.Select(entry =>
                entry.ThresholdBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        Assert.Equal(scheduled, actual);
    }

    private static DocumentMap StepFromNotation(string token)
    {
        if (token == "s")
        {
            return Step(StartTrigger(), DocumentField.Of("apply", "write-error"));
        }

        bool unknownName = token.EndsWith('x');
        bool protects = token.EndsWith('p');
        long threshold = long.Parse(
            unknownName || protects ? token[..^1] : token, System.Globalization.CultureInfo.InvariantCulture);

        string fault = unknownName ? "not-a-real-fault-and-never-will-be"
            : protects ? "write-protect"
            : "write-error";

        return Step(BytesWrittenTrigger(threshold), DocumentField.Of("apply", fault));
    }

    /// <summary>
    /// A step written after write-protect is refused with a reason of its own.
    /// </summary>
    /// <remarks>
    /// 🔴 R07, CLOSED AT THE READER - ADR-58. Under write-protect the medium accepts no
    /// bytes, so this step's threshold can arrive only inside the system call that protects
    /// the medium: whether it fired depended on the machine's speed, and when it did, the
    /// report called it active on a disk still read only. The write-protect step itself is
    /// not the problem and must not be blamed.
    /// </remarks>
    [Fact]
    public void AStepAfterWriteProtectIsRefusedWithItsOwnReason()
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(1000), DocumentField.Of("apply", "write-protect")),
            Step(BytesWrittenTrigger(2000), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.True(steps[0].IsCarriable, string.Join(", ", steps[0].RefusalKeys));
        Assert.False(steps[1].IsCarriable);
        Assert.Equal(new[] { TimelineRefusalKeys.StepAfterScheduleEnd }, steps[1].RefusalKeys);
    }

    /// <summary>
    /// A write-protect step refused for something else still stops what comes after it.
    /// </summary>
    /// <remarks>
    /// ⚠️ EVERY REASON AT ONCE. Fixing the write-protect step would make the step after it
    /// unreachable, and being told so only on the next run is the extra round trip the
    /// reader's own rule exists to save.
    /// </remarks>
    [Fact]
    public void AStepAfterARefusedWriteProtectIsRefusedAsWell()
    {
        DocumentMap document = WithTimeline(
            Step(
                BytesWrittenTrigger(1000),
                DocumentField.Of("apply", "write-protect"),
                Frequency(DocumentField.Of("oneIn", "5"))),
            Step(BytesWrittenTrigger(2000), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.Contains(TimelineRefusalKeys.FrequencyNotApplicable, steps[0].RefusalKeys);
        Assert.Contains(TimelineRefusalKeys.StepAfterScheduleEnd, steps[1].RefusalKeys);
    }

    /// <summary>A step after a fault nobody knows is not taken for a step after write-protect.</summary>
    /// <remarks>
    /// The negative control for the two above: the reason is about write-protect by name,
    /// not about any step that happens to be refused before.
    /// </remarks>
    [Fact]
    public void AStepAfterAnUnknownFaultIsNotRefusedForWriteProtect()
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(1000), DocumentField.Of("apply", "write-protekt")),
            Step(BytesWrittenTrigger(2000), DocumentField.Of("apply", "write-error")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.True(steps[1].IsCarriable, string.Join(", ", steps[1].RefusalKeys));
    }

    /// <summary>
    /// write-protect with a bytesWritten trigger is carried like any other fault.
    /// </summary>
    /// <remarks>
    /// 🔴 THE INVERSE OF A TEST THAT STOOD HERE UNTIL P6c-2, and the pair is worth knowing
    /// about. Until the executor could defer the system call this fault owes, the reader
    /// refused every trigger but `start` - a refusal that named itself temporary and named
    /// the slice that would lift it. ADR-49 built the mechanism, so the refusal went.
    ///
    /// ⚠️ CARRIABLE IS NOT ENOUGH TO ASSERT AND THAT IS THE POINT OF THE SECOND HALF. A
    /// step the reader accepts and the schedule then drops would be the same silence under
    /// a different roof, and the schedule is where the executor gets everything it knows.
    /// </remarks>
    [Fact]
    public void WriteProtectWithABytesWrittenTriggerReachesTheSchedule()
    {
        DocumentMap document = WithTimeline(
            Step(BytesWrittenTrigger(8000000), DocumentField.Of("apply", "write-protect")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);
        TimelineStep only = Assert.Single(steps);

        Assert.True(
            only.IsCarriable,
            "Refused for: " + string.Join(", ", only.RefusalKeys));

        FaultSchedule schedule = Timeline.ScheduleFor(steps, AnySeed);
        FaultScheduleEntry entry = Assert.Single(schedule.Entries);

        Assert.Equal(FaultKind.WriteProtect, entry.Kind);
        Assert.Equal(8000000, entry.ThresholdBytes);
        Assert.False(schedule.StartsArmed);
    }

    /// <summary>The cross control: the same fault written the other way still starts armed.</summary>
    /// <remarks>
    /// 🔴 IT GUARDS THE OTHER DIRECTION OF THE SAME EDIT. Lifting the refusal above could
    /// have been done by collapsing both spellings into one threshold, and the fault would
    /// have gone on working while quietly firing somewhere else. Two spellings, two
    /// thresholds, asserted apart - `start` is zero and stays zero.
    /// </remarks>
    [Fact]
    public void WriteProtectAtStartStaysCarriable()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-protect")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);
        TimelineStep only = Assert.Single(steps);

        Assert.True(
            only.IsCarriable,
            "Refused for: " + string.Join(", ", only.RefusalKeys));

        FaultSchedule schedule = Timeline.ScheduleFor(steps, AnySeed);

        Assert.True(schedule.StartsArmed);
        Assert.Equal(0, Assert.Single(schedule.Entries).ThresholdBytes);
    }

    [Fact]
    public void TheScheduleCarriesEveryCarriableStepInOrder()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")),
            Step(BytesWrittenTrigger(1000), DocumentField.Of("apply", "silent-corruption")),
            Step(
                BytesWrittenTrigger(2000),
                DocumentField.Of("apply", "latency"),
                new DocumentField("with", DocumentMap.Of(DocumentField.Of("delayMs", "250")))));

        FaultSchedule schedule = Timeline.ScheduleFor(Timeline.Read(document), AnySeed);

        Assert.Equal(3, schedule.Entries.Count);
        Assert.True(schedule.StartsArmed);

        Assert.Equal(0, schedule.Entries[0].ThresholdBytes);
        Assert.Equal(FaultKind.WriteError, schedule.Entries[0].Kind);

        Assert.Equal(1000, schedule.Entries[1].ThresholdBytes);
        Assert.Equal(FaultKind.SilentCorruption, schedule.Entries[1].Kind);

        Assert.Equal(2000, schedule.Entries[2].ThresholdBytes);
        Assert.Equal(FaultKind.Latency, schedule.Entries[2].Kind);
        Assert.Equal(250, schedule.Entries[2].Parameters.DelayMs);
    }

    /// <summary>
    /// Steps this version cannot run never reach the executor.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ASSERTION IS ABOUT WHAT IS ABSENT, WHICH IS THE ONLY THING WORTH CHECKING
    /// HERE. Handing the executor a list it has to filter would make it decide something,
    /// and ADR-48 rests on it deciding nothing. A test counting only the entries that ARE
    /// there would pass on a schedule carrying a refused step alongside them.
    /// </remarks>
    [Fact]
    public void TheScheduleDropsRefusedStepsRatherThanHandingThemOn()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")),
            Step(
                BytesWrittenTrigger(1000),
                DocumentField.Of("apply", "not-a-real-fault-and-never-will-be")),
            Step(BytesWrittenTrigger(2000), DocumentField.Of("apply", "silent-corruption")));

        FaultSchedule schedule = Timeline.ScheduleFor(Timeline.Read(document), AnySeed);

        Assert.True(
            schedule.Entries.Count == 2,
            "Expected the refused step to be absent, got thresholds: "
            + string.Join(", ", schedule.Entries.Select(e => e.ThresholdBytes)));
        Assert.DoesNotContain(schedule.Entries, e => e.ThresholdBytes == 1000);
    }

    [Fact]
    public void ATimelineWithNothingCarriableProducesAnEmptySchedule()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "not-a-real-fault-and-never-will-be")));

        FaultSchedule schedule = Timeline.ScheduleFor(Timeline.Read(document), AnySeed);

        Assert.True(schedule.IsEmpty);
        Assert.False(schedule.StartsArmed);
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
    /// ignored. Its own exception already excludes closed value vocabularies, and a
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
                        DocumentField.Of("delayMs", delay.ToString(System.Globalization.CultureInfo.InvariantCulture))))));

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

    /// <summary>
    /// 🔴 ADR-60 point 3: a name written as a list refuses the STEP, with its own reason.
    /// </summary>
    /// <remarks>
    /// Until 2026-11-02 the step was refused for naming no fault - true of the text, false of
    /// the file, and a person told it looks for a missing line. The step still stands as a
    /// step: its trigger is kept, so the next one is judged against what this one meant.
    /// </remarks>
    [Fact]
    public void AnApplyWrittenAsAListRefusesTheStepWithItsOwnReason()
    {
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), new DocumentField("apply", DocumentSequence.Of(new DocumentScalar("write-error")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.Contains(TimelineRefusalKeys.ApplyIsNotASingleValue, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.StepAppliesNothing, only.RefusalKeys);
        Assert.False(only.IsCarriable);
        Assert.NotNull(only.Trigger);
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
        // because latency could not be injected at all. It is refused now because the
        // fault takes a delay and this step names none. Same colour, different fact - so
        // the reason is asserted below rather than left to the flag.
        // ⚠️ THE THREE STEPS STOPPED BEING ALL-AT-START ON 2026-09-07, because a timeline
        // whose thresholds do not advance is now refused: three steps at zero would each
        // replace the one before it without any of them having been the device's state.
        // The property under test is unchanged - every step is READ - and the fixture now
        // exercises the trigger as well, which is the shape a real scenario has.
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "latency")),
            Step(BytesWrittenTrigger(1000), DocumentField.Of("apply", "write-error")),
            Step(BytesWrittenTrigger(2000), DocumentField.Of("apply", "silent-corruption")));

        IReadOnlyList<TimelineStep> steps = Timeline.Read(document);

        Assert.Equal(3, steps.Count);
        Assert.False(steps[0].IsCarriable);
        Assert.True(
            steps[1].IsCarriable,
            "Step 2 refused for: " + string.Join(", ", steps[1].RefusalKeys));
        Assert.True(
            steps[2].IsCarriable,
            "Step 3 refused for: " + string.Join(", ", steps[2].RefusalKeys));

        // The refusal that remains names the fault the scenario spelled, so a reader
        // sees which of the three is still out of reach rather than a bare count.
        Assert.Equal("latency", steps[0].FaultName);

        // 🔴 AND IT IS OUT OF REACH FOR THE REASON THIS VERSION ACTUALLY HAS. Asserting
        // only that it was refused would keep passing if latency stopped being
        // injectable again, which is the regression this file could least afford to miss.
        Assert.Contains(TimelineRefusalKeys.LatencyNeedsDelay, steps[0].RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.FaultNotSupported, steps[0].RefusalKeys);
    }

    // ================================================================
    // The `modifiers` block, which is the second closed set in this reader.
    // ================================================================

    /// <summary>A modifiers block spelling one in five is read, not refused.</summary>
    private static DocumentField Frequency(params DocumentField[] inside) =>
        new("modifiers", DocumentMap.Of(new DocumentField("frequency", DocumentMap.Of(inside))));

    [Fact]
    public void AFrequencyOfOneInFiveIsCarried()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "5"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(only.IsCarriable, "Refused for: " + string.Join(", ", only.RefusalKeys));
        Assert.Equal(5, only.Frequency.OneIn);
        Assert.False(only.Frequency.IsAlways);
    }

    [Fact]
    public void AStepWithNoModifiersStrikesEveryOperation()
    {
        // 🔴 THE NEGATIVE CONTROL FOR EVERY TEST IN THIS SECTION. Without it, a reader
        // that quietly defaulted every step to some frequency would pass all of them.
        DocumentMap document = WithTimeline(
            Step(StartTrigger(), DocumentField.Of("apply", "write-error")));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.True(only.IsCarriable);
        Assert.True(only.Frequency.IsAlways);
    }

    [Fact]
    public void AModifierThisVersionDoesNotApplyRefusesTheStep()
    {
        // progression is in the catalogue and not in this version. Reading frequency and
        // passing over this one would run a scenario asking for errors that GROW as if it
        // had asked for errors that do not - under the name its author wrote.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                new DocumentField("modifiers", DocumentMap.Of(
                    DocumentField.Of("progression", "increasing")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ModifierNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void AKnownModifierBesideAnUnknownOneStillRefusesTheStep()
    {
        // ⚠️ THE CASE THAT WOULD SLIP THROUGH A READER WRITTEN AS "find frequency and
        // use it". Both keys are present, one is applied and the other is not, and a
        // step half carried out is the failure the whole closed set exists to prevent.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                new DocumentField("modifiers", DocumentMap.Of(
                    new DocumentField("frequency", DocumentMap.Of(DocumentField.Of("oneIn", "5"))),
                    DocumentField.Of("scope", "DCIM/**")))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.ModifierNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void AFrequencyOnAFaultThatIsAStateIsRefused()
    {
        // write-protect is a state the medium is in, so there is nothing for one in five
        // to count. The key differs from the one above on purpose: this refusal is
        // permanent and that one is a feature waiting its turn.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-protect"),
                Frequency(DocumentField.Of("oneIn", "5"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.FrequencyNotApplicable, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.ModifierNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void OneInOneIsRefusedBecauseItAlreadyHasASpelling()
    {
        // A fault striking every operation is what a step without the modifier means, so
        // this would be one meaning with two spellings - the objection FaultTrigger makes
        // to `start: true` beside `bytesWritten: 0`.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "1"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.OneInOutOfRange, only.RefusalKeys);
    }

    [Fact]
    public void OneInZeroIsRefused()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "0"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.OneInOutOfRange, only.RefusalKeys);
    }

    [Fact]
    public void AFrequencyTooLargeForTheFieldIsRefusedAsASize()
    {
        // Parsed wider than it is stored, so a number beyond the field complains about
        // its SIZE rather than about being a number - the trap measured while reading
        // delayMs, where a perfectly good integer came back as "not a whole number".
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "99999999999"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.OneInOutOfRange, only.RefusalKeys);
        Assert.DoesNotContain(TimelineRefusalKeys.OneInIsNotAWholeNumber, only.RefusalKeys);
    }

    [Fact]
    public void AFrequencyThatIsNotANumberIsRefusedAsOne()
    {
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "sometimes"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.OneInIsNotAWholeNumber, only.RefusalKeys);
    }

    [Fact]
    public void AShapeOfFrequencyThisVersionDoesNotReadIsRefused()
    {
        // The catalogue names three shapes: always, one-in-N and a bare probability. One
        // is read, and the others are turned away rather than approximated.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("probability", "0.2"))));

        TimelineStep only = Assert.Single(Timeline.Read(document));

        Assert.False(only.IsCarriable);
        Assert.Contains(TimelineRefusalKeys.FrequencyNotSupported, only.RefusalKeys);
    }

    [Fact]
    public void TheScheduleCarriesTheFrequencyAndADrawKeyDerivedFromTheSeed()
    {
        // 🔴 THE JOIN BETWEEN THE TWO HALVES OF THIS SLICE. The reader can hold a
        // frequency and the device can apply one, and this is the only line where the
        // scenario's seed becomes the number the device is handed. A schedule built
        // without it would carry a modifier keyed on nothing.
        DocumentMap document = WithTimeline(
            Step(
                StartTrigger(),
                DocumentField.Of("apply", "write-error"),
                Frequency(DocumentField.Of("oneIn", "5"))));

        FaultSchedule schedule = Timeline.ScheduleFor(Timeline.Read(document), 20260908);

        FaultScheduleEntry only = Assert.Single(schedule.Entries);
        Assert.Equal(5, only.Frequency.OneIn);
        Assert.Equal(CoordinateDraw.KeyFor(20260908, 1), only.DrawKey);

        // The negative control: a different seed has to reach the device as a different
        // key, or the seed is being read and thrown away.
        FaultSchedule other = Timeline.ScheduleFor(Timeline.Read(document), 20260909);
        Assert.NotEqual(only.DrawKey, Assert.Single(other.Entries).DrawKey);
    }
}
