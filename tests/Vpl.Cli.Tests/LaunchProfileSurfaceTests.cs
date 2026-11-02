using Vpl.Core;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// Holds what the command line does when it is pointed at a launch profile.
/// </summary>
/// <remarks>
/// Against a real process, for the reason ADR-15 records: unit tests over the exit
/// code logic all stayed green when the entry point was changed to return a constant
/// zero. Everything here is about the number another team's pipeline sees and the
/// sentences a person reads before deciding to trust a command.
///
/// 🔴 THE PROFILE IS ONLY EVER READ BECAUSE THE USER NAMED IT. There is no test for
/// "finds a profile next to the scenario" because there must never be such behaviour -
/// an archive would then carry one along, and unpacking somebody's download would be
/// enough to hand them execution (ADR-31). The absence is asserted below rather than
/// left as a gap.
///
/// 🔴 NOTHING HERE MAY REACH DEVICE CREATION, AND THAT COST A REAL INCIDENT ON
/// 2026-09-01 RATHER THAN BEING FORESEEN. The moment `vpl run` learned to hold a device
/// for the application's lifetime, these tests started creating iSCSI devices on
/// whatever machine ran them: eight of them appeared on the owner's own workstation in
/// one pass of dotnet test, each taking over a minute, and one release did not complete.
/// The parity suite had drawn this line first and said why - a guard that ran a scenario
/// would create a device on every test pass - and this file did not inherit it.
///
/// The line is held by the SCENARIO these tests use: its device block is deliberately
/// incomplete, so every run stops at "these properties are missing" - which happens
/// AFTER the consent gate and BEFORE anything touches the machine. That position in the
/// sequence is what makes it a usable positive control rather than only a safety measure.
///
/// ⚠️ WHAT IS THEREFORE NOT PROVED HERE, named rather than left as a gap: that a
/// consented launch really starts the program from this surface. Locally that claim
/// stops at the gate. It is carried by ProcessLauncherTests, which starts real
/// processes, and by the live run on the measurement machine.
///
/// Files go into the test's own temporary directory. Nothing here creates a device or
/// writes inside the project.
/// </remarks>
public sealed class LaunchProfileSurfaceTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-launch-" + Guid.NewGuid().ToString("N"));

    public LaunchProfileSurfaceTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private string Write(string name, string content)
    {
        string path = Path.Combine(this.directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// 🔴 A scenario NO DEVICE CAN BE MADE FROM, and that is the whole safety of this file.
    /// </summary>
    /// <remarks>
    /// The device block names one property and leaves out the three creation needs -
    /// sizeBytes, sectorSize and removable - so a run reaches the point of creating a
    /// device, refuses, and says which properties are missing. It never opens a session,
    /// never attaches a disk and never leaves anything on the machine running the tests.
    ///
    /// It is not the absence of a device block. The format makes that block mandatory,
    /// so a scenario without one would be refused earlier, for a different reason, and
    /// these tests would stop testing what they claim to.
    /// </remarks>
    private string AScenario() => this.Write(
        "scenario.yaml",
        "scenarioSchema: 1\nmeta:\n  name: fixture\n  description: written for this test\n  seed: 1\ndevice:\n  volumeLabel: NOTHING\n");

    /// <summary>A program the profile names in full, which nothing here ever starts.</summary>
    /// <remarks>
    /// ADR-61 refuses anything shorter before the command is shown, so every test about the
    /// screen needs one. It does not have to exist: without consent the run ends at the gate.
    /// </remarks>
    private const string AProgram = "C:\\Tools\\app.exe";

    [Fact]
    public void AProfileIsShownInThreeFormsBeforeAnythingElseIsSaidAboutIt()
    {
        string profile = this.Write("profile.yaml", $"executable: {AProgram}\narguments:\n  - --go\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Contains("as written : " + AProgram, result.StandardError, StringComparison.Ordinal);
        Assert.Contains("argument 1 of 1", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("as written : --go", result.StandardError, StringComparison.Ordinal);

        // The byte form is the one that settles an argument, so its absence would make
        // the other two unfalsifiable. 2D 2D 67 6F is "--go".
        Assert.Contains("bytes      : 2D 2D 67 6F", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 S02, THE CASE FROM THE AUDIT: one argument with a space and two arguments look different.
    /// </summary>
    /// <remarks>
    /// Before W17 both profiles showed the same line in all three forms, the byte form
    /// included, because the boundary was lost when the line was joined. Asserted on the
    /// whole screen differing and on each one saying how many arguments it has.
    /// </remarks>
    [Fact]
    public void OneArgumentWithASpaceAndTwoArgumentsAreShownDifferently()
    {
        string one = this.Write("one.yaml", $"executable: {AProgram}\narguments:\n  - \"a b\"\n");
        string two = this.Write("two.yaml", $"executable: {AProgram}\narguments:\n  - a\n  - b\n");

        string shownForOne = CommandRunner.Run("run", this.AScenario(), "--launch-profile", one).StandardError;
        string shownForTwo = CommandRunner.Run("run", this.AScenario(), "--launch-profile", two).StandardError;

        Assert.Contains("argument 1 of 1", shownForOne, StringComparison.Ordinal);
        Assert.Contains("as written : a b", shownForOne, StringComparison.Ordinal);
        Assert.DoesNotContain("argument 2 of", shownForOne, StringComparison.Ordinal);

        Assert.Contains("argument 1 of 2", shownForTwo, StringComparison.Ordinal);
        Assert.Contains("argument 2 of 2", shownForTwo, StringComparison.Ordinal);
        Assert.DoesNotContain("as written : a b", shownForTwo, StringComparison.Ordinal);

        Assert.NotEqual(
            shownForOne.Replace(one, string.Empty, StringComparison.Ordinal),
            shownForTwo.Replace(two, string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void TheWorkingDirectoryIsShownWhenTheProfileNamesOne()
    {
        string profile = this.Write(
            "profile.yaml", $"executable: {AProgram}\nworkingDirectory: C:\\work dir\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Matches("(?m)^  working directory\r?$", result.StandardError);
        Assert.Contains("as written : C:\\work dir", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("no arguments", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void AWorkingDirectoryLeftOutIsSaidOutLoud()
    {
        // Measured: the program then starts wherever this tool was started from, and that
        // is a choice somebody should see before agreeing to it rather than infer after.
        string profile = this.Write("profile.yaml", $"executable: {AProgram}\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Contains(
            "working directory: not named, so the program starts in the directory this tool was started from",
            result.StandardError,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyArgumentIsNamedRatherThanShownAsNothing()
    {
        string profile = this.Write(
            "profile.yaml", $"executable: {AProgram}\narguments:\n  - --name\n  - \"\"\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Contains("argument 2 of 2, empty", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 ADR-61: a program Windows would choose is refused before the command is shown.
    /// </summary>
    /// <remarks>
    /// A screen showing a bare name would ask a person to approve a file that has not been
    /// chosen yet. Refused with 3 rather than reaching the consent gate's 21, and before a
    /// device, so the run costs nothing.
    /// </remarks>
    [Fact]
    public void AProgramNamedWithoutAFullPathIsRefusedBeforeTheCommandIsShown()
    {
        string profile = this.Write("profile.yaml", "executable: app.exe\narguments:\n  - --go\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("names the program as 'app.exe'", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("This is what the profile would start", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("\"deviceHeld\": false", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>🔴 The measured injection: a batch file reads one argument as two commands.</summary>
    [Fact]
    public void ABatchFileIsRefusedEvenWithAFullPath()
    {
        string batch = Path.Combine(this.directory, "run.cmd");
        string profile = this.Write(
            "profile.yaml", $"executable: {batch}\narguments:\n  - \"x&echo,second\"\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("cmd.exe", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void ARelativeWorkingDirectoryIsRefusedBeforeTheCommandIsShown()
    {
        string profile = this.Write(
            "profile.yaml", $"executable: {AProgram}\nworkingDirectory: work\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("names the working directory as 'work'", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("This is what the profile would start", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>A refused program is quoted from a file, so it gets the S03 treatment.</summary>
    [Fact]
    public void ARefusedProgramCarryingAHiddenCharacterIsSpelledOutRatherThanPassedThrough()
    {
        var override0 = (char)0x202E;
        string profile = this.Write("profile.yaml", $"executable: \"app{override0}txt.exe\"\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.DoesNotContain(override0, result.StandardError);
        Assert.Contains("\\u202E", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The one that matters: a hidden character never reaches the terminal.
    /// </summary>
    /// <remarks>
    /// U+202E reverses writing direction, so "raport{RLO}exe.txt" renders as if it
    /// ended in .exe reversed - the classic way a program is made to look like a text
    /// file. The form meant for reading must not carry it, the revealed form must name
    /// it, and the tool must say out loud that the value is not what it looks like.
    /// </remarks>
    [Fact]
    public void AHiddenReorderingCharacterIsNeverPassedThroughToTheTerminal()
    {
        var override0 = (char)0x202E;
        string profile = this.Write(
            "hostile.yaml", $"executable: {AProgram}\narguments:\n  - \"raport{override0}exe.txt\"\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.DoesNotContain(override0, result.StandardError);
        Assert.Contains("\\u202E", result.StandardError, StringComparison.Ordinal);

        // E2 80 AE is U+202E in UTF-8. The byte form has to show what the other two
        // cannot, otherwise a reader whose editor is scrambled has nothing left.
        Assert.Contains("E2 80 AE", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void AProfileWithoutAnExecutableIsRefusedRatherThanIgnored()
    {
        string profile = this.Write("empty.yaml", "arguments:\n  - --go\n");

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
    }

    [Fact]
    public void TheFlagWithoutAPathEndsTheRunRatherThanEatingTheNextWord()
    {
        // Treating the next word as the value would let a mistyped flag swallow the
        // scenario path, and the run would then report a missing file - sending
        // somebody to look for a file that is fine.
        CommandResult result = CommandRunner.Run("run", this.AScenario(), "--launch-profile");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    [Fact]
    public void TheFlagFollowedByAnotherOptionEndsTheRunRatherThanEatingIt()
    {
        // 🔴 THE HALF THE NEIGHBOUR ABOVE DID NOT COVER, and it was measured before it
        // was fixed. Guarding only the end of the line let "--launch-profile
        // --allow-launch" take the second flag as a path: the run ended saying it could
        // not read a profile at "--allow-launch", naming a file nobody mentioned, and
        // consent was never given even though the line plainly asked for it.
        //
        // 🔴 NO DEVICE IS CREATED ON THIS PATH and that is load bearing rather than
        // incidental. Options are refused before dispatch, so the run stops before the
        // command that would build one. A suite that creates devices has already cost
        // this project eight real ones on somebody's own machine.
        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", "--allow-launch");

        Assert.Equal((int)ExitCode.Usage, result.ExitCode);
    }

    [Fact]
    public void AProfileThatIsNotThereIsNamedRatherThanPassedOver()
    {
        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", Path.Combine(this.directory, "absent.yaml"));

        Assert.Equal((int)ExitCode.Config, result.ExitCode);
        Assert.Contains("absent.yaml", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The absence that is a decision: a profile beside the scenario is not found.
    /// </summary>
    /// <remarks>
    /// Written as a test because the behaviour it forbids is the one a later session
    /// would add as a convenience. Scenarios travel in archives, and an archive carries
    /// a whole directory - so a tool that looked beside the scenario would execute
    /// whatever the archive brought along, with no bug required and nobody at fault.
    /// </remarks>
    [Fact]
    public void AProfileSittingBesideTheScenarioIsNotFoundOnItsOwn()
    {
        string scenario = this.AScenario();
        this.Write("launch-profile.yaml", "executable: shouldNeverRun.exe\n");
        this.Write("vpl-launch.yaml", "executable: shouldNeverRun.exe\n");
        this.Write("profile.yaml", "executable: shouldNeverRun.exe\n");

        CommandResult result = CommandRunner.Run("run", scenario);

        Assert.DoesNotContain("shouldNeverRun", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("shouldNeverRun", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTheFlagNothingAboutLaunchingIsSaidAtAll()
    {
        // A run nobody asked to launch anything must not grow a paragraph about it.
        CommandResult result = CommandRunner.Run("run", this.AScenario());

        Assert.DoesNotContain("Nothing was started", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("\"launchRequested\": false", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>The system's command processor, found rather than assumed.</summary>
    /// <remarks>
    /// The fallback is a full path too. A bare "cmd.exe" is refused by ADR-61 before the
    /// gate, and the tests below would then stop at the wrong place for the wrong reason.
    /// </remarks>
    private static string CommandProcessor() =>
        Environment.GetEnvironmentVariable("ComSpec")
        ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");

    /// <summary>A profile that runs the command processor with the given arguments.</summary>
    /// <remarks>
    /// Real, because the point of every test below it is that a real process either did
    /// or did not appear. A stand in program would move the assertion from "nothing
    /// started" to "our own stub was not called", which is a weaker claim about a
    /// different thing.
    /// </remarks>
    private string AProfileRunning(params string[] arguments)
    {
        var text = new System.Text.StringBuilder();
        text.Append("executable: ").Append(CommandProcessor()).Append('\n');
        text.Append("arguments:\n");

        foreach (string argument in arguments)
        {
            text.Append("  - ").Append(argument).Append('\n');
        }

        return this.Write("profile.yaml", text.ToString());
    }

    /// <summary>
    /// 🔴 THE ONE THAT MATTERS: no person to ask, no flag, and the program does not run.
    /// </summary>
    /// <remarks>
    /// Asserted on the ABSENCE OF AN EFFECT rather than on the exit code, and the two are
    /// not interchangeable. A gate that printed the refusal, returned 21 and started the
    /// program anyway would pass every assertion about codes and sentences - so the test
    /// asks the file system whether the program ran, which is a question the tool cannot
    /// answer on its own behalf.
    ///
    /// These tests run the built binary with its channels redirected, which is exactly
    /// what a pipeline looks like from inside the tool. That is not a limitation here,
    /// it IS the case being tested.
    /// </remarks>
    [Fact]
    public void WithNobodyToAskAndNoFlagTheProgramDoesNotRun()
    {
        string marker = Path.Combine(this.directory, "it-ran.txt");
        string profile = this.AProfileRunning("/c", "copy", "nul", marker);

        CommandResult result = CommandRunner.Run(
            "run", this.AScenario(), "--launch-profile", profile);

        Assert.False(
            File.Exists(marker),
            "The program ran even though consent could not be given. The refusal reported "
            + "a decision it did not enforce.");

        Assert.Equal((int)ExitCode.LaunchRefused, result.ExitCode);
        Assert.Contains("--allow-launch", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("\"launchPerformed\": false", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The other half of the pair: with consent given in advance, the run goes on.
    /// </summary>
    /// <remarks>
    /// Without a positive half, the test above is satisfied by a tool that cannot get
    /// past that point at all - which is exactly what the previous version of this file
    /// was unknowingly asserting, back when nothing could be launched.
    ///
    /// What it proves is that the GATE opened, not that a program ran: the run reaches
    /// the device it is meant to hold and stops there because this scenario names no
    /// creatable device. That is one step past the refusal above and one step short of
    /// touching the machine, which is the only place a local test can stand.
    /// </remarks>
    [Fact]
    public void WithConsentGivenInAdvanceTheRunGoesPastTheGate()
    {
        string marker = Path.Combine(this.directory, "it-ran.txt");
        string profile = this.AProfileRunning("/c", "copy", "nul", marker);

        // Named rather than plain, because this is the one line in the suite carrying
        // both halves of the device making pair. What keeps it harmless is the scenario
        // below it: AScenario names a device that cannot be created, and the exit code
        // asserted underneath is what proves the run stopped there.
        CommandResult result = CommandRunner.RunAcceptingThatADeviceCouldBeMade(
            "run", this.AScenario(), "--launch-profile", profile, "--allow-launch");

        // Past the gate: the run is now complaining about the DEVICE, which it never
        // reaches while consent is missing.
        Assert.Equal((int)ExitCode.Data, result.ExitCode);
        Assert.Contains("sizeBytes", result.StandardError, StringComparison.Ordinal);

        // And still nothing ran, because the device the application was meant to use
        // could not be made. The order is deliberate: no device, no application.
        Assert.False(
            File.Exists(marker),
            "The application was started even though the device it was meant to exercise "
            + "could not be created. A run like that observes an application against "
            + "nothing and cannot say so.");
    }

    /// <summary>A launch that never happened reports no exit code rather than zero.</summary>
    [Fact]
    public void ARunThatStartedNothingReportsNoApplicationExitCodeAtAll()
    {
        CommandResult result = CommandRunner.Run("run", this.AScenario());

        Assert.Contains("\"applicationExitCode\": null", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>
    /// A run without a launch profile does not create a device either.
    /// </summary>
    /// <remarks>
    /// 🔴 THE PROPERTY THAT KEEPS THIS COMMAND USABLE ON AN ORDINARY MACHINE - ADR-33.
    /// The device lives for exactly as long as the application, so with no application
    /// there is no lifetime to hold one for, and reading a scenario stays what it always
    /// was: an account of what this run would prove, creating nothing.
    ///
    /// Asserted through the report rather than by looking for a disk, because the report
    /// is the claim: a run that had created one would have to say so here.
    /// </remarks>
    [Fact]
    public void WithoutALaunchProfileNoDeviceIsCreatedAtAll()
    {
        CommandResult result = CommandRunner.Run("run", this.AScenario());

        Assert.Contains("\"deviceHeld\": false", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"deviceId\": null", result.StandardOutput, StringComparison.Ordinal);
    }
}
