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
    /// </remarks>
    LaunchOutcome StartAndWait(LaunchProfile profile);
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
        ExitCode exitCode)
    {
        Started = started;
        ApplicationExitCode = applicationExitCode;
        MessageKey = messageKey;
        Detail = detail;
        this.exitCode = exitCode;
    }

    private readonly ExitCode exitCode;

    /// <summary>Whether the program was actually started.</summary>
    public bool Started { get; }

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
    /// wording and it is translatable; "access is denied" against "cannot find the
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
    public static LaunchOutcome Ran(int applicationExitCode) =>
        new(started: true, applicationExitCode, messageKey: null, string.Empty, ExitCode.Ok);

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
