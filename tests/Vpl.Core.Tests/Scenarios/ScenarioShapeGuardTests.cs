using Vpl.Core;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// Protects the shape of the scenario format: a scenario can describe what to
/// break, never how to start a process.
/// </summary>
/// <remarks>
/// The mutation is adding a command field to a test document and checking that it
/// is refused. Removing the guard makes that document load.
///
/// The risk here runs in BOTH directions and the tests cover both. Too narrow and
/// a command field slips through, which turns the decision behind this guard back
/// into prose. Too wide and unknown fields start being refused, which breaks the
/// forward compatibility half of the same contract - a consumer that refuses the
/// first field it has not seen breaks every future extension of the format.
/// </remarks>
public sealed class ScenarioShapeGuardTests
{
    /// <summary>A document that is fine, used as the base for the negative cases.</summary>
    private static DocumentMap ValidScenario() =>
        DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField("device", DocumentMap.Of(
                DocumentField.Of("sizeBytes", "67108864"),
                DocumentField.Of("removable", "true"))),
            new DocumentField("timeline", DocumentSequence.Of(
                DocumentMap.Of(DocumentField.Of("apply", "write-error")))));

    [Fact]
    public void CleanScenario_IsAccepted()
    {
        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(ValidScenario());

        Assert.True(decision.IsAccepted);
        Assert.Null(decision.OffendingField);
        Assert.Equal(ExitCode.Ok, decision.ExitCode);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("exec")]
    [InlineData("run")]
    [InlineData("binary")]
    public void ScenarioCarryingANamedForbiddenField_IsRefused(string forbidden)
    {
        var document = DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            DocumentField.Of(forbidden, @"C:\tool\app.exe"));

        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);

        Assert.False(decision.IsAccepted);
        Assert.Equal(forbidden, decision.OffendingField);
    }

    [Fact]
    public void ForbiddenFieldNestedDeeperInTheDocument_IsStillRefused()
    {
        // A check that only looked at the top level would be bypassed by moving the
        // field one line deeper, which is the ordinary shape of this format rather
        // than a clever trick.
        var document = DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            new DocumentField("timeline", DocumentSequence.Of(
                DocumentMap.Of(
                    DocumentField.Of("apply", "write-error"),
                    new DocumentField("with", DocumentMap.Of(
                        DocumentField.Of("command", "rm -rf /")))))));

        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);

        Assert.False(decision.IsAccepted);
        Assert.Equal("command", decision.OffendingField);
    }

    [Theory]
    [InlineData("Command")]
    [InlineData("COMMAND")]
    [InlineData("  command  ")]
    public void ForbiddenFieldSpelledDifferently_IsStillRefused(string spelling)
    {
        // A looser match means more refusals, which is the safe direction here. This
        // is the opposite of the device identity comparison, where a looser match
        // would widen what the tool is willing to touch.
        var document = DocumentMap.Of(DocumentField.Of(spelling, "anything"));

        Assert.False(ScenarioShapeGuard.Inspect(document).IsAccepted);
    }

    [Fact]
    public void DuplicateFieldWhereTheSecondIsForbidden_IsRefused()
    {
        // If the document model were a dictionary, one of these would already be gone
        // by the time the guard looked, and the guard would inspect a document that
        // is not the one on disk.
        var document = DocumentMap.Of(
            DocumentField.Of("apply", "write-error"),
            DocumentField.Of("apply", "no-space"),
            DocumentField.Of("command", "app.exe"));

        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);

        Assert.False(decision.IsAccepted);
        Assert.Equal("command", decision.OffendingField);
    }

    /// <summary>
    /// The other direction, and the one that is easy to forget. Refusing unknown
    /// fields would break the forward compatibility half of the contract just as
    /// surely as letting a command field through breaks the safety half.
    /// </summary>
    [Theory]
    [InlineData("somethingAddedInAFutureVersion")]
    [InlineData("notes")]
    [InlineData("author")]
    public void UnknownButHarmlessField_IsIgnoredRatherThanRefused(string unknownField)
    {
        var document = DocumentMap.Of(
            DocumentField.Of("scenarioSchema", "1"),
            DocumentField.Of(unknownField, "some value"),
            new DocumentField("timeline", DocumentSequence.Of(
                DocumentMap.Of(
                    DocumentField.Of("apply", "write-error"),
                    DocumentField.Of(unknownField, "again")))));

        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);

        Assert.True(decision.IsAccepted);
    }

    [Fact]
    public void ScalarValueThatLooksLikeACommand_IsNotRefused()
    {
        // The guard judges field NAMES, not values. A label that happens to read like
        // a command line is not a way to start anything, and refusing it would make
        // the guard fire on documents that are perfectly safe.
        var document = DocumentMap.Of(
            DocumentField.Of("name", @"copy C:\photos to device"));

        Assert.True(ScenarioShapeGuard.Inspect(document).IsAccepted);
    }

    [Fact]
    public void Refusal_EndsTheRunWithConfig()
    {
        var document = DocumentMap.Of(DocumentField.Of("command", "app.exe"));

        ScenarioShapeDecision decision = ScenarioShapeGuard.Inspect(document);

        // The repair is to fix the file, which is exactly what this code means.
        Assert.Equal(ExitCode.Config, decision.ExitCode);
        Assert.Equal(3, (int)decision.ExitCode);
    }

    [Fact]
    public void Refusal_CarriesTranslationKeyNeverUserFacingText()
    {
        ScenarioShapeDecision decision =
            ScenarioShapeGuard.Inspect(DocumentMap.Of(DocumentField.Of("command", "app.exe")));

        string key = Assert.IsType<string>(decision.MessageKey);
        Assert.StartsWith("error.", key, StringComparison.Ordinal);
        Assert.DoesNotContain(' ', key);
    }

    [Fact]
    public void EveryNamedFieldFromTheFormatDocument_IsOnTheList()
    {
        // The format document names these four explicitly. If somebody trims the list,
        // this test says which promise stopped being kept.
        foreach (string named in new[] { "command", "exec", "run", "binary" })
        {
            Assert.True(ForbiddenFields.Contains(named), named);
        }
    }
}
