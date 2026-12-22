namespace Vpl.Core.Runs;

/// <summary>
/// The component that starts the application under test and waits for it to finish.
/// </summary>
/// <remarks>
/// Defined by the core, implemented by an adapter, so the dependency points downwards -
/// the same shape as the device executor and for a sharper reason. ExecutionBoundaryTests
/// forbids the core, the scenario reader AND the command line from referencing the
/// assembly that starts processes, so an adapter behind this port is the only place a
/// launch can live. A guard written for safety turned out to settle the architecture.
///
/// 🔴 ONE ROLE, AND IT BLOCKS. The device has to live exactly as long as the application,
/// so the caller creates the device, arms the fault, calls this, and releases afterwards.
/// Splitting it into "start" and "wait" would be an abstraction with no consumer today
/// (rule 06 section 12). The consumer that will force the split is named: observing I/O
/// while the application is still running.
///
/// ⚠️ IT NEVER DECIDES WHETHER IT MAY RUN. Consent belongs to LaunchConsent in this same
/// namespace and to the surface that can ask a person. An implementation of this port
/// that checked for itself would put the decision where no test can reach it and would
/// let a second caller skip it.
/// </remarks>
public interface IApplicationLauncher
{
    /// <summary>Starts the application described by a profile and waits for it to end.</summary>
    /// <remarks>
    /// Takes the profile rather than a command line string. Joining a program and its
    /// arguments into one string is where a quoting mistake becomes argument injection,
    /// so the joined form exists only for showing to a person and never travels here.
    ///
    /// 🔴 CANCELLING ENDS THE APPLICATION'S WHOLE PROCESS TREE - ADR-57. The device lives
    /// exactly as long as the application, so an interrupted run cannot release it while
    /// the application still writes, and a program with a window never receives Ctrl+C at
    /// all. Ending the tree is the adapter's job because only the adapter holds the process.
    /// Already cancelled on entry means nothing is started.
    /// </remarks>
    LaunchOutcome StartAndWait(LaunchProfile profile, CancellationToken stop);
}

/// <summary>What an attempt to start the application under test produced.</summary>
/// <remarks>
/// 🔴 THE APPLICATION'S EXIT CODE IS NOT THE TOOL'S EXIT CODE, and keeping the two apart
/// is most of the reason this type exists. An application that ends with 1 is the SUBJECT
/// of the run, not a failure of the tool: the scenario may well have been asking whether
/// it fails, and that is a question for a verdict rule rather than for the process result.
/// Folding them together would hand somebody's pipeline a red build for the behaviour it
/// asked us to provoke.
///
/// ⚠️ THE EXIT CODE IS NULLABLE AND THAT IS DELIBERATE. A launch that never happened has
/// no exit code, and reporting zero for it would be indistinguishable from an application
/// that started and ended cleanly - the worst direction, because zero reads as success.
/// This is architecture 14c applied at the smallest possible scale: four states rather
/// than a value with an empty case.
/// </remarks>
public sealed record LaunchOutcome
{
    private LaunchOutcome(
        bool started,
        int? applicationExitCode,
        string? messageKey,
        string detail,
        ExitCode exitCode,
        bool wasInterrupted = false,
        string outputNotRelayed = "",
        string treeNotEnded = "")
    {
        Started = started;
        ApplicationExitCode = applicationExitCode;
        MessageKey = messageKey;
        Detail = detail;
        this.exitCode = exitCode;
        WasInterrupted = wasInterrupted;
        OutputNotRelayed = outputNotRelayed;
        TreeNotEnded = treeNotEnded;
    }

    /// <summary>Whether the launch ended because the run was asked to stop.</summary>
    /// <remarks>
    /// Kept apart from the exit code, because the code a killed process ends with says
    /// nothing true about the application: it is whatever ending a tree leaves behind.
    /// </remarks>
    public bool WasInterrupted { get; }

    /// <summary>
    /// Why some of the application's output could not be passed on, or empty when all of it was.
    /// </summary>
    /// <remarks>
    /// 🔴 R05, MEASURED 2026-10-26: a broken pipe on our diagnostic channel does not throw -
    /// the console swallows it - but a full disk under a redirected one does (read in the
    /// .NET source). Relaying happens on a reader thread, where an exception ends the
    /// process with the device attached, so the launcher stops relaying instead and the
    /// run says so once the application has finished. Losing evidence quietly would be the
    /// silence inviolable rule 1 forbids.
    /// </remarks>
    public string OutputNotRelayed { get; }

    /// <summary>
    /// Why a stop may have left part of the application's tree running, in the system's own
    /// words, or empty when it reached all of it. Only a stopped launch fills it.
    /// </summary>
    /// <remarks>
    /// 🔴 THE TREE INCLUDES WHAT THE APPLICATION STARTED THROUGH A PROGRAM THAT HAS ENDED -
    /// applicationTree in the glossary. Such a process is nobody's child any more, so only a
    /// launcher that held the whole tree from the start can end it, and Windows can refuse
    /// either step. The run releases the device either way, so a stop that may have missed
    /// something is said rather than left for a person to discover as a process writing into
    /// a device that is no longer there (inviolable rule 1).
    /// </remarks>
    public string TreeNotEnded { get; }

