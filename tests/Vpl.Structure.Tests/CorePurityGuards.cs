using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The core and the use cases reach the world only through the ports they are handed. Held
/// against what the compiler built, method bodies included.
/// </summary>
/// <remarks>
/// WHY BESIDE CoreIsolationTests. That one reads which layers and libraries the core uses, and
/// the types in the shape of its public methods. A line inside a method that reads a file or
/// the clock changes neither, because File and DateTime sit in the same System.Runtime
/// assembly as string. Here the list of members is read, and every call leaves one.
///
/// WHY IT MATTERS IN THIS PRODUCT. The same scenario with the same seed has to give the same
/// verdict (D24), and the run with a device is tested without one, on fakes (ADR-33). Both
/// hold only while the inner layers take the clock, the disk and chance from outside.
///
/// WHAT IT DOES NOT SEE: a call hidden behind a type of somebody else's, which the exact list
/// of assemblies answers, and a member <see cref="World"/> does not name. That list is of
/// doors known to lead out, so a new door in .NET has to be added to it.
/// </remarks>
public sealed class CorePurityGuards
{
    /// <summary>
    /// The assemblies each inner layer is built against, exactly. A new one is a new ability:
    /// the console, processes, the registry and the network each live in one of their own.
    /// </summary>
    private static readonly Dictionary<string, string[]> Assemblies = new(StringComparer.Ordinal)
    {
        ["Vpl.Core"] = ["System.Collections", "System.Linq", "System.Memory", "System.Runtime", "System.Threading"],
        ["Vpl.Application"] = ["System.Collections", "System.Collections.Concurrent", "System.Linq", "System.Memory", "System.Runtime", "Vpl.Core"],
    };

    /// <summary>
    /// How a member that reaches the world begins: the disk, the clock, chance, the process and
    /// its machine, other threads, code found by name, and the culture of whoever is logged in.
    /// </summary>
    private static readonly string[] World =
    [
        "System.IO.",
        "System.DateTime::get_Now(", "System.DateTime::get_UtcNow(", "System.DateTime::get_Today(",
        "System.DateTimeOffset::get_Now(", "System.DateTimeOffset::get_UtcNow(",
        "System.TimeProvider::", "System.TimeZoneInfo::", "System.Diagnostics.Stopwatch::",
        "System.Random::", "System.Guid::NewGuid(", "System.Guid::CreateVersion7(", "System.HashCode::", "System.Security.Cryptography.",
        "System.Environment::", "System.AppContext::", "System.AppDomain::", "System.Console::", "System.Diagnostics.Process",
        "System.Threading.Thread::", "System.Threading.ThreadPool::", "System.Threading.Timer::", "System.Threading.PeriodicTimer::",
        "System.Threading.Tasks.Task::Run(", "System.Threading.Tasks.Task::Delay(", "System.Threading.Tasks.TaskFactory", "System.Threading.Tasks.Parallel",
        "System.Activator::", "System.Reflection.Assembly::", "System.Runtime.InteropServices.",
        "System.Globalization.CultureInfo::get_Current", "System.Globalization.CultureInfo::get_Installed",
    ];

    /// <summary>What each inner layer uses of that all the same, exactly, each with its reason.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Allowed = new(StringComparer.Ordinal)
    {
        ["Vpl.Core"] = new(StringComparer.Ordinal)
        {
            ["System.IO.Path::GetPathRoot(System.String)"] = "takes a path apart as text, and never asks the disk",
            ["System.IO.Path::IsPathFullyQualified(System.String)"] = "the same: a question about the text of a path",
            ["System.IO.Path::TrimEndingDirectorySeparator(System.String)"] = "the same: a change to the text of a path",
            ["System.Environment::get_CurrentManagedThreadId()"] =
                "LastResort asks whether the failing thread is the one creating the device, which only the thread itself can say",
            ["System.Environment::get_TickCount64()"] =
                "LastResort bounds how long the end of the process waits for a device still being created. No verdict and no report reads it",
        },
        ["Vpl.Application"] = new(StringComparer.Ordinal)
        {
            ["System.Guid::NewGuid()"] = "names a run, so that two reports are never taken for one. Nothing is decided by it",
            ["System.Environment::get_ProcessId()"] = "tells the monitor which process is ours, so that our own writes are not taken for the application's",
            ["System.IO.Path::GetFileNameWithoutExtension(System.String)"] = "names a saved scenario after its file, as text, and never asks the disk",
            ["System.IO.Path::GetPathRoot(System.String)"] = "sees whether a scenario would be saved on the virtual device, from the text of its path",
            ["System.TimeProvider::GetTimestamp()"] = "the clock a manual session was handed, so that a test can hold it still",
            ["System.TimeProvider::GetElapsedTime(System.Int64)"] = "the same clock",
        },
    };

