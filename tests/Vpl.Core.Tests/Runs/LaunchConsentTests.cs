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

    /// <summary>
    /// 🔴 ADR-61: every program Windows would choose by itself, rather than run as written.
    /// </summary>
    /// <remarks>
    /// Each row is a way the program that starts could differ from the one the screen
    /// shows, and the measured ones are named. A bare name and a relative path are looked
    /// up from this tool's own folder and the folder it was started from, never from the
    /// working directory. A path with no extension runs the .exe beside it, against what
    /// the documentation says. A batch file goes to cmd.exe, which read one argument as two
    /// commands. Leading and trailing spaces are trimmed by .NET before Windows sees the
    /// name, and an environment variable is never expanded, so neither runs as written.
    /// </remarks>
    [Theory]
    [InlineData("app.exe")]
    [InlineData("app")]
    [InlineData("sub\\app.exe")]
    [InlineData("..\\app.exe")]
    [InlineData("C:app.exe")]
    [InlineData("\\Tools\\app.exe")]
    [InlineData("C:\\Tools\\app")]
    [InlineData("C:\\Tools\\run.cmd")]
    [InlineData("C:\\Tools\\run.bat")]
    [InlineData("C:\\Tools\\run.CMD")]
    [InlineData("C:\\Tools\\app.exe.")]
    [InlineData("C:\\Tools\\app.exe ")]
    [InlineData(" C:\\Tools\\app.exe")]
    [InlineData("\"C:\\Tools\\app.exe\"")]
    [InlineData("%ProgramFiles%\\App\\app.exe")]
    [InlineData("C:\\Tools\\run.cmd::$DATA")]
    [InlineData("C:\\Tools\\app.exe.txt")]
    public void AProgramWindowsWouldChooseItselfIsNotWrittenInFull(string executable)
    {
        var profile = new LaunchProfile { Executable = executable };

        Assert.Equal([ProfileFields.Executable], profile.NotWrittenInFull);
    }

    /// <summary>The positive half: a full path to a .exe file is what runs, so it passes.</summary>
    /// <remarks>
    /// Without it the theory above is satisfied by a check that refuses everything. The
    /// extension is compared without regard to case because Windows compares it that way,
    /// and a network path is a full path - the screen shows it whole.
    /// </remarks>
    [Theory]
    [InlineData("C:\\Tools\\app.exe")]
    [InlineData("C:\\Tools\\APP.EXE")]
    [InlineData("C:\\Program Files\\App\\app.exe")]
    [InlineData("C:/Tools/app.exe")]
    [InlineData("\\\\server\\share\\app.exe")]
    [InlineData("\\\\?\\C:\\Tools\\app.exe")]
    public void AFullPathToAProgramIsWrittenInFull(string executable)
    {
        var profile = new LaunchProfile { Executable = executable };

        Assert.Empty(profile.NotWrittenInFull);
    }

    [Theory]
    [InlineData("work")]
    [InlineData("..\\work")]
    [InlineData("C:work")]
    [InlineData("\\work")]
    public void ARelativeWorkingDirectoryIsNotWrittenInFull(string workingDirectory)
    {
        // Measured: a relative one is taken from the folder this tool was started from, so
        // the same profile starts the program in a different place from every prompt.
        var profile = new LaunchProfile
        {
            Executable = "C:\\Tools\\app.exe",
            WorkingDirectory = workingDirectory,
        };

        Assert.Equal([ProfileFields.WorkingDirectory], profile.NotWrittenInFull);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("C:\\work dir")]
    public void AWorkingDirectoryLeftOutOrGivenInFullPasses(string? workingDirectory)
    {
        // Left out is an ordinary case, not a gap - the screen says where the program will
        // start instead. Blank counts as left out, the way the launcher reads it.
        var profile = new LaunchProfile
        {
            Executable = "C:\\Tools\\app.exe",
            WorkingDirectory = workingDirectory,
        };

        Assert.Empty(profile.NotWrittenInFull);
    }

    [Fact]
    public void BothFieldsAreNamedAtOnceAndInProfileOrder()
    {
        // Naming every gap at once saves a person a rerun per field, the same reason
        // MissingForLaunch gives.
        var profile = new LaunchProfile { Executable = "app.exe", WorkingDirectory = "work" };

        Assert.Equal(
            [ProfileFields.Executable, ProfileFields.WorkingDirectory],
            profile.NotWrittenInFull);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(" \t ", false)]
    [InlineData("C:\\work", true)]
    public void AWorkingDirectoryIsNamedOnlyWhenItSaysSomething(string? workingDirectory, bool named)
    {
        // One answer for the launcher, the consent screen and the check above. If the screen
        // and the launcher disagreed here, the screen would describe a start that never happens.
        Assert.Equal(named, new LaunchProfile { WorkingDirectory = workingDirectory }.NamesAWorkingDirectory);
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
