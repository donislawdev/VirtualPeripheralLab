using Vpl.Core.Scenarios;

namespace Vpl.Core.Verdicts;

/// <summary>
/// What a scenario's assertions section asks for, and what is wrong with it.
/// </summary>
/// <remarks>
/// Three lists rather than one, because they call for three different responses: run
/// with these, refuse the file, and warn while running. Folding the unknown names into
/// the raised ones would let a typo silently raise nothing.
/// </remarks>
public sealed record AssertionsReading
{
    /// <summary>Rule names the scenario raised, all of them known to this version.</summary>
    public required IReadOnlyList<string> Raised { get; init; }

    /// <summary>
    /// Names that are not in the catalogue, each paired with the nearest one that is.
    /// </summary>
    /// <remarks>
    /// 🔴 A CLOSED VOCABULARY, SO AN UNKNOWN NAME IS REFUSED RATHER THAN IGNORED. The
    /// format says unknown FIELDS are ignored for forward compatibility and unknown
    /// VALUES from a closed vocabulary are not - a scenario raising "data-integrety"
    /// would otherwise run with no assertion at all and report success.
    /// </remarks>
    public required IReadOnlyList<UnknownRuleName> Unknown { get; init; }

    /// <summary>
    /// Raised rules whose certainty is soft, which the tool has to warn about.
    /// </summary>
    /// <remarks>
    /// ⚠️ A WARNING, NOT A REFUSAL. The catalogue asks the tool to SAY SOMETHING when a
    /// soft rule is raised, because soft rules treated as hard are the source of the
    /// avalanche acceptance criterion 7 exists to prevent. Refusing would be worse: it
    /// is the user's call, and D5 puts the consequence axis squarely in their hands.
    /// </remarks>
    public required IReadOnlyList<string> SoftRulesRaised { get; init; }

    /// <summary>Positions, counted from one, of entries that are not a rule name at all.</summary>
    /// <remarks>
    /// 🔴 ADR-60. A list or a block inside the list, or an entry left empty, used to be
    /// skipped without a word - so a file that meant to raise a rule raised nothing and its
    /// run ended green. Refused like an unknown name and reported together with the unknown
    /// names, so that one run says everything wrong with the section.
    /// </remarks>
    public required IReadOnlyList<int> EntriesThatAreNotNames { get; init; }

    public bool AnythingUnknown => Unknown.Count > 0;

    /// <summary>Whether the section has to be refused: an unknown name, or an entry that is no name.</summary>
    public bool AnythingWrong => AnythingUnknown || EntriesThatAreNotNames.Count > 0;
}

/// <summary>A name the catalogue does not have, and the closest one it does.</summary>
public readonly record struct UnknownRuleName(string Typed, string? Nearest);

/// <summary>
/// Reads the assertions section of a scenario.
/// </summary>
/// <remarks>
/// Reads only what the format puts there and judges it against the catalogue - the
/// same division Timeline follows for the timeline. It fires nothing and decides no
/// exit code. Both belong to the caller.
/// </remarks>
public static class RequestedAssertions
{
    /// <summary>Reads the section, or reads an absent one as raising nothing.</summary>
    /// <remarks>
    /// A missing section means an empty list rather than an error, and that is D5 in
    /// one line: no rule is an assertion by default, so a scenario that says nothing
    /// raises nothing and a first run ends green.
    /// </remarks>
    public static AssertionsReading Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var raised = new List<string>();
        var unknown = new List<UnknownRuleName>();
        var soft = new List<string>();
        var notNames = new List<int>();
        int position = 0;

        foreach (DocumentNode entry in Entries(document))
        {
            position++;

            if (entry is not DocumentScalar { Value: { } name } || string.IsNullOrWhiteSpace(name))
            {
                notNames.Add(position);
                continue;
            }

            if (VerdictRules.Find(name) is not { } rule)
            {
                unknown.Add(new UnknownRuleName(name, VerdictRules.NearestName(name)));
                continue;
            }

            // Duplicates are read once rather than refused. A file listing a rule twice
            // asks for exactly what a file listing it once asks for, and refusing would
            // spend the reader's attention on something that changes no behaviour.
            if (!raised.Contains(rule.Name, StringComparer.Ordinal))
            {
                raised.Add(rule.Name);

                if (rule.Certainty == RuleCertainty.Soft)
                {
                    soft.Add(rule.Name);
                }
            }
        }

        return new AssertionsReading
        {
            Raised = raised,
            Unknown = unknown,
            SoftRulesRaised = soft,
            EntriesThatAreNotNames = notNames,
        };
    }

    /// <summary>
    /// The entries written under the top level assertions field, in document order.
    /// </summary>
    /// <remarks>
    /// TOP LEVEL ONLY, deliberately. The format puts this section at the root, and
    /// walking the whole document for the word would pick up an "assertions" key
    /// somebody nested inside a timeline step - a place the format gives it no meaning,
    /// where reading it would silently obey a line the file never promised.
    ///
    /// Every entry, whatever it holds - judging it is the caller's job. A section that is
    /// not a list yields none, and never arrives from a file: the loader refuses it first
    /// (ScenarioSections, ADR-60).
    /// </remarks>
    private static IEnumerable<DocumentNode> Entries(DocumentNode document)
    {
        if (document is not DocumentMap map)
        {
            yield break;
        }

        foreach (DocumentField field in map.Fields)
        {
            if (!string.Equals(field.Name, ScenarioSections.AssertionsField, StringComparison.Ordinal))
            {
                continue;
            }

            if (field.Value is not DocumentSequence sequence)
            {
                continue;
            }

            foreach (DocumentNode item in sequence.Items)
            {
                yield return item;
            }
        }
    }
}
