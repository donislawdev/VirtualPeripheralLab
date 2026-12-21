using System.Globalization;

namespace Vpl.Core.Scenarios;

/// <summary>
/// What version of the scenario contract a file declares, and whether we understand it.
/// </summary>
/// <remarks>
/// 🔴 THE FIELD IS `scenarioSchema` AND THE CONCEPT IS `schemaVersion` - ADR-52, and the
/// two names are different on purpose. The glossary carries one entry for the idea that
/// every artifact kind states its own contract version, because D16 gives four of them
/// independent versions; the key inside a scenario names WHICH artifact it belongs to,
/// which is what keeps it unambiguous once a repro file carries a scenario's timeline.
///
/// ⚠️ EVERY FILE THIS PROJECT SHIPPED USED THE OTHER SPELLING UNTIL 2026-09-08, because
/// nothing read the field at all and so nothing could disagree with the contract. That
/// is why a missing field reports whether the old spelling was there: our own examples
/// taught it, and format section 12 says a refusal names the nearest correct thing
/// rather than only listing what is allowed.
/// </remarks>
public static class SchemaVersion
{
    /// <summary>The key a scenario carries this in.</summary>
    public const string Field = "scenarioSchema";

    /// <summary>The spelling our own examples used before ADR-52 settled the name.</summary>
    /// <remarks>
    /// Named here rather than written into a message, so that the reader and the sentence
    /// cannot come to disagree about which spelling is the old one.
    /// </remarks>
    public const string FormerField = "schemaVersion";

    /// <summary>The one version this binary understands.</summary>
    /// <remarks>
    /// 🔴 ONE VERSION, NOT A RANGE, AND NO MIGRATION LAYER. Section 3a of the format
    /// promises that an OLDER version loads with a migration in memory - and there is no
    /// older version, because this is the first. Building the migration now would be a
    /// mechanism with nothing to migrate and no way to test it, which inviolable rule 16
    /// makes worse than its absence. The day a second version exists, that half of 3a
    /// gets built with a real case behind it.
    /// </remarks>
    public const int Understood = 1;

    /// <summary>Reads the declared version and says whether this binary can act on it.</summary>
    public static SchemaVersionResult Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap root)
        {
            return SchemaVersionResult.Missing(formerSpellingPresent: false);
        }

        DocumentNode? declared = Find(root, Field);

        if (declared is not DocumentScalar { Value: { } text })
        {
            // A field that is there but is a map or a list is as absent as one that is
            // not there at all: neither carries a version. Told apart from a missing
            // field by nothing, deliberately - the repair is the same sentence.
            return SchemaVersionResult.Missing(
                formerSpellingPresent: Find(root, FormerField) is not null);
        }

        if (!int.TryParse(text, CultureInfo.InvariantCulture, out int version))
        {
            return SchemaVersionResult.NotAWholeNumber(text);
        }

        if (version <= 0)
        {
            // Zero and below are not versions. Refused rather than treated as "older
            // than anything", which would send a file with a typo down the migration
            // path that does not exist.
            return SchemaVersionResult.NotPositive(text);
        }

        return version > Understood
            ? SchemaVersionResult.TooNew(version)
            : SchemaVersionResult.Understood(version);
    }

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

/// <summary>What reading the declared schema version came to.</summary>
public enum SchemaVersionVerdict
{
    /// <summary>The file declares a version this binary acts on.</summary>
    Understood,

    /// <summary>No version at all, which the format makes mandatory.</summary>
    Missing,

    /// <summary>Present and not a whole number.</summary>
    NotAWholeNumber,

    /// <summary>A whole number and not a version - zero or below.</summary>
    NotPositive,

    /// <summary>A version from a contract newer than this binary.</summary>
    TooNew,
}

/// <summary>The declared version, and what this binary makes of it.</summary>
public sealed record SchemaVersionResult
{
    private SchemaVersionResult()
    {
    }

    public SchemaVersionVerdict Verdict { get; private init; }

    /// <summary>The version read, or zero when none could be.</summary>
    public int Version { get; private init; }

    /// <summary>What the file said, when it said something unusable.</summary>
    public string? DeclaredText { get; private init; }

    /// <summary>
    /// Whether the file carries the spelling our own examples used before ADR-52.
    /// </summary>
    /// <remarks>
    /// Reported rather than accepted. Accepting both would be two spellings of one
    /// meaning, which this codebase refuses elsewhere for the same reason - but a person
    /// who copied one of our own scenarios deserves to be told exactly that, instead of
    /// being sent looking for a field they believe they wrote.
    /// </remarks>
    public bool FormerSpellingPresent { get; private init; }

    public bool IsUnderstood => this.Verdict == SchemaVersionVerdict.Understood;

    public static SchemaVersionResult Understood(int version) =>
        new() { Verdict = SchemaVersionVerdict.Understood, Version = version };

    public static SchemaVersionResult Missing(bool formerSpellingPresent) =>
        new() { Verdict = SchemaVersionVerdict.Missing, FormerSpellingPresent = formerSpellingPresent };

    public static SchemaVersionResult NotAWholeNumber(string declaredText) =>
        new() { Verdict = SchemaVersionVerdict.NotAWholeNumber, DeclaredText = declaredText };

    public static SchemaVersionResult NotPositive(string declaredText) =>
        new() { Verdict = SchemaVersionVerdict.NotPositive, DeclaredText = declaredText };

    public static SchemaVersionResult TooNew(int version) =>
        new() { Verdict = SchemaVersionVerdict.TooNew, Version = version };
}
