using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// What a scenario says about itself, and every way it can fail to say it.
/// </summary>
/// <remarks>
/// 🔴 THE SEED IS THE FIELD THIS EXISTS FOR. It is mandatory even in a scenario with
/// nothing random in it, because an optional seed means half a library has none and then
/// reproducibility is conditional in a way nobody reading a file can see - format section
/// 9a. Not one of the six scenarios this project shipped had it, which is that argument
/// coming true rather than a hypothetical.
/// </remarks>
public sealed class MetaSectionTests
{
    private static DocumentMap WithMeta(params DocumentField[] metaFields) =>
        DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField("meta", DocumentMap.Of(metaFields)));

    private static DocumentField[] Complete() =>
    [
        DocumentField.Of("name", "a-scenario"),
        DocumentField.Of("description", "what real problem this reproduces"),
        DocumentField.Of("seed", "20260908"),
    ];

    [Fact]
    public void ACompleteMetaBlockIsRead()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(Complete()));

        Assert.True(read.IsAccepted, string.Join(", ", read.RefusalKeys));
        Assert.Equal("a-scenario", read.Meta!.Name);
        Assert.Equal("what real problem this reproduces", read.Meta.Description);
        Assert.Equal(20260908, read.Meta.Seed);
    }

    /// <summary>A negative seed is a seed. It is a number, not a size.</summary>
    /// <remarks>
    /// ⚠️ THE OPPOSITE OF THE SIZE FIELDS, ON PURPOSE. Those refuse anything at or below
    /// zero because a device of no bytes cannot exist. A seed is an input to a hash, so
    /// every whole number is one, and refusing half of them would be a limit invented here
    /// rather than one the format asks for.
    /// </remarks>
    [Theory]
    [InlineData("0")]
    [InlineData("-7")]
    public void EveryWholeNumberIsASeed(string declared)
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", "a-scenario"),
            DocumentField.Of("description", "a description"),
            DocumentField.Of("seed", declared)));

        Assert.True(read.IsAccepted, string.Join(", ", read.RefusalKeys));
    }

    [Fact]
    public void AScenarioWithNoMetaBlockIsRefused()
    {
        MetaReadResult read = MetaSection.Read(
            DocumentMap.Of(DocumentField.Of("scenarioSchema", "1")));

        Assert.False(read.IsAccepted);
        Assert.Contains(MetaRefusalKeys.SectionMissing, read.RefusalKeys);
    }

    /// <summary>A meta that is a value rather than a block carries no fields.</summary>
    [Fact]
    public void AMetaThatIsNotABlockIsAsAbsentAsNone()
    {
        MetaReadResult read = MetaSection.Read(DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            DocumentField.Of("meta", "dying-pendrive")));

        Assert.False(read.IsAccepted);
        Assert.Contains(MetaRefusalKeys.SectionMissing, read.RefusalKeys);
    }

    [Fact]
    public void AMissingSeedIsRefusedByName()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", "a-scenario"),
            DocumentField.Of("description", "a description")));

        Assert.False(read.IsAccepted);
        Assert.Contains(MetaRefusalKeys.SeedMissing, read.RefusalKeys);

        // The two that ARE there must not be complained about, or the reader would be
        // sent looking at fields they already wrote.
        Assert.DoesNotContain(MetaRefusalKeys.NameMissing, read.RefusalKeys);
        Assert.DoesNotContain(MetaRefusalKeys.DescriptionMissing, read.RefusalKeys);
    }

    [Fact]
    public void ASeedThatIsNotAWholeNumberIsToldApartFromAMissingOne()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", "a-scenario"),
            DocumentField.Of("description", "a description"),
            DocumentField.Of("seed", "yesterday")));

        Assert.False(read.IsAccepted);
        Assert.Contains(MetaRefusalKeys.SeedIsNotAWholeNumber, read.RefusalKeys);
        Assert.DoesNotContain(MetaRefusalKeys.SeedMissing, read.RefusalKeys);
    }

    /// <summary>A name or description that is only whitespace is not one.</summary>
    /// <remarks>
    /// Present and empty is the shape a required field takes when somebody is filling in
    /// a form rather than answering a question, and accepting it would put the tool back
    /// where an optional field left it.
    /// </remarks>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ANameThatSaysNothingIsRefused(string declared)
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", declared),
            DocumentField.Of("description", "a description"),
            DocumentField.Of("seed", "1")));

        Assert.False(read.IsAccepted);
        Assert.Contains(MetaRefusalKeys.NameMissing, read.RefusalKeys);
    }

    /// <summary>
    /// 🔴 EVERY REASON AT ONCE, WHICH IS THE HALF A READER FEELS.
    /// </summary>
    /// <remarks>
    /// Format section 12: fixing one error per run is the cheapest way to put somebody off
    /// a tool. This is the assertion that would stay green if the reader returned on the
    /// first problem, which is why the count is held by EQUALITY rather than by asking
    /// whether each one is present.
    /// </remarks>
    [Fact]
    public void AnEmptyMetaBlockNamesAllThreeMissingFields()
    {
        MetaReadResult read = MetaSection.Read(WithMeta());

        Assert.False(read.IsAccepted);
        Assert.True(
            read.RefusalKeys.Count == 3,
            "Expected three reasons and got: " + string.Join(", ", read.RefusalKeys));

        Assert.Contains(MetaRefusalKeys.NameMissing, read.RefusalKeys);
        Assert.Contains(MetaRefusalKeys.DescriptionMissing, read.RefusalKeys);
        Assert.Contains(MetaRefusalKeys.SeedMissing, read.RefusalKeys);
    }

    /// <summary>
    /// 🔴 ADR-60: a list or a block is not a missing field, and the refusal says which.
    /// </summary>
    /// <remarks>
    /// The refusal stood before too - these three are mandatory - but it said "no name"
    /// about a name the person could see in their file. The DoesNotContain is the half
    /// that holds the new sentence apart from the old one.
    /// </remarks>
    [Fact]
    public void ANameWrittenAsAListIsToldApartFromAMissingOne()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            new DocumentField("name", DocumentSequence.Of(new DocumentScalar("a-scenario"))),
            DocumentField.Of("description", "a description"),
            DocumentField.Of("seed", "1")));

        Assert.Equal([MetaRefusalKeys.NameIsNotASingleValue], read.RefusalKeys);
        Assert.DoesNotContain(MetaRefusalKeys.NameMissing, read.RefusalKeys);
    }

    [Fact]
    public void ADescriptionWrittenAsABlockIsToldApartFromAMissingOne()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", "a-scenario"),
            new DocumentField("description", DocumentMap.Of(DocumentField.Of("text", "x"))),
            DocumentField.Of("seed", "1")));

        Assert.Equal([MetaRefusalKeys.DescriptionIsNotASingleValue], read.RefusalKeys);
    }

    /// <summary>A seed written as a list is not a whole number, which is the true sentence.</summary>
    [Fact]
    public void ASeedWrittenAsAListIsNotAWholeNumberRatherThanMissing()
    {
        MetaReadResult read = MetaSection.Read(WithMeta(
            DocumentField.Of("name", "a-scenario"),
            DocumentField.Of("description", "a description"),
            new DocumentField("seed", DocumentSequence.Of(new DocumentScalar("1")))));

        Assert.Equal([MetaRefusalKeys.SeedIsNotAWholeNumber], read.RefusalKeys);
        Assert.DoesNotContain(MetaRefusalKeys.SeedMissing, read.RefusalKeys);
    }
}
