using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// How many places in the test tree may hand the tool a device making command line.
/// </summary>
/// <remarks>
/// 🔴 THE HARNESS REFUSES THAT LINE AT RUNTIME AND THIS IS THE OTHER HALF. The runner
/// in the command line suite stops a plain call that carries consent together with a
/// profile that exists, which is the ADR-33 pair. One test needs that pair on purpose,
/// so there is a named door beside the plain one - and a named door nobody counts is
/// a plain door with a longer name.
///
/// This counts the doors. It does not judge them: whether a particular caller is safe
/// is decided by the scenario it hands over and by the exit code it asserts, which
/// only that test can state. What this guarantees is that a second one cannot appear
/// without somebody editing the list below and saying why.
///
/// ⚠️ WHAT IT DOES NOT SEE, named rather than left to be discovered. A call assembled
/// from a variable, a wrapper written around the named door, or a test in a project
/// that does not live one level under tests/. The runtime refusal covers the first two
/// - it reads the arguments as they really are, whoever built them - and this guard
/// covers the case the runtime one cannot: a caller that legitimately opened the named
/// door and then quietly grew a second use.
///
/// Lives in this suite rather than beside the runner because a guard that reads source
/// text must not be inside the assembly it reads, and because this suite already
/// carries every other structural question about the tree.
/// </remarks>
public sealed class MachineReachingCallsTests
{
    /// <summary>The call this guard counts, as it appears in source.</summary>
    /// <remarks>
    /// The open bracket is part of the pattern on purpose. Without it the guard also
    /// matches the name used to build the refusal sentence and the declaration itself,
    /// and the count would say three where one call exists.
    /// </remarks>
    private const string TheNamedDoor = "CommandRunner.RunAcceptingThatADeviceCouldBeMade(";

    /// <summary>Files allowed to use it, with how many times each may.</summary>
    /// <remarks>
    /// A LIST AND AN EQUALITY, never a ceiling. A ceiling left slack, and slack is
    /// filled without anybody noticing - the same reasoning that turned the owed sides
    /// ceiling into a mirror in the parity suite.
    /// </remarks>
    private static readonly Dictionary<string, int> Allowed = new(StringComparer.Ordinal)
    {
        // The gate test: consent given in advance, and a scenario naming a device that
        // cannot be created, so the run stops one step short of the machine.
        ["LaunchProfileSurfaceTests.cs"] = 1,
    };

    /// <summary>This file, which names the call in a string and must not count itself.</summary>
    private const string ThisGuard = "MachineReachingCallsTests.cs";

    [Fact]
    public void OnlyTheNamedFilesReachForTheDoorThatCanTouchTheMachine()
    {
        Dictionary<string, int> found = Uses();

        var unexpected = found
            .Where(use => !Allowed.ContainsKey(use.Key))
            .Select(use => $"{use.Key} uses it {use.Value} time(s) and is not on the list")
            .ToList();

        Assert.True(
            unexpected.Count == 0,
            "A test may now hand the tool a command line that creates a real device on "
            + "whatever machine runs the suite. If that is deliberate, add the file to "
            + "the list in this guard together with the reason it is safe: "
            + string.Join("; ", unexpected));

        var miscounted = Allowed
            .Where(allowed => found.GetValueOrDefault(allowed.Key) != allowed.Value)
            .Select(allowed =>
                $"{allowed.Key} is allowed {allowed.Value} use(s) and has "
                + $"{found.GetValueOrDefault(allowed.Key)}")
            .ToList();

        // 🔴 BOTH DIRECTIONS. A use that disappeared matters as much as one that
        // appeared: it means the list is describing a tree that no longer exists, and a
        // stale entry is what lets the next addition slip in under an old allowance.
        Assert.True(
            miscounted.Count == 0,
            "The list and the tree disagree about how often the named door is used: "
            + string.Join("; ", miscounted));
    }

    /// <summary>
    /// 🔴 THE FLOOR. A guard that read nothing finds nothing wrong.
    /// </summary>
    /// <remarks>
    /// Both halves are needed. Reading files proves the search reached the tree. Finding
    /// the known use proves the pattern still matches something, which is the failure a
    /// renamed method would cause and the one that would otherwise be silent.
    /// </remarks>
    [Fact]
    public void TheGuardReadRealSourcesAndStillFindsTheUseItKnowsAbout()
    {
        string[] sources = TestSources();

        Assert.True(
            sources.Length > 20,
            $"Only {sources.Length} test sources were found, so this guard is judging "
            + "a tree it did not read.");

        Assert.True(
            Uses().Count > 0,
            "The pattern matched nothing anywhere. Either the door was renamed and this "
            + "guard is now watching a name that does not exist, or the call it was "
            + "written for is gone.");
    }

    /// <summary>Every test source in the tree, this guard's own file excepted.</summary>
    private static string[] TestSources()
    {
        string tests = Path.Combine(ProjectGraph.RepositoryRoot(), "tests");

        return [.. Directory
            .EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !string.Equals(Path.GetFileName(path), ThisGuard, StringComparison.Ordinal))];
    }

    private static Dictionary<string, int> Uses()
    {
        var uses = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (string path in TestSources())
        {
            int count = Occurrences(File.ReadAllText(path));
            if (count > 0)
            {
                uses[Path.GetFileName(path)] = count;
            }
        }

        return uses;
    }

    private static int Occurrences(string text)
    {
        int count = 0;
        int at = text.IndexOf(TheNamedDoor, StringComparison.Ordinal);

        while (at >= 0)
        {
            count++;
            at = text.IndexOf(TheNamedDoor, at + TheNamedDoor.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
