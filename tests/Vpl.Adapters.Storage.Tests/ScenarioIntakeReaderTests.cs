using Vpl.Adapters.Storage;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// Holds what the intake walk sees, and that it stops where it says it stops.
/// </summary>
/// <remarks>
/// The verdict is the core's and is held elsewhere. What is checked here is the
/// measurement it is given, because a verdict is only as good as the facts under it -
/// a walk that silently reported zero anchors for every file would leave every
/// assertion in the core suite green and the guard doing nothing.
/// </remarks>
public sealed class ScenarioIntakeReaderTests
{
    private static string Nested(int depth) =>
        string.Concat(Enumerable.Repeat("[", depth)) + "1" + string.Concat(Enumerable.Repeat("]", depth));

    /// <summary>The negative control: ordinary YAML carries none of the forbidden things.</summary>
    /// <remarks>
    /// Without this, a walk that counted an anchor on every node would make every
    /// refusal below fire for the wrong reason and the suite would still be green.
    /// It also pins something easy to get wrong: an IMPLICIT tag, which every plain
    /// scalar in YAML has, must not be counted as an explicit type tag.
    /// </remarks>
    [Fact]
    public void OrdinaryYamlCarriesNoAnchorNoAliasAndNoTag()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure(
            "schemaVersion: 1\ndevice:\n  sizeBytes: 67108864\n  removable: true\n", 70);

        Assert.Equal(0, facts.Anchors);
        Assert.Equal(0, facts.Aliases);
        Assert.Equal(0, facts.TypeTags);
        Assert.False(facts.WalkWasCutShort);
        Assert.Equal(2, facts.MaxDepth);
    }

    /// <summary>An anchor is seen.</summary>
    /// <remarks>
    /// Split from the alias assertion rather than sharing one test, because the two
    /// are counted by different branches and a mutation blinding one has to redden a
    /// test the other does not.
    /// </remarks>
    [Fact]
    public void AnAnchorIsSeen()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure("base: &b\n  sizeBytes: 1\ncopy: *b\n", 33);

        Assert.Equal(1, facts.Anchors);
    }

    [Fact]
    public void AnAliasIsSeen()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure("base: &b\n  sizeBytes: 1\ncopy: *b\n", 33);

        Assert.Equal(1, facts.Aliases);
    }

    [Fact]
    public void AnExplicitTypeTagIsSeen()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure("value: !!python/object:os.system 1\n", 35);

        Assert.Equal(1, facts.TypeTags);
    }

    /// <summary>Sequences count towards depth exactly as mappings do.</summary>
    /// <remarks>
    /// Four levels and not three, which is worth spelling out because the obvious
    /// count is wrong: the document's own root mapping is the first, the sequence
    /// under timeline is the second, the mapping that is its item is the third, and
    /// the mapping under with is the fourth. This assertion was written expecting
    /// three and the reader was right.
    ///
    /// A version that counted only mappings would let a file nest without limit inside
    /// sequences, which is the cheaper of the two shapes to write.
    /// </remarks>
    [Fact]
    public void DepthIsCountedAcrossBothMappingsAndSequences()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure("timeline:\n  - with:\n      a: 1\n", 30);

        Assert.Equal(4, facts.MaxDepth);
        Assert.False(facts.WalkWasCutShort);
    }

    /// <summary>
    /// The walk stops at the first level it must not exceed, rather than reaching the end.
    /// </summary>
    /// <remarks>
    /// THE LOAD BEARING ASSERTION OF THIS WHOLE SUITE, and it is written as a
    /// comparison rather than as a timing so that it means the same thing on a slow
    /// machine. A walk that ran to the end would report the real depth of this text,
    /// which is a hundred thousand. Reporting one past the limit is only possible if
    /// it stopped there.
    ///
    /// What it is standing in for is a measurement that cannot be an assertion:
    /// walking this same text to the end took 21 772 ms on 2026-08-23, and stopping
    /// took 12 ms. A test cannot assert a wall clock without becoming a test of the
    /// machine it runs on, so it asserts the thing that causes the difference.
    /// </remarks>
    [Fact]
    public void TheWalkStopsAtTheLimitRatherThanReachingTheEnd()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure(Nested(100_000), 200_001);

        Assert.True(facts.WalkWasCutShort);
        Assert.Equal(ScenarioIntake.MaxDepth + 1, facts.MaxDepth);
    }

    /// <summary>A file exactly at the limit is walked to the end, not cut short.</summary>
    /// <remarks>
    /// The other direction of the same dial. Without it, a walk that stopped at depth
    /// one would pass the assertion above just as well, and every legitimate scenario
    /// would be refused.
    /// </remarks>
    [Fact]
    public void AFileExactlyAtTheDepthLimitIsWalkedToTheEnd()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure(
            Nested(ScenarioIntake.MaxDepth), (ScenarioIntake.MaxDepth * 2) + 1);

        Assert.False(facts.WalkWasCutShort);
        Assert.Equal(ScenarioIntake.MaxDepth, facts.MaxDepth);
        Assert.Equal(IntakeVerdict.Accepted, ScenarioIntake.Inspect(facts));
    }

    /// <summary>
    /// An alias bomb is measured without being expanded.
    /// </summary>
    /// <remarks>
    /// The reason the whole intake is answered from events rather than from a
    /// document. Measured 2026-08-23: this text is 116 505 nodes once a tree is built
    /// from it, and 62 events on the way there. The assertion is on the aliases being
    /// seen, and the point is that seeing them costs nothing.
    /// </remarks>
    [Fact]
    public void AnAliasBombIsSeenWithoutBeingExpanded()
    {
        var bomb = new System.Text.StringBuilder("a0: &a0 [x, x, x, x]\n");
        for (int level = 1; level <= 7; level++)
        {
            bomb.Append($"a{level}: &a{level} [");
            bomb.AppendJoin(", ", Enumerable.Repeat($"*a{level - 1}", 4));
            bomb.Append("]\n");
        }

        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure(bomb.ToString(), bomb.Length);

        Assert.Equal(28, facts.Aliases);
        Assert.False(facts.WalkWasCutShort);
        Assert.Equal(IntakeVerdict.UsesAlias, ScenarioIntake.Inspect(facts));
    }

    /// <summary>Unparseable text ends the walk and says the numbers are incomplete.</summary>
    /// <remarks>
    /// The reader refuses such a file a moment later with a line and a column. What
    /// matters here is that the walk does not report totals it never finished
    /// counting, because the core reads a zero as a total unless told otherwise.
    /// </remarks>
    [Fact]
    public void UnparseableTextLeavesTheWalkMarkedAsIncomplete()
    {
        ScenarioIntakeFacts facts = ScenarioIntakeReader.Measure("timeline:\n  - apply: [unclosed\n", 31);

        Assert.True(facts.WalkWasCutShort);
    }
}
