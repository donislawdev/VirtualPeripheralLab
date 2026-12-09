namespace Vpl.Core.Runs;

/// <summary>What the run learned about starting the application under test.</summary>
/// <remarks>
/// Four states rather than a boolean and a number, for the reason architecture 14c
/// gives: "was not asked for", "was refused", "could not start" and "ran and ended
/// with 3" are four different things a report has to keep apart. A boolean pair would
/// let a run that never asked look like a run that asked and got nothing.
///
/// 🔴 STOP IS A FIELD OF ITS OWN BECAUSE IT ANSWERS A DIFFERENT QUESTION. It is the
/// code the run has to end with, and a run can be told to end AFTER the application
/// has finished - a device that would not go away is only found then. The application
/// still ran in that run, so what is known about it stays and only the stop is added.
/// Replacing the whole step reported a program that had done its job as one that never
/// started, which hands whoever reads the report the opposite cause - OBS-74.
///
/// In the core since A4a as part of the run report model (architecture 1b and 1d). It
/// lived as a private type of the command line until then.
/// </remarks>
public readonly record struct LaunchStep(
    bool Requested, bool Performed, int? ApplicationExitCode, ExitCode? Stop, bool EndedByInterruption = false)
{
    /// <summary>The started process and the moments around it, or null when nothing was started.</summary>
    public LaunchedProcess? Process { get; init; }

    /// <summary>Nobody named a profile, so nothing about launching arises.</summary>
    public static LaunchStep NotRequested => new(false, false, null, null);

    /// <summary>Asked for, never performed, and the run has to end here instead.</summary>
    /// <remarks>
    /// Only for a launch that did not happen. A stop found after the application ran
    /// goes onto the step the run already has, never in place of it.
    /// </remarks>
    public static LaunchStep StoppedAt(ExitCode code) => new(true, false, null, code);

    /// <summary>The application started and ended with its own code.</summary>
    public static LaunchStep Ran(int applicationExitCode) =>
        new(true, true, applicationExitCode, null);

    /// <summary>The run was interrupted, so the application was ended or never started.</summary>
    /// <remarks>
    /// What is known stays: whether it started and the code its ended process left.
    /// The stop is the interruption's, decided in the core - ADR-57.
    /// </remarks>
    public static LaunchStep Interrupted(bool performed, int? applicationExitCode, ExitCode stop) =>
        new(true, performed, applicationExitCode, stop, EndedByInterruption: true);
}
