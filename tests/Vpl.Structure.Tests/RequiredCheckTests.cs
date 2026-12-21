using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The checks a pull request has to pass before it can be merged are there on every pull request.
/// </summary>
/// <remarks>
/// main takes changes through pull requests only, and the list of checks that have to be green is
/// kept in the settings of the repository on GitHub, by the NAME of a job. A job that is renamed,
/// or that starts only when some folder changed, leaves GitHub waiting for a check that never
/// comes, and then nothing can be merged, the repair included. This finds it while the change is
/// still on a branch.
///
/// WHAT IT DOES NOT CHECK: that the settings on GitHub hold the same list. Changing one means
/// changing the other.
/// </remarks>
public sealed class RequiredCheckTests
{
    /// <summary>As the ruleset called "main" lists them. It asks for the results of CodeQL as well, which has no file here.</summary>
    private static readonly string[] Required =
    [
        "build and test",
        "Semgrep",
        "OSV-Scanner",
        "Dependency review",
        "build and check the website",
    ];

    [Fact]
    public void EveryRequiredCheckRunsOnEveryPullRequest()
    {
        string[][] workflows = [.. Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepositoryRoot(), ".github", "workflows"), "*.yml").Select(File.ReadAllLines)];
        string[] missing = [.. Required.Where(check => workflows.Count(lines => Answers(lines, check)) != 1)];

        Assert.True(
            missing.Length == 0,
            "GitHub waits for each of these on every pull request, and exactly one workflow has to answer to that name, without a filter on paths: "
            + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("  pull_request:\n    branches: [main]\n  workflow_dispatch:\njobs:\n  one:\n    name: One", true)]
    [InlineData("  pull_request:\njobs:\n  one:\n    name: One", true)]
    [InlineData("  pull_request:\njobs:\n  one:\n    name: Another", false)]
    [InlineData("  push:\n    branches: [main]\njobs:\n  one:\n    name: One", false)]
    [InlineData("  pull_request:\n    paths:\n      - 'src/**'\njobs:\n  one:\n    name: One", false)]
    [InlineData("  push:\n    paths:\n      - 'src/**'\n  pull_request:\njobs:\n  one:\n    name: One", true)]
    public void AJobThatIsRenamedOrFilteredIsSeen(string workflow, bool answers) =>
        Assert.Equal(answers, Answers(("on:\n" + workflow).Split('\n'), "One"));

    /// <summary>Whether a workflow starts on every pull request and has a job of this name.</summary>
    private static bool Answers(string[] lines, string check)
    {
        string[] triggers = [.. lines.SkipWhile(line => line != "on:").Skip(1).TakeWhile(line => line.Length == 0 || line[0] is ' ' or '#')];
        int start = Array.FindIndex(triggers, line => line.TrimEnd() == "  pull_request:");
        bool filtered = triggers.Skip(start + 1)
            .TakeWhile(line => line.Length == 0 || line.StartsWith("   ", StringComparison.Ordinal))
            .Any(line => line.TrimStart().StartsWith("paths", StringComparison.Ordinal));

        return start >= 0 && !filtered && lines.Contains($"    name: {check}", StringComparer.Ordinal);
    }
}
