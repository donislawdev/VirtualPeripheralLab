using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// Holds what a scenario's assertions section is allowed to say, and what happens when
/// it says something else.
/// </summary>
public sealed class RequestedAssertionsTests
{
    private static DocumentNode WithAssertions(params string[] names) =>
        DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField(
                "assertions",
                new DocumentSequence([.. names.Select(name => (DocumentNode)new DocumentScalar(name))])));

    [Fact]
    public void AScenarioSayingNothingRaisesNothing()
    {
        // D5 in one line. No rule is an assertion by default, so a first run against
        // somebody's application ends green and they read the warnings instead of
        // switching the tool off.
        AssertionsReading reading = RequestedAssertions.Read(
            DocumentMap.Of(DocumentField.Of("scenarioSchema", "1")));

        Assert.Empty(reading.Raised);
        Assert.False(reading.AnythingUnknown);
    }

    [Fact]
    public void AKnownRuleIsRaised()
    {
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions(VerdictRules.DataIntegrity));

        Assert.Equal([VerdictRules.DataIntegrity], reading.Raised);
        Assert.False(reading.AnythingUnknown);
    }

    [Fact]
    public void AnUnknownRuleIsRefusedRatherThanSkipped()
    {
        // 🔴 THE FAILURE THIS PREVENTS IS SILENT. Rule names are a closed vocabulary, so
        // a scenario asserting "data-integrety" would otherwise raise nothing at all and
        // the run would report success for a check nobody made.
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions("data-integrety"));

        Assert.True(reading.AnythingUnknown);
        Assert.Empty(reading.Raised);
        Assert.Equal(VerdictRules.DataIntegrity, reading.Unknown.Single().Nearest);
    }

    [Fact]
    public void AWordThatIsNothingLikeARuleGetsNoSuggestion()
    {
        // ⚠️ THE CONTROL IN THE OTHER DIRECTION, and without it the suggestion is
        // worthless: a mechanism that always names a nearest rule sends somebody hunting
        // for a typo in a word they never meant as a rule name at all.
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions("banana"));

        Assert.True(reading.AnythingUnknown);
        Assert.Null(reading.Unknown.Single().Nearest);
    }

    [Fact]
    public void RaisingASoftRuleIsAllowedAndReported()
    {
        // Allowed because D5 makes the consequence axis the user's call. Reported
        // because soft rules treated as hard are the source of the avalanche acceptance
        // criterion 7 exists to prevent.
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions(VerdictRules.RetryStorm));

        Assert.Equal([VerdictRules.RetryStorm], reading.Raised);
        Assert.Equal([VerdictRules.RetryStorm], reading.SoftRulesRaised);
    }

    [Fact]
    public void RaisingAHardRuleIsNotWarnedAbout()
    {
        // The other half of the pair. Without it "soft" could be every rule and the test
        // above would still pass, turning a targeted warning into noise on every run.
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions(VerdictRules.DataIntegrity));

        Assert.Empty(reading.SoftRulesRaised);
    }

    [Fact]
    public void ARuleNamedTwiceIsRaisedOnce()
    {
        AssertionsReading reading = RequestedAssertions.Read(
            WithAssertions(VerdictRules.DataIntegrity, VerdictRules.DataIntegrity));

        Assert.Equal([VerdictRules.DataIntegrity], reading.Raised);
    }

    [Fact]
    public void AnAssertionsListNestedSomewhereElseIsNotObeyed()
    {
        // 🔴 TOP LEVEL ONLY, AND THIS IS A SECURITY SHAPED RULE RATHER THAN A TIDINESS
        // ONE. The format puts this section at the root. A walker hunting the word
        // anywhere would obey a list nested inside a timeline step - a place the format
        // gives it no meaning - so a file could raise assertions in a way its author
        // never wrote and no reader of the format would expect.
        DocumentNode nested = DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField(
                "timeline",
                new DocumentSequence(
                [
                    DocumentMap.Of(
                        DocumentField.Of("apply", "write-error"),
                        new DocumentField(
                            "assertions",
                            new DocumentSequence([new DocumentScalar(VerdictRules.DataIntegrity)]))),
                ])));

        AssertionsReading reading = RequestedAssertions.Read(nested);

        Assert.Empty(reading.Raised);
        Assert.False(reading.AnythingUnknown);
    }

    [Fact]
    public void EveryRuleThisVersionKnowsIsOneTheCatalogueDocumentWritesDown()
    {
        // 🔴 THE VOCABULARY IS PUBLIC, so the code and the document have to agree about
        // it or a scenario written from the documentation is refused by the tool. Read
        // from the file rather than restated here, because a second copy of nine names
        // is a second thing to keep in step.
        //
        // The catalogue is kept outside the repository, so a checkout on a CI runner does not
        // have it. There the test says it was skipped and why. Anywhere else a missing
        // catalogue is a failure, so a moved or renamed file cannot quietly turn this off.
        string cataloguePath = Path.Combine(RepositoryRoot(), "docs", "katalog-werdyktow.md");
        Assert.SkipWhen(
            !File.Exists(cataloguePath) && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "The verdict catalogue lives outside the repository, so a CI checkout cannot compare against it.");
        string catalogue = File.ReadAllText(cataloguePath);

        string[] documented =
        [
            .. Regex.Matches(catalogue, @"^### `([a-z][a-z-]+)`", RegexOptions.Multiline)
                .Select(match => match.Groups[1].Value)
        ];

        // The floor: a catalogue that failed to parse yields nothing, and nothing
        // violates nothing. This project has measured that shape twice.
        Assert.True(documented.Length >= VerdictRules.All.Count, "The catalogue parsed as too few rules.");

        string[] inCodeOnly =
        [
            .. VerdictRules.All.Select(rule => rule.Name).Except(documented, StringComparer.Ordinal)
        ];

        Assert.True(
            inCodeOnly.Length == 0,
            "Rules this version knows that the catalogue does not name: " + string.Join(", ", inCodeOnly));

        string[] documentedOnly = [.. documented.Except(VerdictRules.All.Select(rule => rule.Name), StringComparer.Ordinal)];

        Assert.True(
            documentedOnly.Length == 0,
            "Rules the catalogue names that this version does not carry: " + string.Join(", ", documentedOnly));
    }

    private static DocumentNode WithEntries(params DocumentNode[] entries) =>
        DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField("assertions", DocumentSequence.Of(entries)));

    /// <summary>
    /// 🔴 B01, ADR-60: an entry that is no rule name is refused, never skipped.
    /// </summary>
    /// <remarks>
    /// THE FAILURE IS THE SAME SILENT GREEN AS THE UNKNOWN NAME ABOVE, by another route. A
    /// list or a block written as an entry, or an entry left empty, raised nothing and said
    /// nothing, so a run the author meant to stop on a broken rule ended green.
    /// </remarks>
    [Fact]
    public void EveryEntryThatIsNoNameIsRefusedByItsPosition()
    {
        AssertionsReading reading = RequestedAssertions.Read(WithEntries(
            new DocumentScalar(VerdictRules.DataIntegrity),
            DocumentSequence.Of(new DocumentScalar(VerdictRules.DataIntegrity)),
            DocumentMap.Of(DocumentField.Of("rule", VerdictRules.DataIntegrity)),
            new DocumentScalar(string.Empty),
            new DocumentScalar("   ")));

        Assert.Equal([2, 3, 4, 5], reading.EntriesThatAreNotNames);
        Assert.True(reading.AnythingWrong);

        // The good entry is still read, so a person fixing the four sees no new complaint
        // about the one they already wrote right.
        Assert.Equal([VerdictRules.DataIntegrity], reading.Raised);
    }

    /// <summary>Entries that are no name and names that are unknown, both in one reading.</summary>
    [Fact]
    public void AnEntryThatIsNoNameAndAnUnknownNameAreReportedTogether()
    {
        AssertionsReading reading = RequestedAssertions.Read(WithEntries(
            new DocumentScalar("data-integrety"),
            DocumentSequence.Of()));

        Assert.Equal([2], reading.EntriesThatAreNotNames);
        Assert.Equal("data-integrety", reading.Unknown.Single().Typed);
        Assert.True(reading.AnythingWrong);
    }

    /// <summary>The negative control: good entries leave nothing wrong.</summary>
    [Fact]
    public void KnownNamesLeaveNothingWrong()
    {
        AssertionsReading reading = RequestedAssertions.Read(WithAssertions(VerdictRules.DataIntegrity));

        Assert.Empty(reading.EntriesThatAreNotNames);
        Assert.False(reading.AnythingWrong);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root could not be located.");
    }
}
