using Vpl.Adapters.Storage;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// Checks that the parser hands the core a document faithful to the file.
/// </summary>
/// <remarks>
/// The guard downstream is only as good as what it is shown. A reader that dropped
/// a field, flattened nesting or swallowed a malformed file would leave the guard
/// inspecting something other than what is on disk, and the guard would still
/// report green.
///
/// UNTIL 2026-08-23 THIS BLOCK NAMED A DIFFERENT PROPERTY AND THE TEST BELOW WAS
/// NAMED AFTER IT: that a duplicate key survives into the document, so that a
/// forbidden field hidden behind one could not slip past. Two things were wrong
/// with that at once, and a mutation found them rather than a reading.
///
/// The test supplied two DIFFERENT keys, so a dictionary based reader would have
/// kept both and passed it. And the property itself cannot arise: the parser
/// refuses a document carrying a duplicate key outright, measured at every nesting
/// level. The safety it described is delivered, by a refusal upstream rather than
/// by the shape of the model, and that is now pinned by a test of its own.
/// </remarks>
public sealed class YamlScenarioReaderTests
{
    [Fact]
    public void EveryFieldInAMappingReachesTheGuard()
    {
        // What the test that used to stand here actually checked. Two fields, both
        // arriving, and the guard seeing the one that offends. Worth keeping under a
        // name that says so.
        DocumentNode? document = YamlScenarioReader.TryRead("apply: write-error\ncommand: app.exe\n");

        var map = Assert.IsType<DocumentMap>(document);
        Assert.Equal(2, map.Fields.Count);
        Assert.False(ScenarioShapeGuard.Inspect(map).IsAccepted);
    }

    /// <summary>A document with a duplicate key is refused, not quietly narrowed.</summary>
    /// <remarks>
    /// This is a REQUIREMENT ON WHATEVER PARSES, not a description of what today's
    /// parser happens to do, and that distinction is the whole reason the test exists.
    ///
    /// The reader's own remarks say the library choice is replaceable because nothing
    /// above it knows which library read the text. That stays true only while a
    /// replacement keeps this behaviour. A parser that tolerated duplicates and kept
    /// the last one would hand the core a document narrower than the file, and the
    /// forbidden field guard would then inspect something that is not on disk - with
    /// every comment in the code still saying the case was handled.
    ///
    /// Measured 2026-08-23 on YamlDotNet 18.1.0: refused at the top level, nested
    /// inside a block, inside a sequence item, and for a repeated empty key. The
    /// exception carries the offending key by name and a line and column, none of
    /// which reaches the user today - that is OBS-24, not this.
    /// </remarks>
    [Theory]
    [InlineData("apply: write-error\napply: no-space\n")]
    [InlineData("device:\n  sizeBytes: 1\n  sizeBytes: 2\n")]
    [InlineData("timeline:\n  - apply: a\n    apply: b\n")]
    [InlineData("? \n: a\n? \n: b\n")]
    public void DuplicateKeys_AreRefusedRatherThanQuietlyCollapsed(string yaml)
    {
        Assert.Null(YamlScenarioReader.TryRead(yaml));
    }

    /// <summary>The control that keeps the theory above from passing on nothing.</summary>
    /// <remarks>
    /// Four inputs that all come back null are indistinguishable from a reader that
    /// returns null for everything, and this project has already had one measurement
    /// where a uniform result was the strongest possible answer from a run that never
    /// happened. The same name at two DIFFERENT levels is not a duplicate and has to
    /// come back readable.
    /// </remarks>
    [Fact]
    public void TheSameNameAtTwoDifferentLevelsIsNotADuplicate()
    {
        DocumentNode? document = YamlScenarioReader.TryRead("apply: a\ndevice:\n  apply: b\n");

        var map = Assert.IsType<DocumentMap>(document);
        Assert.Equal(2, map.Fields.Count);
    }

