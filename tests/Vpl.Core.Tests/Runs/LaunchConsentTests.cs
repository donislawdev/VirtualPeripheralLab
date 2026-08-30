using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Whether a run may start the application under test.
/// </summary>
/// <remarks>
/// 🔴 THE BRANCH THAT MATTERS IS THE ONE NOBODY CAN REACH BY HAND: a pipeline, where
/// there is no terminal to answer a question. That is where consent has to default to
/// no, and it is exactly the path a person testing by hand would never walk. Keeping
/// the decision in the core is what makes these assertions possible at all.
/// </remarks>
public sealed class LaunchConsentTests
{
    [Fact]
    public void NoProfileMeansThereIsNothingToDecide()
    {
        // Not a refusal. "You may not" and "you did not ask" send a reader somewhere
        // completely different, and folding them together would report the ordinary
        // case as a denial.
        LaunchConsent.Decision decision =
            LaunchConsent.For(profileGiven: false, canAskAPerson: true, consentGivenInAdvance: false);

        Assert.Equal(LaunchConsent.Decision.NothingToLaunch, decision);
        Assert.Null(LaunchConsent.StoppingCode(decision));
    }

    [Fact]
    public void APersonAtATerminalIsAsked()
    {
        LaunchConsent.Decision decision =
            LaunchConsent.For(profileGiven: true, canAskAPerson: true, consentGivenInAdvance: false);

        Assert.Equal(LaunchConsent.Decision.AskThePerson, decision);
        Assert.Null(LaunchConsent.StoppingCode(decision));
    }

    /// <summary>
    /// 🔴 The one that matters. No terminal, no flag, no launch.
    /// </summary>
    /// <remarks>
    /// D19 point 4, widened to the launch profile by ADR-30: in a non-interactive
    /// session consent cannot be given, so the answer is no by default. A version that
    /// launched here would run somebody's binary in a pipeline with nobody having said
    /// yes - and the tool runs with administrator rights, so it would do it elevated.
    /// </remarks>
    [Fact]
    public void WithNobodyToAskAndNoFlagTheAnswerIsNo()
    {
        LaunchConsent.Decision decision =
            LaunchConsent.For(profileGiven: true, canAskAPerson: false, consentGivenInAdvance: false);

        Assert.Equal(LaunchConsent.Decision.Refused, decision);
        Assert.Equal(ExitCode.LaunchRefused, LaunchConsent.StoppingCode(decision));
        Assert.Equal(21, (int)ExitCode.LaunchRefused);
    }

    [Fact]
    public void ConsentGivenInAdvanceUnlocksANonInteractiveRun()
    {
        // The flag exists so a pipeline CAN launch, given somebody set it up on
        // purpose. Without this the rule above would make the launch mode unusable in
        // continuous integration, which D3 requires to work from v1.
        LaunchConsent.Decision decision =
            LaunchConsent.For(profileGiven: true, canAskAPerson: false, consentGivenInAdvance: true);

        Assert.Equal(LaunchConsent.Decision.AlreadyConsented, decision);
        Assert.Null(LaunchConsent.StoppingCode(decision));
    }

    [Fact]
    public void ConsentGivenInAdvanceAlsoSkipsTheQuestion()
    {
        // Somebody who already said yes in the command is not asked again. Left the
        // other way round, a run with the flag would still block on a prompt.
        LaunchConsent.Decision decision =
            LaunchConsent.For(profileGiven: true, canAskAPerson: true, consentGivenInAdvance: true);

        Assert.Equal(LaunchConsent.Decision.AlreadyConsented, decision);
    }

