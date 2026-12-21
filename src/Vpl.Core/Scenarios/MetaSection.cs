using System.Globalization;

namespace Vpl.Core.Scenarios;

/// <summary>
/// Reads the meta block of a scenario: what it is called, what it reproduces, and the
/// seed every random decision of a run comes from.
/// </summary>
/// <remarks>
/// 🔴 THREE MANDATORY FIELDS AND NOT ONE OPTIONAL - format sections 5 and 9a. The seed
/// is the one that will be missed: it is mandatory EVEN IN A SCENARIO WITH NOTHING
/// RANDOM IN IT, because an optional seed means half the library has none, and then the
/// promise of reproducibility is conditional in a way nobody reading a file can see.
/// Not one of the six scenarios this project shipped had it, which is what that argument
/// looks like when it comes true.
///
/// ⚠️ EVERY REASON AT ONCE, never the first one. Format section 12: fixing one error per
/// run is the cheapest way to put somebody off a tool. The device reader answers with a
/// single refusal because its fields are judged against each other; these three are
/// independent, so there is nothing to stop them being reported together.
///
/// WHAT THIS DELIBERATELY DOES NOT CHECK, said rather than left to be discovered: that
/// `name` is kebab-case, and that it is unique within the library. The contract asks for
/// both in one row and the second is not answerable from one file - so enforcing the
/// first alone and calling the row honoured would be a small version of exactly the
/// defect this reader was written to repair. ADR-52 names it as a gap.
/// </remarks>
public static class MetaSection
{
    /// <summary>The section this lives in.</summary>
    public const string Field = "meta";

    private const string NameField = "name";
    private const string DescriptionField = "description";
    private const string SeedField = "seed";

    /// <summary>Reads the meta block, or says everything that is wrong with it.</summary>
    public static MetaReadResult Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap root || Find(root, Field) is not DocumentMap meta)
        {
            // A meta that is a scalar or a list never reaches here from a file: the loader
            // refuses it first, by name (ScenarioSections, ADR-60). Handed a document some
            // other way it is as absent as one that is not there - neither can carry three
            // named fields.
            return MetaReadResult.Refused([MetaRefusalKeys.SectionMissing]);
        }

        var refusals = new List<string>(3);

        // 🔴 ADR-60: A LIST OR A BLOCK IS NOT A MISSING FIELD. Until 2026-11-02 each of the
        // three came back from Scalar as null, so `name: [x]` was told it had no name - a
        // sentence that sends somebody looking for a line they can see. The refusal stood
        // either way; it now says what is wrong.
        string? name = Scalar(meta, NameField);
        if (IsNotASingleValue(meta, NameField))
        {
            refusals.Add(MetaRefusalKeys.NameIsNotASingleValue);
        }
        else if (string.IsNullOrWhiteSpace(name))
        {
            refusals.Add(MetaRefusalKeys.NameMissing);
        }

        string? description = Scalar(meta, DescriptionField);
        if (IsNotASingleValue(meta, DescriptionField))
        {
            refusals.Add(MetaRefusalKeys.DescriptionIsNotASingleValue);
        }
        else if (string.IsNullOrWhiteSpace(description))
        {
            refusals.Add(MetaRefusalKeys.DescriptionMissing);
        }

        long seed = 0;
        string? seedText = Scalar(meta, SeedField);

        if (IsNotASingleValue(meta, SeedField))
        {
            // The sentence the number fields of the timeline give a list as well: whatever
            // it is, it is not a whole number, and that is true.
            refusals.Add(MetaRefusalKeys.SeedIsNotAWholeNumber);
        }
        else if (seedText is null)
        {
            refusals.Add(MetaRefusalKeys.SeedMissing);
        }
        else if (!long.TryParse(seedText, CultureInfo.InvariantCulture, out seed))
        {
            // 🔴 THE VALUE IS NOT QUOTED BACK FROM HERE. Whatever a stranger wrote goes
            // through the surface that renders this, which escapes it - the core hands
            // over a key and the text, and never a finished sentence.
            refusals.Add(MetaRefusalKeys.SeedIsNotAWholeNumber);
        }

        return refusals.Count > 0
            ? MetaReadResult.Refused(refusals)
            : MetaReadResult.Accepted(new ScenarioMeta(name!, description!, seed));
    }

    private static string? Scalar(DocumentMap map, string name) =>
        Find(map, name) is DocumentScalar scalar ? scalar.Value : null;

    private static bool IsNotASingleValue(DocumentMap map, string name) =>
        Find(map, name) is DocumentMap or DocumentSequence;

    private static DocumentNode? Find(DocumentMap map, string name)
    {
        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, name, StringComparison.Ordinal))
            {
                return field.Value;
            }
        }

        return null;
    }
}

/// <summary>Why a meta block was refused. Keys, never sentences.</summary>
public static class MetaRefusalKeys
{
    /// <summary>There is no meta block, or it is not a block.</summary>
    public const string SectionMissing = "error.meta.sectionMissing";

    /// <summary>The scenario does not say what it is called.</summary>
    public const string NameMissing = "error.meta.nameMissing";

    /// <summary>`name` is there, written as a list or a block. ADR-60.</summary>
    public const string NameIsNotASingleValue = "error.meta.nameIsNotASingleValue";

    /// <summary>The scenario does not say what real problem it reproduces.</summary>
    public const string DescriptionMissing = "error.meta.descriptionMissing";

    /// <summary>`description` is there, written as a list or a block. ADR-60.</summary>
    public const string DescriptionIsNotASingleValue = "error.meta.descriptionIsNotASingleValue";

    /// <summary>No seed, which the format makes mandatory even without randomness.</summary>
    public const string SeedMissing = "error.meta.seedMissing";

    /// <summary>A seed that is present and is not a whole number.</summary>
    public const string SeedIsNotAWholeNumber = "error.meta.seedIsNotAWholeNumber";
}

/// <summary>What a scenario says about itself.</summary>
/// <remarks>
/// The seed travels with the name and the description rather than on its own, because it
/// is read from the same block in the same pass, and a second reader for one field would
/// be a second place to get the block's shape wrong.
/// </remarks>
public sealed record ScenarioMeta(string Name, string Description, long Seed);

/// <summary>The meta block, or everything that is wrong with it.</summary>
public sealed record MetaReadResult
{
    private MetaReadResult()
    {
    }

    /// <summary>What the scenario says about itself, when it says all of it.</summary>
    public ScenarioMeta? Meta { get; private init; }

    /// <summary>Every reason this block was refused, in the order they were found.</summary>
    public IReadOnlyList<string> RefusalKeys { get; private init; } = [];

    public bool IsAccepted => this.Meta is not null;

    public static MetaReadResult Accepted(ScenarioMeta meta) => new() { Meta = meta };

    public static MetaReadResult Refused(IReadOnlyList<string> refusalKeys) =>
        new() { RefusalKeys = refusalKeys };
}
