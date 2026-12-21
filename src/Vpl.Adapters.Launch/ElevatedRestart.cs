using System.ComponentModel;
using System.Diagnostics;

namespace Vpl.Adapters.Launch;

/// <summary>How a request to start this program again as administrator ended.</summary>
public enum ElevatedRestartOutcome
{
    /// <summary>The new process started. The window that asked has nothing left to do.</summary>
    Started,

    /// <summary>The person answered no when Windows asked. An answer, not a failure.</summary>
    Declined,

    /// <summary>Windows did not start it, for the reason in the system's words.</summary>
    NotStarted,
}

/// <summary>What became of a restart as administrator, with the system's words when it did not start.</summary>
public sealed record ElevatedRestartAnswer(ElevatedRestartOutcome Outcome, string SystemWords);

/// <summary>
/// Starts this program again as administrator, at the press of a button that says so.
/// </summary>
/// <remarks>
/// 🔴 HERE BECAUSE THIS UNIT ALREADY STARTS PROCESSES ON PURPOSE, AND THE WINDOW MAY NOT.
/// ExecutionBoundaryTests keeps System.Diagnostics.Process out of every unit a scenario
/// travels through, the window included, and names the two units that start processes. A
/// restart is a process start, so it lives in one of those two rather than opening a third -
/// and the window reaches it the way it reaches the launcher, through a call whose signature
/// carries only text, so the window's own references stay as the guard requires.
///
/// IT IS NOT ON THE SCENARIO PATH. What it starts is this program's own file
/// (<see cref="Environment.ProcessPath"/>), never a path from a scenario, a profile or a field.
/// The arguments are the caller's, and the window passes its form there only as one encoded
/// text that the new window reads as hostile and uses to fill its fields (FormHandover).
///
/// THE SHELL'S runas VERB, so Windows asks the person - this code holds no right to grant and
/// never tries another way. ERROR_CANCELLED is the person's answer and comes back as
/// <see cref="ElevatedRestartOutcome.Declined"/>, not as a failure, because a window that read
/// "no" as broken would tell them something false about their own choice.
///
/// No test runs <see cref="Start"/>: a test that did would put a UAC prompt on the screen of
/// whoever ran it. What the window decides around it is tested where it is decided.
/// </remarks>
public static class ElevatedRestart
{
    /// <summary>ERROR_CANCELLED: the person answered no to the prompt.</summary>
    private const int Cancelled = 1223;

    /// <summary>Asks Windows to start this program again as administrator with these arguments.</summary>
    /// <remarks>
    /// The argument list rather than one string, so each argument arrives whole whatever it
    /// holds - the runtime quotes them, nobody here does.
    /// </remarks>
    public static ElevatedRestartAnswer Start(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // A process with no file on disk is not a state this program reaches. Said rather than
        // assumed, because "started" here would close the only window the person has.
        if (Environment.ProcessPath is not { } program)
        {
            return new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, string.Empty);
        }

        // UseShellExecute is what makes the verb mean anything: runas is a shell verb.
        var request = new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas" };
        foreach (string argument in arguments)
        {
            request.ArgumentList.Add(argument);
        }

        try
        {
            using Process? started = Process.Start(request);

            return started is null
                ? new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, string.Empty)
                : new ElevatedRestartAnswer(ElevatedRestartOutcome.Started, string.Empty);
        }
        catch (Win32Exception declined) when (declined.NativeErrorCode == Cancelled)
        {
            return new ElevatedRestartAnswer(ElevatedRestartOutcome.Declined, string.Empty);
        }
        catch (Win32Exception failed)
        {
            return new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, failed.Message);
        }
    }
}