    /// <summary>
    /// Only a refusal stops the run, asserted across every decision rather than one.
    /// </summary>
    /// <remarks>
    /// A stopping code on a decision that means "carry on" would invite a caller to end
    /// a healthy run on it. Checked over the whole enum so that a value added later
    /// cannot quietly acquire one.
    /// </remarks>
    [Fact]
    public void NoDecisionOtherThanRefusalStopsTheRun()
    {
        foreach (LaunchConsent.Decision decision in Enum.GetValues<LaunchConsent.Decision>())
        {
            ExitCode? code = LaunchConsent.StoppingCode(decision);

            Assert.True(
                decision == LaunchConsent.Decision.Refused ? code is not null : code is null,
                $"{decision} returned {code?.ToString() ?? "no code"}.");
        }
    }
}

/// <summary>
/// The local profile, and the inversion it holds with the scenario's forbidden names.
/// </summary>
public sealed class LaunchProfileTests
{
    [Fact]
    public void AProfileWithoutAnExecutableCannotStartAnything()
    {
        var profile = new LaunchProfile { Arguments = ["--go"] };

        Assert.False(profile.CanStartAnything);
        Assert.Equal([ProfileFields.Executable], profile.MissingForLaunch);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyExecutableCountsAsAbsentRatherThanAsAName(string executable)
    {
        // A profile carrying blanks is incomplete, not a request to start a program
        // called nothing. The device model settled the same question the same way.
        Assert.False(new LaunchProfile { Executable = executable }.CanStartAnything);
    }

    [Fact]
    public void ArgumentsAndAWorkingDirectoryAreGenuinelyOptional()
    {
        // A program with neither is an ordinary case. Demanding them would invent a
        // requirement the format does not have.
        var profile = new LaunchProfile { Executable = "app.exe" };

        Assert.True(profile.CanStartAnything);
        Assert.Empty(profile.MissingForLaunch);
    }

    [Fact]
    public void TheDisplayLineKeepsTheArgumentsInOrder()
    {
        var profile = new LaunchProfile { Executable = "app.exe", Arguments = ["copy", "E:\\"] };

        Assert.Equal("app.exe copy E:\\", profile.CommandForDisplay);
    }

    [Fact]
    public void TheDisplayLineAddsNoQuotingOfItsOwn()
    {
        // Looking wrong is the correct outcome here. The person is being asked to check
        // what is about to run, so a tidied line that hides where one argument ends
        // would serve them worse than the raw pieces.
        var profile = new LaunchProfile { Executable = "a b.exe", Arguments = ["c d"] };

        Assert.Equal("a b.exe c d", profile.CommandForDisplay);
    }

    /// <summary>
    /// 🔴 The inversion, asserted rather than described in a comment.
    /// </summary>
    /// <remarks>
    /// Every name a launch profile is read from must be a name a SCENARIO refuses.
    /// Otherwise a field could be added here that a scenario would silently accept -
    /// and then a downloaded scenario would carry half a launch profile past the guard
    /// that exists to stop exactly that.
    ///
    /// This is the cheapest possible check for the most expensive possible slip: two
    /// lists in two files that have to stay opposite.
    /// </remarks>
    [Fact]
    public void EveryProfileFieldIsANameAScenarioRefuses()
    {
        string[] profileFields =
        [
            ProfileFields.Executable,
            ProfileFields.Arguments,
            ProfileFields.WorkingDirectory,
        ];

        var accepted = profileFields.Where(name => !ForbiddenFields.Contains(name)).ToArray();

        Assert.True(
            accepted.Length == 0,
            "A scenario would accept these launch profile fields: " + string.Join(", ", accepted));
    }

    /// <summary>The floor. An empty list of fields would pass the check above.</summary>
    [Fact]
    public void TheInversionCheckIsLookingAtRealFieldNames()
    {
        Assert.False(string.IsNullOrWhiteSpace(ProfileFields.Executable));
        Assert.False(string.IsNullOrWhiteSpace(ProfileFields.Arguments));
        Assert.False(string.IsNullOrWhiteSpace(ProfileFields.WorkingDirectory));

        // And the guard it leans on is not vacuously true either.
        Assert.NotEmpty(ForbiddenFields.KnownNames);
    }
}
