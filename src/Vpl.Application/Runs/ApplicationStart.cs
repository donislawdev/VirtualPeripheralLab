using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Runs;

namespace Vpl.Application.Runs;

/// <summary>Starts the application under test and waits for it, saying how it ended.</summary>
/// <remarks>
/// Reached only once the command has been shown and consent settled, and only once the device
/// it is meant to exercise exists. Nothing here asks permission - a second copy of that
/// decision, in the one place no test could reach without starting a program, is exactly how a
/// gate stops being one.
///
/// The launcher is a port, and on the command line it writes the application's own output to
/// the DIAGNOSTIC channel. Letting it inherit the data channel would put a child process's
/// words in the middle of the machine report, and the report is what somebody's pipeline parses.
/// </remarks>
internal sealed class ApplicationStart(INarrator narrator, IApplicationLauncher launcher, RunInterruption interruption)
{
    /// <summary>How many programs left running are named. The rest are counted.</summary>
    private const int NamedAtMost = 5;

    public LaunchStep Start(LaunchProfile profile)
    {
        narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchStarting));

        // 🔴 THE INTERRUPTION'S TOKEN, SO THAT Ctrl+C ENDS THE APPLICATION - ADR-57. A
        // console application gets the same Ctrl+C from the console it shares with us, a
        // program with a window gets nothing, and the run cannot release a device the
        // application is still writing to.
        LaunchOutcome outcome = launcher.StartAndWait(profile, interruption.StopRequested);

        if (outcome.WasInterrupted)
        {
            // The code goes into the sentence, because the report that also carries it is
            // on the other channel and a person reading this one would otherwise be told
            // about a number they never see.
            narrator.Say(outcome.ApplicationExitCode is { } endedWith
                ? NarratorLine.Of(outcome.MessageKey ?? string.Empty, endedWith)
                : NarratorLine.Of(outcome.MessageKey ?? string.Empty));

            // Before the release, which goes ahead regardless: a process the stop missed may
            // still be writing, and the person has to hear that while it can still be looked for.
            if (outcome.TreeNotEnded.Length > 0)
            {
                narrator.Say(NarratorLine.Of(RunMessageKeys.ApplicationTreeNotEnded, outcome.TreeNotEnded));
            }

            OutputNotRelayed(outcome);
            return LaunchStep.Interrupted(
                outcome.Started,
                outcome.ApplicationExitCode,
                interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted)) with { Process = outcome.Process };
        }

        if (!outcome.Started || outcome.ApplicationExitCode is not { } applicationCode)
        {
            narrator.Say(NarratorLine.Of(outcome.MessageKey ?? string.Empty));

            // Evidence after the sentence, never instead of it. "Cannot find the file"
            // and "access is denied" send a person to two different repairs, and only
            // the system knows which one happened.
            if (outcome.Detail.Length > 0)
            {
                narrator.Say(NarratorLine.Verbatim(outcome.Detail));
            }

            return LaunchStep.StoppedAt(outcome.FailureExitCode);
        }

        narrator.Say(NarratorLine.Of(ApplicationMessageKeys.LaunchApplicationEnded, applicationCode));
        ProgramsLeftRunning(outcome);
        OutputNotRelayed(outcome);
        return LaunchStep.Ran(applicationCode) with { Process = outcome.Process };
    }

    /// <summary>Says what goes on running after the application, before the device is taken from it.</summary>
    private void ProgramsLeftRunning(LaunchOutcome outcome)
    {
        if (outcome.LeftRunning.Count > 0)
        {
            narrator.Say(NarratorLine.Of(RunMessageKeys.ProgramsLeftRunning, Listed(outcome.LeftRunning)));
        }
        else if (outcome.OutputStillHeld)
        {
            narrator.Say(NarratorLine.Of(RunMessageKeys.OutputStillHeld));
        }
    }

    /// <summary>The programs in the form Task Manager finds them by, the same in every language.</summary>
    private static string Listed(IReadOnlyList<ProgramLeftRunning> programs)
    {
        IEnumerable<string> named = programs
            .Take(NamedAtMost)
            .Select(program => string.Create(CultureInfo.InvariantCulture, $"{program.Name} (PID {program.ProcessId})").Trim());
        string more = programs.Count > NamedAtMost
            ? string.Create(CultureInfo.InvariantCulture, $", ... (+{programs.Count - NamedAtMost})")
            : string.Empty;

        return string.Join(", ", named) + more;
    }

    /// <summary>Says that some of the application's output never reached the person.</summary>
    /// <remarks>
    /// R05. The launcher stopped relaying rather than let a failing write end the process
    /// from a reader thread, and the evidence it could not pass on is named here once.
    /// Said through TrySay, because the channel that failed may be the one this goes to.
    /// </remarks>
    private void OutputNotRelayed(LaunchOutcome outcome)
    {
        if (outcome.OutputNotRelayed.Length > 0)
        {
            narrator.TrySay(NarratorLine.Of(RunMessageKeys.OutputNotRelayed, outcome.OutputNotRelayed));
        }
    }
}
