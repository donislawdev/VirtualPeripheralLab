using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Holds the execution boundary: nothing a scenario travels through can start a
/// process.
/// </summary>
/// <remarks>
/// 🔴 THIS GUARD EXISTS BECAUSE THE OLD ONE IS ABOUT TO STOP BEING TRUE, and the code
/// it replaces said so itself. ForbiddenFields refuses field names that would carry a
/// command, and its own remarks call that list a loud early warning rather than the
/// primary defence. The primary defence was structural: no code path in this product
/// executed anything at all, so a command field would have been inert even if it
/// slipped past the list. That file names its own expiry condition - "if a code path
/// that executes anything is ever added, this comment is the one that stopped being
/// true".
///
/// P5a adds that code path. ADR-30 therefore requires the structural defence to be
/// replaced by a mechanism in the same slice that removes it, rather than later.
///
/// WHAT IT MEASURES: the assemblies each unit ACTUALLY references, which is what the
/// compiler recorded. Declaring a reference and never using it does not appear here -
/// the reference matrix in this same suite reads declarations and answers the other
/// half of the question. Neither subsumes the other.
///
/// WHY THE COMMAND LINE IS ON THE LIST and not only the core. RunScenario lives there.
/// If anything is ever going to grow a process start next to scenario reading, that is
/// where it will happen. Keeping the command line clean forces the launcher to arrive
/// as an adapter behind a port, which is the architecture anyway - so the guard holds
/// a design decision rather than only a safety one.
///
/// WHAT IT DOES NOT SEE, named rather than implied: a process started through a
/// reference this list does not name - reflection into the runtime, a native call
/// through P/Invoke, or a helper in some future assembly nobody added here. It is
/// defence in depth beside ForbiddenFields, not a proof.
///
/// 🔴 ONE MORE BLIND SPOT, AND IT WAS MEASURED RATHER THAN REASONED ABOUT. Naming the
/// type without calling anything on it is invisible here: a line containing only
/// typeof(Process) leaves the recorded reference list unchanged, because the type
/// resolves through a forwarding facade. Building the command line with that line added
/// produced a reference list identical to the one without it. A real call records the
/// implementing assembly immediately - checked the same way, on the same build.
///
/// That gap is narrower than it sounds and it is worth saying why: a mention that calls
/// nothing cannot start a process either. What this guard watches for is USE, and use
/// is what shows up.
/// </remarks>
public sealed class ExecutionBoundaryTests
{
    /// <summary>The assembly that carries Process on this runtime.</summary>
    /// <remarks>
    /// Measured rather than assumed: Vpl.Adapters.Iscsi calls out to sc.exe and its
    /// recorded references name exactly this. The positive control below re-measures
    /// it on every run, so a rename in the runtime turns the guard red instead of
    /// quietly making every unit look clean.
    /// </remarks>
    private const string ProcessAssembly = "System.Diagnostics.Process";

    /// <summary>Every unit a scenario passes through, from file to exit code.</summary>
    private static readonly string[] OnTheScenarioPath =
    [
        "Vpl.Adapters.Storage",
        "Vpl.Core",
        "Vpl.Cli",
    ];

    /// <summary>A unit that legitimately starts processes, used as the positive control.</summary>
    private const string StartsProcessesOnPurpose = "Vpl.Adapters.Iscsi";

    [Fact]
    public void NothingOnTheScenarioPathCanStartAProcess()
    {
        var offenders = new List<string>();

        foreach (string project in OnTheScenarioPath)
        {
            Assembly built = Built(project);

            if (built.GetReferencedAssemblies().Any(reference =>
                    string.Equals(reference.Name, ProcessAssembly, StringComparison.Ordinal)))
            {
                offenders.Add($"{project} references {ProcessAssembly}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "The scenario path can reach process start: " + string.Join("; ", offenders));
    }

    /// <summary>
    /// 🔴 THE POSITIVE CONTROL, and without it the test above proves nothing.
    /// </summary>
    /// <remarks>
    /// A guard looking for a reference it can no longer recognise reports every unit as
    /// clean and looks exactly like a guard that found nothing wrong. So one unit that
    /// SHOULD carry the reference is checked on every run: the iSCSI adapter calls out
    /// to sc.exe and iscsicli, so it must show up.
    ///
    /// If this ever goes red, read it as "the detection broke", not as "the adapter got
    /// tidier". The check above is worthless until this one passes.
    /// </remarks>
    [Fact]
    public void TheGuardCanStillRecogniseAProcessReferenceWhenOneIsThere()
    {
        Assembly adapter = Built(StartsProcessesOnPurpose);

        Assert.True(
            adapter.GetReferencedAssemblies().Any(reference =>
                string.Equals(reference.Name, ProcessAssembly, StringComparison.Ordinal)),
            $"{StartsProcessesOnPurpose} no longer references {ProcessAssembly}, so the check "
            + "above cannot tell a clean unit from a blind reader.");
    }

    /// <summary>The floor. An empty scan has no offenders in it.</summary>
    /// <remarks>
    /// Structural rather than numeric, like every other floor in this project: it
    /// demands that each named unit was found and loaded, and that loading produced a
    /// non-trivial reference list. A path that resolved to nothing would otherwise pass
    /// the check above in silence.
    /// </remarks>
    [Fact]
    public void TheGuardActuallyLoadedEveryUnitItClaimsToHaveChecked()
    {
        foreach (string project in OnTheScenarioPath.Append(StartsProcessesOnPurpose))
        {
            Assembly built = Built(project);

            Assert.True(
                built.GetReferencedAssemblies().Length > 1,
                $"{project} was loaded from {built.Location} and records almost no references, "
                + "which reads as a stub rather than as the real unit.");
        }
    }

    /// <summary>Loads a project's built assembly, found rather than guessed.</summary>
    /// <remarks>
    /// The file name is NOT the project name - Vpl.Cli builds vpl.dll - so it is read
    /// from the project file instead of assumed. The configuration folder is searched
    /// rather than hard coded, because a Release test pass puts the output somewhere
    /// else and a guard that only works in Debug is a guard that stops working exactly
    /// when somebody runs the full pipeline.
    /// </remarks>
    private static Assembly Built(string project)
    {
        string directory = Path.Combine(ProjectGraph.RepositoryRoot(), "src", project);
        string fileName = AssemblyNameOf(directory, project) + ".dll";

        string[] found = Directory.Exists(Path.Combine(directory, "bin"))
            ? Directory.GetFiles(Path.Combine(directory, "bin"), fileName, SearchOption.AllDirectories)
            : [];

        Assert.True(found.Length > 0, $"No built assembly named {fileName} under {directory}/bin.");

        // Newest wins when both configurations are present. Judging the stale one would
        // report the state of a build nobody is running.
        string newest = found.OrderByDescending(File.GetLastWriteTimeUtc).First();
        return Assembly.LoadFrom(newest);
    }

    private static string AssemblyNameOf(string directory, string project)
    {
        XDocument file = XDocument.Load(Path.Combine(directory, $"{project}.csproj"));

        string? declared = file
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "AssemblyName")?
            .Value;

        return string.IsNullOrWhiteSpace(declared) ? project : declared.Trim();
    }
}
