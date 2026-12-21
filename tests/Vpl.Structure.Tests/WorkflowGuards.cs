using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// What GitHub runs for this repository is named by its bytes, and no job may write unless it
/// asked to.
/// </summary>
/// <remarks>
/// A tag is a label its owner can move, and a commit is the bytes. An action named by a tag runs
/// whatever that project publishes under it at the moment the job starts, with this repository's
/// token. The week .github/dependabot.yml holds a new release back is worth nothing if the
/// reference names no release.
///
/// WHAT IT DOES NOT CHECK: that a commit belongs to the version in the comment beside it, that an
/// action is trustworthy, or what a workflow does. It reads text.
/// </remarks>
public sealed class WorkflowGuards
{
    private static readonly Regex Uses = new(@"^\s*-?\s*[""']?uses[""']?\s*:\s*[""']?(?<action>[^\s#""']+)[""']?\s*(?<rest>.*)$", RegexOptions.None, RegexLimit.Time);

    private static readonly Regex Pinned = new("^[^@]+@[0-9a-f]{40}$", RegexOptions.None, RegexLimit.Time);

    private static readonly Regex Release = new(@"^#\s*v\d", RegexOptions.None, RegexLimit.Time);

    private static readonly Regex PinnedImage = new("^FROM [^@ ]+:[^@ ]+@sha256:[0-9a-f]{64}$", RegexOptions.None, RegexLimit.Time);

    [Fact]
    public void EveryActionIsNamedByItsCommitAndSaysWhichReleaseItIs()
    {
        (string File, string[] Lines)[] workflows = Workflows();
        string[] problems = [.. workflows.SelectMany(workflow => LooseActions(workflow.File, workflow.Lines))];
        int actions = workflows.Sum(workflow => workflow.Lines.Count(line => Uses.IsMatch(line)));

        Assert.True(actions >= 10, $"Only {actions} actions were found in the workflows, so this is reading the wrong lines.");
        Assert.True(
            problems.Length == 0,
            "Name an action by its full commit, with its release in a comment after it - \"# v1.2.3\", the form Dependabot keeps up to date:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void NoWorkflowLetsEveryJobWrite()
    {
        (string File, string[] Lines)[] workflows = Workflows();
        string[] problems = [.. workflows.SelectMany(workflow => GivenToEveryJob(workflow.Lines).Select(given => $"  {workflow.File}: {given}"))];

        Assert.True(workflows.Length >= 6, $"Only {workflows.Length} workflows were read.");
        Assert.True(
            problems.Length == 0,
            "State \"permissions: contents: read\" at the top of a workflow, and put a permission to write under the one job that needs it:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheImageThatBuildsTheWebsiteIsNamedByItsDigest()
    {
        string[] from = [.. File.ReadAllLines(Path.Combine(ProjectGraph.RepositoryRoot(), "ci", "hugo", "Dockerfile")).Where(line => line.StartsWith("FROM", StringComparison.OrdinalIgnoreCase))];

        Assert.Matches(PinnedImage, Assert.Single(from));
        Assert.DoesNotMatch(PinnedImage, "FROM ghcr.io/gohugoio/hugo:v0.172.3");
    }

    [Theory]
    [InlineData("      - uses: actions/checkout@v7", "is not named by a commit")]
    [InlineData("      - uses: actions/checkout", "is not named by a commit")]
    [InlineData("        uses: \"actions/checkout@main\" # v7.0.1", "is not named by a commit")]
    [InlineData("      - uses: actions/checkout@3d3c42e", "is not named by a commit")]
    [InlineData("      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "does not say which release it is")]
    public void ALooseActionIsNamed(string line, string expected) =>
        Assert.Contains(expected, Assert.Single(LooseActions("planted.yml", [line])), StringComparison.Ordinal);

    [Theory]
    [InlineData("      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1")]
    [InlineData("      - uses: ./.github/actions/ours")]
    [InlineData("      # uses: actions/checkout@v7")]
    public void AnActionThatHoldsStillIsLeftAlone(string line) => Assert.Empty(LooseActions("planted.yml", [line]));

    [Fact]
    public void EveryWayOfGivingAllJobsTooMuchIsSeen()
    {
        Assert.Equal(["pages: write"], GivenToEveryJob(["permissions:", "  contents: read", "", "  pages: write # why", "jobs:"]));
        Assert.Equal(["permissions: write-all"], GivenToEveryJob(["permissions: write-all", "jobs:"]));
        Assert.Single(GivenToEveryJob(["on: push", "jobs:", "  one:", "    permissions:", "      contents: read"]));
        Assert.Empty(GivenToEveryJob(["permissions:", "  contents: read # never write", "jobs:", "  one:", "    permissions:", "      pages: write"]));
    }

    private static (string File, string[] Lines)[] Workflows() =>
    [
        .. Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepositoryRoot(), ".github", "workflows"))
            .Where(path => Path.GetExtension(path) is ".yml" or ".yaml")
            .Select(path => (Path.GetFileName(path), File.ReadAllLines(path))),
    ];

    private static IEnumerable<string> LooseActions(string file, string[] lines)
    {
        foreach ((string line, int index) in lines.Select((line, index) => (line, index)))
        {
            // An action in this repository is as pinned as the commit being built.
            if (Uses.Match(line) is not { Success: true } used || used.Groups["action"].Value.StartsWith("./", StringComparison.Ordinal))
            {
                continue;
            }

            string action = used.Groups["action"].Value;
            if (!Pinned.IsMatch(action))
            {
                yield return $"  {file}:{index + 1}: {action} is not named by a commit";
            }
            else if (!Release.IsMatch(used.Groups["rest"].Value))
            {
                yield return $"  {file}:{index + 1}: {action} does not say which release it is";
            }
        }
    }

    /// <summary>The permissions to write in the block every job inherits, or that there is no such block.</summary>
    private static string[] GivenToEveryJob(string[] lines)
    {
        int block = Array.FindIndex(lines, line => line.StartsWith("permissions:", StringComparison.Ordinal));

        return block < 0
            ? ["no permissions stated, so its jobs get whatever the repository's setting gives"]
            :
            [
                .. lines.Skip(block + 1).TakeWhile(line => line.Length == 0 || line[0] is ' ' or '#').Prepend(lines[block])
                    .Select(line => line.Split('#')[0].Trim())
                    .Where(line => line.Contains("write", StringComparison.Ordinal)),
            ];
    }
}
