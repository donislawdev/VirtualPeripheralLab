using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// The version a scenario declares, and the five different things it can come to.
/// </summary>
/// <remarks>
/// 🔴 THE SPLIT IS THE SUBJECT, NOT THE PARSING. Four of these verdicts say "repair the
/// file" and one says the opposite: the file is right and this binary is old. They end
/// in different exit codes for that reason, and a reader that collapsed them would send
/// somebody editing a scenario that has nothing wrong with it. ADR-52.
/// </remarks>
public sealed class SchemaVersionTests
{
    private static DocumentMap Document(params DocumentField[] fields) => DocumentMap.Of(fields);

    [Fact]
    public void TheVersionThisBinaryUnderstandsIsAccepted()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("scenarioSchema", "1")));

        Assert.Equal(SchemaVersionVerdict.Understood, read.Verdict);
        Assert.True(read.IsUnderstood);
        Assert.Equal(1, read.Version);
    }

    /// <summary>A file with no version at all is a file to repair.</summary>
    [Fact]
    public void AFileWithNoVersionIsRefused()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("device", "x")));

        Assert.Equal(SchemaVersionVerdict.Missing, read.Verdict);
        Assert.False(read.IsUnderstood);
        Assert.False(read.FormerSpellingPresent);
    }

    /// <summary>
    /// The spelling this project's own examples used is NAMED rather than ignored.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ASSERTION IS THE FLAG AND THE VERDICT TOGETHER, and the pair is the point.
    /// Accepting the old spelling would be two spellings of one meaning, which this
    /// codebase refuses elsewhere for the same reason - so the verdict stays Missing. But
    /// every scenario this project shipped carried it until 2026-09-08, so a person
    /// hitting this is looking at a field they believe they wrote, and format section 12
    /// says a refusal names the nearest correct thing.
    /// </remarks>
    [Fact]
    public void TheFormerSpellingIsRefusedAndSaidOutLoud()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("schemaVersion", "1")));

        Assert.Equal(SchemaVersionVerdict.Missing, read.Verdict);
        Assert.True(read.FormerSpellingPresent, "The old spelling was there and went unmentioned.");
    }

    [Fact]
    public void AVersionThatIsNotAWholeNumberIsRefusedAndQuoted()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("scenarioSchema", "one")));

        Assert.Equal(SchemaVersionVerdict.NotAWholeNumber, read.Verdict);
        Assert.Equal("one", read.DeclaredText);
    }

    /// <summary>Zero is not a version, and is not "older than everything" either.</summary>
    /// <remarks>
    /// ⚠️ THE DIRECTION MATTERS. Treating zero as an old version would send a file with a
    /// typo down the migration path section 3a describes - which does not exist, because
    /// there is no older version to migrate from.
    /// </remarks>
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void AVersionAtOrBelowZeroIsRefused(string declared)
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("scenarioSchema", declared)));

        Assert.Equal(SchemaVersionVerdict.NotPositive, read.Verdict);
        Assert.Equal(declared, read.DeclaredText);
    }

    /// <summary>
    /// 🔴 A version from a newer contract is the one finding that is not about the file.
    /// </summary>
    /// <remarks>
    /// The version is kept rather than only the verdict, because the sentence has to say
    /// which version the file is written in and which one this tool knows. "Too new" with
    /// neither number is a refusal a person cannot act on.
    /// </remarks>
    [Fact]
    public void AVersionFromANewerContractIsToldApartFromAWrongOne()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(DocumentField.Of("scenarioSchema", "2")));

        Assert.Equal(SchemaVersionVerdict.TooNew, read.Verdict);
        Assert.Equal(2, read.Version);
        Assert.NotEqual(SchemaVersion.Understood, read.Version);
    }

    /// <summary>A version that is a block rather than a value carries none.</summary>
    /// <remarks>
    /// Told apart from an absent field by nothing at all, and deliberately: the repair is
    /// the same sentence, and a second verdict for it would be a second thing to say
    /// about one mistake.
    /// </remarks>
    [Fact]
    public void AVersionThatIsNotAValueIsAsAbsentAsNone()
    {
        SchemaVersionResult read = SchemaVersion.Read(
            Document(new DocumentField(
                "scenarioSchema", DocumentMap.Of(DocumentField.Of("value", "1")))));

        Assert.Equal(SchemaVersionVerdict.Missing, read.Verdict);
    }
}