    /// <summary>
    /// The programs the application started that were still running when the launch stopped waiting.
    /// Filled only when the application ended by itself.
    /// </summary>
    /// <remarks>
    /// 🔴 A RUN ENDS WITH THE APPLICATION, NOT WITH EVERYTHING IT STARTED - ADR-72, OBS-133. A program
    /// left in the background would otherwise keep the device attached, and a pipeline waiting, for
    /// as long as it lives. The device is released, so these programs lose it, and the run names
    /// them: one of them may be the program the person meant to test.
    /// </remarks>
    public IReadOnlyList<ProgramLeftRunning> LeftRunning { get; init; } = [];

    /// <summary>
    /// Whether something still held the application's output after the application had ended by itself.
    /// </summary>
    /// <remarks>
    /// Worth a word of its own only when <see cref="LeftRunning"/> is empty: then something is
    /// running and nobody can say what.
    /// </remarks>
    public bool OutputStillHeld { get; init; }

    private readonly ExitCode exitCode;

    /// <summary>Whether the program was actually started.</summary>
    public bool Started { get; }

    /// <summary>The process that was started and the two moments around its life, or null when none was.</summary>
    /// <remarks>
    /// 🔴 THE ROLE STAYS ONE - ADR-62, decision of step A3. The input-output monitor picks the root of
    /// the application's tree after the fact, from this process id and the two instants, so the
    /// launcher never had to be split into "start" and "wait" for it.
    /// </remarks>
    public LaunchedProcess? Process { get; init; }

    /// <summary>
    /// The code the application ended with, or null when it never started.
    /// </summary>
    public int? ApplicationExitCode { get; }

    /// <summary>Translation key, never the message itself.</summary>
    public string? MessageKey { get; }

    /// <summary>
    /// What the operating system said, in its own words. Empty when it said nothing.
    /// </summary>
    /// <remarks>
    /// Evidence after the sentence, never instead of it - the same arrangement the
    /// device adapter uses for its initiator transcript. "Could not start" is our
    /// wording and it is translatable. "Access is denied" against "cannot find the
    /// file" is the system's, it is the half that tells a person what to fix, and
    /// inventing our own version of it would be inventing detail.
    /// </remarks>
    public string Detail { get; }

    /// <summary>
    /// The code the RUN should end with when the launch itself failed.
    /// </summary>
    /// <remarks>
    /// Only meaningful when the launch failed. A successful launch leaves the run's exit
    /// code to everything else the run has to say, which is why this is not offered as
    /// "the exit code of the launch" - it is the code a failure carries with it, in the
    /// same shape every other outcome in this codebase uses.
    /// </remarks>
    public ExitCode FailureExitCode => this.exitCode;

    /// <summary>The application ran to completion and ended with this code.</summary>
    public static LaunchOutcome Ran(int applicationExitCode, string outputNotRelayed = "") =>
        new(started: true, applicationExitCode, messageKey: null, string.Empty, ExitCode.Ok,
            wasInterrupted: false, outputNotRelayed);

    /// <summary>
    /// The run was asked to stop, so the application was ended or never started.
    /// </summary>
    /// <remarks>
    /// The exit code is the one the ended process left, or null when nothing was started.
    /// The run's own code comes from the interruption, never from here.
    ///
    /// Two sentences, because "the application was ended" said about a program that never
    /// ran is a claim about evidence that does not exist - found on the test machine,
    /// where the first wording also pointed at a code nobody printed.
    /// </remarks>
    public static LaunchOutcome Interrupted(
        bool started, int? applicationExitCode, string outputNotRelayed = "", string treeNotEnded = "") =>
        new(
            started,
            applicationExitCode,
            started ? RunMessageKeys.ApplicationEndedByInterruption : RunMessageKeys.ApplicationNotStartedByInterruption,
            string.Empty,
            ExitCode.Interrupted,
            wasInterrupted: true,
            outputNotRelayed,
            treeNotEnded);

    /// <summary>
    /// The program could not be started at all - missing, not runnable, or refused.
    /// </summary>
    /// <remarks>
    /// Carries DATA rather than CONFIG. The profile was well formed and understood, and
    /// what failed was carrying it out, which is the exact distinction the exit code
    /// table draws between the two.
    /// </remarks>
    public static LaunchOutcome CouldNotStart(string messageKey, string detail = "") =>
        new(started: false, applicationExitCode: null, messageKey, detail, ExitCode.Data);
}

/// <summary>The application's own process and the two moments around its life.</summary>
/// <remarks>
/// ⚠️ THE START IS READ BEFORE THE PROCESS IS ASKED FOR, NOT WHEN IT BEGAN. The system starts it
/// somewhere inside the call, so the process's own start lies between StartRequestedAt and EndedAt,
/// which is the window the monitor chooses the root of the tree by. The end is the application's
/// own: what it left running and what was still in its output come after it.
/// </remarks>
/// <param name="ProcessId">The id the system gave the started process.</param>
/// <param name="StartRequestedAt">The instant just before the process was asked for.</param>
/// <param name="EndedAt">The instant the wait for it returned.</param>
public sealed record LaunchedProcess(int ProcessId, RunInstant StartRequestedAt, RunInstant EndedAt);

/// <summary>A program the application started and left running when it ended.</summary>
/// <param name="Name">What Windows calls the program, or empty when it would not say.</param>
/// <param name="ProcessId">Its process id, as Task Manager shows it.</param>
public sealed record ProgramLeftRunning(string Name, int ProcessId);