    [Theory]
    [InlineData("Vpl.Core")]
    [InlineData("Vpl.Application")]
    public void AnInnerLayerReachesTheWorldOnlyWhereThisSaysItMay(string layer)
    {
        AssemblyFacts facts = AssemblyFacts.Read(ProjectGraph.BuiltPath(layer));
        List<string> problems = Problems(facts, Assemblies[layer], Allowed[layer].Keys);

        // A reader that read nothing finds nothing wrong, so the layer has to have been read.
        Assert.True(facts.MemberReferences.Count > 100, $"{layer} was read as using {facts.MemberReferences.Count} members, which is not the real file.");
        Assert.True(
            problems.Count == 0,
            $"{layer} takes the clock, the disk, chance and the machine from the ports it is handed, never by itself. "
            + "Take what it needs as an argument or through a port. If it truly cannot, name the member here with its reason:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [InlineData("System.IO.File::ReadAllText(System.String)")]
    [InlineData("System.IO.Path::GetTempPath()")]
    [InlineData("System.DateTime::get_UtcNow()")]
    [InlineData("System.Random::get_Shared()")]
    [InlineData("System.Environment::GetEnvironmentVariable(System.String)")]
    [InlineData("System.Threading.Tasks.Task::Run(System.Action)")]
    [InlineData("System.Threading.Tasks.TaskFactory`1<System.Int32>::StartNew(System.Func`1<!0>)")]
    public void AReachIntoTheWorldIsNamed(string member) =>
        Assert.Contains(member, Assert.Single(Problems(Facts([member]), ["System.Runtime"], [])), StringComparison.Ordinal);

    [Fact]
    public void WhatIsAllowedPassesAndWhatIsGoneIsNamed()
    {
        const string Kept = "System.IO.Path::GetPathRoot(System.String)";

        Assert.Empty(Problems(Facts([Kept, "System.DateTime::ToString(System.String)"]), ["System.Runtime"], [Kept]));
        Assert.Contains("no longer uses", Assert.Single(Problems(Facts([]), ["System.Runtime"], [Kept])), StringComparison.Ordinal);
        Assert.Contains("System.Console", Assert.Single(Problems(Facts([]) with { AssemblyReferences = ["System.Runtime", "System.Console"] }, ["System.Runtime"], [])), StringComparison.Ordinal);
        Assert.Contains("no longer built against", Assert.Single(Problems(Facts([]), ["System.Runtime", "System.Linq"], [])), StringComparison.Ordinal);
    }

    private static List<string> Problems(AssemblyFacts facts, IReadOnlyCollection<string> assemblies, IReadOnlyCollection<string> allowed)
    {
        string[] reached = [.. facts.MemberReferences.Where(member => World.Any(door => member.StartsWith(door, StringComparison.Ordinal)))];

        return
        [
            .. facts.AssemblyReferences.Except(assemblies, StringComparer.Ordinal).Select(name => $"  is built against {name}, which is not on its list"),
            .. assemblies.Except(facts.AssemblyReferences, StringComparer.Ordinal).Select(name => $"  is no longer built against {name}. Take it off the list"),
            .. reached.Except(allowed, StringComparer.Ordinal).Select(member => $"  uses {member}"),
            .. allowed.Except(reached, StringComparer.Ordinal).Select(member => $"  no longer uses {member}. Take it off the list"),
        ];
    }

    private static AssemblyFacts Facts(string[] members) => new("Planted.dll", "Planted", ["System.Runtime"], [], members, []);
}
