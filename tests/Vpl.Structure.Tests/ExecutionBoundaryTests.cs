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
/// ✅ THE CODE PATH ARRIVED ON 2026-09-01 AND THIS GUARD DID NOT MOVE, which is the
/// outcome it was written for and is worth recording where it was predicted. `vpl run`
/// now starts the application under test, through Vpl.Adapters.Launch behind a port. The
/// command line references that project and STILL does not reference the assembly that
/// carries Process - measured on the build that shipped the change, not reasoned about.
/// Composing a port is not the same as being able to use what implements it.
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
/// ⚠️ WHAT IT DOES NOT CLAIM, now that a launcher exists: it does not say the command
/// line cannot reach a process start at all. It obviously can, by calling through the
/// port - that is the feature. It says no unit on the scenario path can start one
/// ITSELF, which keeps the reviewable surface of "what can run a program" down to the
/// files this suite names below.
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
    /// <remarks>
    /// Vpl.Application joined in A4a, when the run moved into it. It orchestrates the launch
    /// and must reach it only through the launcher port it is handed - the same terms the
    /// command line has always had.
    ///
    /// Vpl.Gui joined with the run screen, when the interface began running scenarios and
    /// composing the launcher. Same terms again: a screen hands the use case a launcher and
    /// never starts a program itself.
    ///
    /// Vpl.Adapters.Observation joined in A4b with the run's clock and lock. It is the unit that
    /// will watch the application's process tree, and it watches it from the system's events -
    /// a unit that observes processes has no reason to be able to start one.
    /// </remarks>
    private static readonly string[] OnTheScenarioPath =
    [
        "Vpl.Adapters.Storage",
        "Vpl.Adapters.Observation",
        "Vpl.Core",
        "Vpl.Application",
        "Vpl.Cli",
        "Vpl.Gui",
    ];

    /// <summary>
    /// Every unit that legitimately starts processes, used as the positive control.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS LIST IS ALSO THE ANSWER TO "WHERE CAN THIS PRODUCT RUN A PROGRAM", and it
    /// is meant to be read that way rather than as test scaffolding. Two entries, both
    /// deliberate: the iSCSI adapter calls out to sc.exe and iscsicli to attach a device,
    /// and the launch adapter starts the application under test. Anything else appearing
    /// here later is a decision somebody has to make in the open.
    ///
    /// The launch adapter also starts this program again as administrator when a person
    /// presses the window's offer (ElevatedRestart, 2026-12-16). That is a second process
    /// start in a unit already on this list rather than a third unit, and it is not on the
    /// scenario path: it starts this program's own file, and the form it carries only fills
    /// the new window's fields (FormHandover).
    /// </remarks>
    private static readonly string[] StartProcessesOnPurpose =
    [
        "Vpl.Adapters.Iscsi",
        "Vpl.Adapters.Launch",
    ];

    [Fact]
    public void NothingOnTheScenarioPathCanStartAProcess()
    {
        var offenders = new List<string>();

        foreach (string project in OnTheScenarioPath)
        {
            Assembly built = ProjectGraph.Built(project);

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
    /// clean and looks exactly like a guard that found nothing wrong. So the units that
    /// SHOULD carry the reference are checked on every run: the iSCSI adapter calls out
    /// to sc.exe and iscsicli, and the launch adapter starts the application under test.
    ///
    /// If this ever goes red, read it as "the detection broke", not as "the adapter got
    /// tidier". The check above is worthless until this one passes.
    ///
    /// ⚠️ It also answers a second question, which is why the launch adapter was added
    /// here on 2026-09-01 rather than left out: a launcher that had quietly stopped
    /// starting processes - stubbed out, or reduced to a type mention that resolves
    /// through a facade - would pass every other test in this file while `vpl run`
    /// launched nothing at all.
    /// </remarks>
    [Fact]
    public void TheGuardCanStillRecogniseAProcessReferenceWhenOneIsThere()
    {
        var blind = new List<string>();

        foreach (string project in StartProcessesOnPurpose)
        {
            Assembly adapter = ProjectGraph.Built(project);

            if (!adapter.GetReferencedAssemblies().Any(reference =>
                    string.Equals(reference.Name, ProcessAssembly, StringComparison.Ordinal)))
            {
                blind.Add(project);
            }
        }

        Assert.True(
            blind.Count == 0,
            "These units are supposed to start processes and no longer reference "
            + $"{ProcessAssembly}, so the check above cannot tell a clean unit from a "
            + "blind reader: " + string.Join("; ", blind));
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
        foreach (string project in OnTheScenarioPath.Concat(StartProcessesOnPurpose))
        {
            Assembly built = ProjectGraph.Built(project);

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

}
