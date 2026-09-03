using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// The test harness itself, and the one line it must never let a test write.
/// </summary>
/// <remarks>
/// 🔴 THIS GUARDS THE TESTS RATHER THAN THE PRODUCT, WHICH IS WHY IT WAS MISSING.
/// The external audit of 2026-09-02 read src/ and said so plainly; nobody had looked
/// for the same defect classes in tests/. The most expensive incident this project
/// has had came from exactly there - dotnet test created eight real iSCSI devices on
/// the owner's machine - and the repair at the time went into the product, as ADR-33,
/// while the harness that asked for them kept the shape that asked.
///
/// What kept every later run harmless was a habit: each test that hands the tool a
/// launch profile also hands it a scenario naming a device that cannot be built. The
/// habit held. It was written in prose, in two file headers, and prose is not
/// inherited by the next file somebody adds.
///
/// ⚠️ WHAT THESE TESTS CANNOT ASSERT, said rather than glossed over. They prove a
/// refusal at the door. They do not prove that a device would otherwise have appeared,
/// because building the case that makes one is the thing being prevented - and this
/// suite runs on whatever machine the owner is sitting at. The negative controls below
/// carry the weight instead: they pin down which lines are refused and which are not,
/// so a guard that simply refused everything would fail them.
/// </remarks>
public sealed class HarnessSafetyTests : IDisposable
{
    private readonly string directory =
        Path.Combine(Path.GetTempPath(), "vpl-harness-" + Guid.NewGuid().ToString("N"));

    private readonly string profile;

    public HarnessSafetyTests()
    {
        Directory.CreateDirectory(this.directory);
        this.profile = Path.Combine(this.directory, "profile.yaml");
        File.WriteAllText(this.profile, "executable: shouldNeverRun.exe\n");
    }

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

    /// <summary>
    /// 🔴 THE ONE THAT MATTERS: consent plus a profile that exists is refused.
    /// </summary>
    /// <remarks>
    /// That pair is the ADR-33 condition for the tool to create a device, so it is the
    /// pair a test must not write without saying it meant to. The refusal happens
    /// before the process is built, so no tool runs and nothing on the machine is
    /// touched, however the scenario reads.
    /// </remarks>
    [Fact]
    public void ALineCarryingConsentAndARealProfileIsRefused()
    {
        InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(
            () => CommandRunner.Run(
                "run", "scenarios/write-error-at-start.yaml",
                "--launch-profile", this.profile, "--allow-launch"));

        // The sentence has to point somewhere. A refusal that only says no leaves the
        // next person guessing whether their test is wrong or the guard is.
        Assert.Contains("ADR-33", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(
            nameof(CommandRunner.RunAcceptingThatADeviceCouldBeMade),
            refusal.Message,
            StringComparison.Ordinal);
    }

    /// <summary>The named door is open, or the guard would block the deliberate case.</summary>
    [Fact]
    public void TheNamedDoorAcceptsTheSameLine()
    {
        string[] line =
        [
            "run", "scenarios/write-error-at-start.yaml",
            "--launch-profile", this.profile, "--allow-launch",
        ];

        // The predicate says yes about this line, which is what makes the refusal above
        // meaningful rather than an accident of some other difference.
        Assert.True(CommandRunner.CouldReachTheMachine(line));
    }

    /// <summary>
    /// 🔴 NEGATIVE CONTROL. Consent on its own is not the pair, and dozens of tests
    /// pass it.
    /// </summary>
    [Fact]
    public void ConsentWithoutAProfileIsNotRefused()
    {
        Assert.False(CommandRunner.CouldReachTheMachine(
            ["device", "preview", "scenarios/write-error-at-start.yaml", "--allow-launch"]));
    }

    /// <summary>
    /// 🔴 NEGATIVE CONTROL. A profile without consent cannot reach a device either,
    /// and the tests that prove consent is enforced all look like this.
    /// </summary>
    [Fact]
    public void AProfileWithoutConsentIsNotRefused()
    {
        Assert.False(CommandRunner.CouldReachTheMachine(
            ["run", "scenarios/write-error-at-start.yaml", "--launch-profile", this.profile]));
    }

    /// <summary>
    /// A profile flag swallowed by the next flag is refused by the tool, not by this.
    /// </summary>
    /// <remarks>
    /// This exact line is what W8 fixed and it is asserted elsewhere in this suite, so
    /// treating it as dangerous would break a test that has to keep running. It also
    /// cannot reach a device: there is no profile, only a flag read as one.
    /// </remarks>
    [Fact]
    public void AProfileFlagFollowedByAnotherFlagIsNotRefused()
    {
        Assert.False(CommandRunner.CouldReachTheMachine(
            ["run", "scenarios/write-error-at-start.yaml", "--launch-profile", "--allow-launch"]));
    }

    /// <summary>
    /// A profile path naming nothing is not the pair either.
    /// </summary>
    /// <remarks>
    /// The tool refuses an unreadable profile long before it reaches a device, and
    /// several tests depend on running exactly that line. Widening the guard to cover
    /// it would make it cry wolf, which is how guards get turned off.
    /// </remarks>
    [Fact]
    public void AProfilePathThatNamesNothingIsNotRefused()
    {
        Assert.False(CommandRunner.CouldReachTheMachine(
        [
            "run", "scenarios/write-error-at-start.yaml",
            "--launch-profile", Path.Combine(this.directory, "absent.yaml"), "--allow-launch",
        ]));
    }

    /// <summary>An ordinary line is left alone, which is most of this suite.</summary>
    [Fact]
    public void AnOrdinaryLineIsNotRefused()
    {
        Assert.False(CommandRunner.CouldReachTheMachine(
            ["device", "preview", "scenarios/write-error-at-start.yaml"]));
    }
}