    [Fact]
    public void NestedStructure_IsPreservedRatherThanFlattened()
    {
        const string yaml = """
            timeline:
              - apply: write-error
                with:
                  command: app.exe
            """;

        DocumentNode? document = YamlScenarioReader.TryRead(yaml);

        Assert.NotNull(document);
        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);
        Assert.False(decision.IsAccepted);
        Assert.Equal("command", decision.OffendingField);
    }

    [Fact]
    public void MalformedYaml_IsAnAnswerRatherThanACrash()
    {
        Assert.Null(YamlScenarioReader.TryRead("timeline:\n  - apply: [unclosed\n"));
    }

    /// <summary>The reader says WHERE it stopped, not only that it stopped.</summary>
    /// <remarks>
    /// The format contract has promised a message naming the line since the day it was
    /// written, and until 2026-08-23 the reader threw the position away and the tool
    /// said "not valid YAML" and nothing else. The parser has known it all along -
    /// measured on four kinds of malformed input, all four carried a line and a column.
    /// </remarks>
    [Fact]
    public void MalformedYaml_SaysWhereItStopped()
    {
        DocumentNode? document = YamlScenarioReader.TryRead(
            "timeline:\n  - apply: [unclosed\n", out ScenarioReadProblem? problem);

        Assert.Null(document);
        Assert.NotNull(problem);
        Assert.Equal(ScenarioReadProblemKind.Malformed, problem.Kind);
        Assert.Equal(3, problem.Line);
        Assert.Equal(1, problem.Column);
    }

    /// <summary>A key that is not a scalar is refused rather than renamed to nothing.</summary>
    /// <remarks>
    /// Until 2026-08-23 both of the keys below were given the EMPTY NAME, so two
    /// structurally different keys arrived as two fields called the same thing -
    /// measured, MAP with two fields named "" and "". That is a document unfaithful to
    /// the file, produced silently, by the one class whose whole job is not to produce
    /// one.
    ///
    /// The scenario format has no complex keys, so nothing legitimate is lost. What is
    /// gained is that the ordered field list stops resting on an accident: with this
    /// refusal in place there is no longer any route by which two fields can share a
    /// name.
    /// </remarks>
    [Theory]
    [InlineData("? [a, b]\n: pierwsza\n")]
    [InlineData("? {a: 1}\n: pierwsza\n")]
    public void AKeyThatIsNotAScalar_IsRefusedWithAPosition(string yaml)
    {
        DocumentNode? document = YamlScenarioReader.TryRead(yaml, out ScenarioReadProblem? problem);

        Assert.Null(document);
        Assert.NotNull(problem);
        Assert.Equal(ScenarioReadProblemKind.UnsupportedKey, problem.Kind);
        Assert.Equal(1, problem.Line);
    }

    /// <summary>A file holding several documents is refused, not read down to one.</summary>
    /// <remarks>
    /// Measured on the real tool before this existed: a file whose first document asked
    /// for a 100 byte device and whose second asked for a much larger one previewed as
    /// the first, exited zero, and never mentioned the second. Half a file used and a
    /// success reported - inviolable rule 1.
    ///
    /// Refused rather than warned about, because a warning ends in exit code zero by
    /// decision, and zero is exactly what told the pipeline the whole file was used.
    /// The position points at the SECOND document, which is the part being ignored and
    /// therefore the part somebody has to look at.
    /// </remarks>
    [Fact]
    public void SeveralDocuments_AreRefusedRatherThanReadDownToTheFirst()
    {
        DocumentNode? document = YamlScenarioReader.TryRead(
            "device:\n  sizeBytes: 100\n---\ndevice:\n  sizeBytes: 999\n", out ScenarioReadProblem? problem);

        Assert.Null(document);
        Assert.NotNull(problem);
        Assert.Equal(ScenarioReadProblemKind.MultipleDocuments, problem.Kind);
        Assert.Equal(4, problem.Line);
    }

    /// <summary>The control: one document with a separator in front of it is fine.</summary>
    /// <remarks>
    /// A leading --- is how many people start a YAML file, and it makes ONE document,
    /// not two. Without this the refusal above could be reading the separator rather
    /// than the count and nothing would say so.
    /// </remarks>
    [Fact]
    public void ALeadingSeparatorIsStillOneDocument()
    {
        DocumentNode? document = YamlScenarioReader.TryRead(
            "---\ndevice:\n  sizeBytes: 100\n", out ScenarioReadProblem? problem);

        Assert.Null(problem);
        Assert.IsType<DocumentMap>(document);
    }

    /// <summary>The control: an ordinary key is still read.</summary>
    /// <remarks>
    /// Two refusals that both fire are indistinguishable from a reader that refuses
    /// every mapping. A quoted key is the nearest legitimate neighbour of the refused
    /// shape and has to keep working.
    /// </remarks>
    [Fact]
    public void AQuotedKeyIsStillAnOrdinaryName()
    {
        DocumentNode? document = YamlScenarioReader.TryRead("\"sizeBytes\": 1\n", out ScenarioReadProblem? problem);

        Assert.Null(problem);
        var map = Assert.IsType<DocumentMap>(document);
        Assert.Equal("sizeBytes", Assert.Single(map.Fields).Name);
    }

    [Fact]
    public void EmptyFile_ReadsAsAnEmptyDocument()
    {
        // Not null. An empty file is a file we understood and that asks for nothing,
        // which is different from a file we could not read.
        DocumentNode? document = YamlScenarioReader.TryRead(string.Empty);

        var map = Assert.IsType<DocumentMap>(document);
        Assert.Empty(map.Fields);
    }

    [Fact]
    public void CommentsDoNotBecomeFields()
    {
        DocumentNode? document = YamlScenarioReader.TryRead("# command: app.exe\napply: no-space\n");

        Assert.NotNull(document);
        // A commented out forbidden field is not a field. Refusing it would make the
        // guard fire on a file that asks for nothing.
        Assert.True(ScenarioShapeGuard.Inspect(document).IsAccepted);
    }

    /// <summary>Every timeline step counts once, and so does every "apply" outside the timeline.</summary>
    /// <remarks>
    /// 🔴 ADR-59. Until W14 the count was every "apply" anywhere, so a step written without one
    /// asked for nothing. The fourth row is that step, and the fifth is a timeline written as a
    /// map - the reader does not read it as a timeline, so its "apply" must not vanish between
    /// the two counts.
    /// </remarks>
    [Theory]
    [InlineData("apply: write-error\n", 1)]
    [InlineData("timeline:\n  - apply: a\n  - apply: b\n  - apply: c\n", 3)]
    [InlineData("device:\n  sizeBytes: 1\n", 0)]
    [InlineData("timeline:\n  - on: { bytesWritten: 1 }\n", 1)]
    [InlineData("timeline:\n  apply: write-error\n", 1)]
    [InlineData("apply: x\ntimeline:\n  - apply: a\n", 2)]
    public void RequestedFaults_CountEveryStepAndEveryApplyOutsideTheTimeline(string yaml, int expected)
    {
        DocumentNode? document = YamlScenarioReader.TryRead(yaml);

        Assert.NotNull(document);
        Assert.Equal(expected, RequestedFaults.Count(document, Timeline.Read(document)));
    }
}
