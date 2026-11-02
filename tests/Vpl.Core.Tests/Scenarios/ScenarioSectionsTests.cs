using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// Holds ADR-60 at the level of the file: a top level section written as a node kind this
/// version does not read is refused by name, never read as absent.
/// </summary>
/// <remarks>
/// 🔴 THE DEFECT WAS ACCEPTANCE, so most assertions here are about a refusal that did not
/// exist. `assertions: data-integrity` raised nothing and ran green, `timeline: {}` ran
/// with no fault, and each one looked like a perfectly good file.
/// </remarks>
public sealed class ScenarioSectionsTests
{
    private static DocumentMap Root(params DocumentField[] fields) => DocumentMap.Of(fields);

    private static DocumentField Block(string name) => new(name, DocumentMap.Of());

    private static DocumentField List(string name) => new(name, DocumentSequence.Of());

    /// <summary>The section as one of the two node kinds it is not.</summary>
    private static DocumentField Written(string name, string kind) => kind switch
    {
        "value" => DocumentField.Of(name, "write-error"),
        "list" => List(name),
        "block" => Block(name),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a node kind."),
    };

    [Theory]
    [InlineData("meta", "value", SectionRefusalKeys.MetaIsNotABlock)]
    [InlineData("meta", "list", SectionRefusalKeys.MetaIsNotABlock)]
    [InlineData("device", "value", SectionRefusalKeys.DeviceIsNotABlock)]
    [InlineData("device", "list", SectionRefusalKeys.DeviceIsNotABlock)]
    [InlineData("timeline", "value", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("timeline", "block", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("assertions", "value", SectionRefusalKeys.AssertionsIsNotAList)]
    [InlineData("assertions", "block", SectionRefusalKeys.AssertionsIsNotAList)]
    public void ASectionOfTheWrongNodeKindIsRefusedByName(string name, string kind, string expected)
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(Written(name, kind)));

        Assert.Equal([expected], refusals);
    }

    /// <summary>The key with nothing after it arrives as an empty value, and is refused.</summary>
    /// <remarks>
    /// Whoever wrote the key meant to put something under it - the reason an empty
    /// `modifiers:` is refused (ADR-45). Read as absent, `timeline:` would run with no fault.
    /// </remarks>
    [Theory]
    [InlineData("timeline", SectionRefusalKeys.TimelineIsNotAList)]
    [InlineData("assertions", SectionRefusalKeys.AssertionsIsNotAList)]
    [InlineData("device", SectionRefusalKeys.DeviceIsNotABlock)]
    public void AnEmptySectionIsRefusedRatherThanReadAsAbsent(string name, string expected)
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(DocumentField.Of(name, string.Empty)));

        Assert.Equal([expected], refusals);
    }

    /// <summary>The negative control: every section in the kind it is read as passes.</summary>
    /// <remarks>
    /// An empty list is a list. `assertions: []` raises nothing on purpose and `timeline: []`
    /// is a device with no faults - both stay allowed (D5).
    /// </remarks>
    [Fact]
    public void EverySectionInItsOwnNodeKindPasses()
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(
            DocumentField.Of("scenarioSchema", "1"),
            Block("meta"),
            Block("device"),
            List("timeline"),
            List("assertions")));

        Assert.Empty(refusals);
    }

    /// <summary>Every section at once and in document order - format section 12.</summary>
    /// <remarks>Held by equality, because a check stopping at the first would pass a weaker assertion.</remarks>
    [Fact]
    public void EverySectionOfTheWrongKindIsNamedInOneRun()
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(
            DocumentField.Of("assertions", "data-integrity"),
            Block("meta"),
            Block("timeline"),
            List("device")));

        Assert.Equal(
            [
                SectionRefusalKeys.AssertionsIsNotAList,
                SectionRefusalKeys.TimelineIsNotAList,
                SectionRefusalKeys.DeviceIsNotABlock,
            ],
            refusals);
    }

    /// <summary>A section this version does not know is ignored, whatever it holds.</summary>
    /// <remarks>
    /// Format section 3b. A later version may add a section that is a list, and a file
    /// written for it has to keep reading here.
    /// </remarks>
    [Fact]
    public void AnUnknownSectionIsNotJudgedWhateverItHolds()
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(
            List("laterSection"),
            DocumentField.Of("anotherOne", "a value")));

        Assert.Empty(refusals);
    }

    /// <summary>Top level only. A key of the same name inside a step is not a section.</summary>
    [Fact]
    public void ASectionNameNestedInsideAStepIsNotASection()
    {
        IReadOnlyList<string> refusals = ScenarioSections.RefusalsFor(Root(
            new DocumentField(
                "timeline",
                DocumentSequence.Of(DocumentMap.Of(DocumentField.Of("assertions", "data-integrity"))))));

        Assert.Empty(refusals);
    }

    [Fact]
    public void ADocumentThatIsNotABlockHasNoSectionsToJudge()
    {
        Assert.Empty(ScenarioSections.RefusalsFor(DocumentSequence.Of(new DocumentScalar("x"))));
    }
}
