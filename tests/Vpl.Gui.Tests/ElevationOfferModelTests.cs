using Vpl.Adapters.Launch;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>When the run screen offers a restart as administrator, and what it says around one.</summary>
public sealed class ElevationOfferModelTests
{
    /// <summary>
    /// Exactly when the run as filled in would be refused for want of rights - a run with an
    /// application, in a window without them. With the rights, or with nothing to create, nothing
    /// is offered and Run stays as it was.
    /// </summary>
    [Theory]
    [InlineData(false, @"C:\app\app.exe", true)]
    [InlineData(false, @"C:\profiles\app.yaml", true)]
    [InlineData(true, @"C:\app\app.exe", false)]
    [InlineData(false, "", false)]
    [InlineData(false, "   ", false)]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    public void TheOfferStandsOnlyForARunThatWouldBeRefused(bool hasRights, string? application, bool offered) =>
        Assert.Equal(offered, RunScreenModel.OffersElevation(hasRights, application));

    /// <summary>The offer and the launch must never disagree about what "a run with an application" is.</summary>
    [Theory]
    [InlineData(@"C:\app\app.exe")]
    [InlineData(@"C:\profiles\app.yaml")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void TheOfferAndTheLaunchAgreeOnWhatNamesAnApplication(string? application) =>
        Assert.Equal(ApplicationChoice.LaunchFor(application) is not null, RunScreenModel.OffersElevation(false, application));

    [Fact]
    public void ANewWindowThatStartedLeavesNothingToSay() =>
        Assert.Null(RunScreenModel.ElevationAnswerText(new ElevatedRestartAnswer(ElevatedRestartOutcome.Started, string.Empty), "en"));

    /// <summary>A "no" to the prompt is the person's answer and must not read as a failure.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void ADeclinedPromptReadsAsAnAnswer(string culture)
    {
        string? text = RunScreenModel.ElevationAnswerText(new ElevatedRestartAnswer(ElevatedRestartOutcome.Declined, string.Empty), culture);

        Assert.Equal(UiStrings.Render(UiStrings.ElevationDeclined, culture), text);
    }

    [Fact]
    public void AFailureCarriesTheSystemsWords()
    {
        string? text = RunScreenModel.ElevationAnswerText(new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, "The file cannot be accessed by the system."), "en");

        Assert.NotNull(text);
        Assert.EndsWith("The file cannot be accessed by the system.", text, StringComparison.Ordinal);
    }

    /// <summary>Without words from the system the sentence ends where its own words end, with no dangling space.</summary>
    [Fact]
    public void AFailureWithoutWordsEndsCleanly()
    {
        string? text = RunScreenModel.ElevationAnswerText(new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, string.Empty), "en");

        Assert.NotNull(text);
        Assert.Equal(text.TrimEnd(), text);
    }

    [Fact]
    public void AFormThatArrivedWholeLeavesNothingToSay() =>
        Assert.Null(RunScreenModel.HandoverNotice(refused: false, [], "en"));

    [Fact]
    public void ARefusedFormIsSaid() =>
        Assert.Equal(UiStrings.Render(UiStrings.HandoverRefused, "pl"), RunScreenModel.HandoverNotice(refused: true, [], "pl"));

    /// <summary>A field left behind is named the way the screen labels it, so a person can find the empty one.</summary>
    [Fact]
    public void AFieldLeftBehindIsNamedByItsLabel()
    {
        string? text = RunScreenModel.HandoverNotice(refused: false, [FormField.Application, FormField.MountFolder], "en");

        Assert.NotNull(text);
        Assert.Contains(UiStrings.Render(UiStrings.ApplicationFileLabel, "en"), text, StringComparison.Ordinal);
        Assert.Contains(UiStrings.Render(UiStrings.MountFolderLabel, "en"), text, StringComparison.Ordinal);
        Assert.DoesNotContain(UiStrings.Render(UiStrings.ScenarioFileLabel, "en"), text, StringComparison.Ordinal);
    }
}
