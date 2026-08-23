using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Scenarios;

/// <summary>
/// Holds the limits D23 closed on in 2026-08-16 and nothing implemented until 2026-08-23.
/// </summary>
/// <remarks>
/// Every threshold below is asserted from BOTH sides, on the value itself and on the
/// value one past it. This project has twice measured a threshold kept as a one sided
/// inequality drifting away from the state of the code with nothing going red, and a
/// limit that only ever gets tested with a hostile value is a limit nobody would
/// notice being raised to infinity.
/// </remarks>
public sealed class ScenarioIntakeTests
{
    private static ScenarioIntakeFacts Facts(
        int depth = 1,
        int anchors = 0,
        int aliases = 0,
        int tags = 0,
        bool cutShort = false) =>
        new()
        {
            MaxDepth = depth,
            Anchors = anchors,
            Aliases = aliases,
            TypeTags = tags,
            WalkWasCutShort = cutShort,
        };

    /// <summary>The size limit is the number the contract publishes.</summary>
    /// <remarks>
    /// 🔴 WITHOUT THIS PAIR EVERY OTHER ASSERTION IN THIS FILE IS BLIND TO THE ONE
    /// EDIT THAT MATTERS. They are all written against the constant - MaxSizeBytes
    /// and MaxSizeBytes plus one - so they move WITH it. Raising the limit to a
    /// gigabyte leaves all of them green, because a gigabyte plus one is still
    /// refused and a gigabyte is still accepted.
    ///
    /// That is the same shape this project has now measured three times: a threshold
    /// checked only against itself drifts away from the state of the code with nothing
    /// going red. The two tests below are the absolute anchor, and they are separate
    /// from each other so that the mutation registry can tell which limit moved.
    ///
    /// The number also lives in the format contract and in the help, neither of which
    /// a test in this repository may read. So this is not a tautology - it is the only
    /// mechanism available for making a documented value impossible to change quietly.
    /// </remarks>
    [Fact]
    public void TheSizeLimitIsTheOneTheContractPublishes()
    {
        Assert.Equal(1024L * 1024L, ScenarioIntake.MaxSizeBytes);
    }

    /// <summary>The depth limit is the number the contract publishes.</summary>
    [Fact]
    public void TheDepthLimitIsTheOneTheContractPublishes()
    {
        Assert.Equal(32, ScenarioIntake.MaxDepth);
    }

    /// <summary>The negative control under everything below.</summary>
    /// <remarks>
    /// Six refusals that all fire are indistinguishable from a check that refuses
    /// everything, and this project has already had one measurement where a uniform
    /// result was the strongest possible answer from a run that never happened.
    /// </remarks>
    [Fact]
    public void AnOrdinaryScenarioIsAccepted()
    {
        Assert.Equal(IntakeVerdict.Accepted, ScenarioIntake.Inspect(Facts(depth: 5)));
        Assert.Equal(IntakeVerdict.Accepted, ScenarioIntake.InspectSize(713));
    }

    [Fact]
    public void AFileExactlyAtTheSizeLimitIsAccepted()
    {
        Assert.Equal(IntakeVerdict.Accepted, ScenarioIntake.InspectSize(ScenarioIntake.MaxSizeBytes));
    }

    [Fact]
    public void AFileOneByteOverTheSizeLimitIsRefused()
    {
        Assert.Equal(IntakeVerdict.TooLarge, ScenarioIntake.InspectSize(ScenarioIntake.MaxSizeBytes + 1));
    }

    [Fact]
    public void AFileExactlyAtTheDepthLimitIsAccepted()
    {
        Assert.Equal(
            IntakeVerdict.Accepted,
            ScenarioIntake.Inspect(Facts(depth: ScenarioIntake.MaxDepth)));
    }

    [Fact]
    public void AFileOneLevelOverTheDepthLimitIsRefused()
    {
        Assert.Equal(
            IntakeVerdict.TooDeep,
            ScenarioIntake.Inspect(Facts(depth: ScenarioIntake.MaxDepth + 1, cutShort: true)));
    }

    [Fact]
    public void AnAliasIsRefused()
    {
        Assert.Equal(IntakeVerdict.UsesAlias, ScenarioIntake.Inspect(Facts(aliases: 1)));
    }

    [Fact]
    public void AnAnchorIsRefused()
    {
        Assert.Equal(IntakeVerdict.UsesAnchor, ScenarioIntake.Inspect(Facts(anchors: 1)));
    }

    [Fact]
    public void ATypeTagIsRefused()
    {
        Assert.Equal(IntakeVerdict.UsesTypeTag, ScenarioIntake.Inspect(Facts(tags: 1)));
    }

    /// <summary>Depth outranks the constructs, and the reason is not tidiness.</summary>
    /// <remarks>
    /// A walk cut short at the depth limit counted only what it reached, so a zero in
    /// the anchor count means "none in the first 33 levels" and never "none in the
    /// file". Answering with a construct here would be answering from a number that
    /// was never finished.
    ///
    /// Written as its own test because the ordering inside Inspect is invisible from
    /// any of the tests above - each of them exercises one limit at a time, and the
    /// order only shows when two are true at once.
    /// </remarks>
    [Fact]
    public void DepthIsAnsweredBeforeTheConstructsWhenBothWouldFire()
    {
        ScenarioIntakeFacts facts = Facts(
            depth: ScenarioIntake.MaxDepth + 1,
            anchors: 1,
            aliases: 1,
            tags: 1,
            cutShort: true);

        Assert.Equal(IntakeVerdict.TooDeep, ScenarioIntake.Inspect(facts));
    }

    /// <summary>The verdict on a walk does not judge size, and that is the point.</summary>
    /// <remarks>
    /// The two questions were answered together until 2026-08-23, and a surviving
    /// mutant is what separated them. Size lived in the facts, so the limit was checked
    /// TWICE: once early, from the directory entry and before the file was read, and
    /// again here. Deleting the early check - the only one that keeps a file out of
    /// memory - changed nothing observable, because this one still refused. A check
    /// nothing depends on is a check that can be removed in silence.
    ///
    /// So the facts now describe only what the walk saw, and asking them about size is
    /// no longer possible. This test holds that separation from the side that is easy
    /// to undo: somebody re-adding a size field to the facts would have to delete it.
    /// </remarks>
    [Fact]
    public void TheVerdictOnAWalkDoesNotJudgeSize()
    {
        Assert.DoesNotContain(
            typeof(ScenarioIntakeFacts).GetProperties(),
            property => property.Name.Contains("Size", StringComparison.Ordinal));
    }
}
