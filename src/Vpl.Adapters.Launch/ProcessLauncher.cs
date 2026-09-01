using System.ComponentModel;
using System.Diagnostics;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Launch;

/// <summary>
/// Starts the application under test as a real process and waits for it to finish.
/// </summary>
/// <remarks>
/// 🔴 THE ONLY TYPE IN THIS PRODUCT THAT STARTS A PROCESS ON THE SCENARIO PATH, and the
/// only one that may. ExecutionBoundaryTests reads the assemblies the core, the scenario
/// reader and the command line actually reference and refuses the one that carries
/// Process - so everything a launch needs had to end up here, behind a port, in a file
/// small enough to read in one sitting before trusting it.
///
/// IT DOES NOT DECIDE WHETHER IT MAY RUN. By the time anything calls this, the command
/// has been shown in three forms and consent has been settled by LaunchConsent and by
/// whoever could be asked. A permission check inside here would be a second copy of that
/// decision, in the one place no test can reach without starting a program.
///
/// ⚠️ WAITING IS UNBOUNDED, and that is recorded rather than hidden - OBS-38. An
/// application that hangs hangs the run, and the run then leaves a device attached
/// because it never reaches its own cleanup. The repair is a time limit on this role,
/// and a time limit is a contract for somebody else's pipeline rather than a constant,
/// so it waits for the slice that can measure a real application.
/// </remarks>
public sealed class ProcessLauncher : IApplicationLauncher
{
    private readonly TextWriter applicationOutput;
    private readonly Lock forwarding = new();

    /// <summary>Builds a launcher that relays the application's output somewhere.</summary>
    /// <param name="applicationOutput">
    /// Where the started application's own output is written. The caller chooses, and it
    /// chooses the DIAGNOSTIC channel: the application's words are material for a person,
    /// while our data channel carries a report a pipeline parses. An adapter reaching for
    /// the console itself would be an adapter deciding what a surface looks like.
    /// </param>
    public ProcessLauncher(TextWriter applicationOutput)
    {
        ArgumentNullException.ThrowIfNull(applicationOutput);
        this.applicationOutput = applicationOutput;
    }

    /// <inheritdoc/>
    public LaunchOutcome StartAndWait(LaunchProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ProcessStartInfo request = LaunchRequest.For(profile);

        try
        {
            using Process? started = Process.Start(request);

            if (started is null)
            {
                // Documented as possible when an existing process was reused rather than
                // a new one created. Nothing was started that we can wait for, so this
                // is reported as a failure to start rather than as a run of length zero.
                return LaunchOutcome.CouldNotStart(LaunchMessageKeys.CouldNotStart);
            }

            started.OutputDataReceived += this.Relay;
            started.ErrorDataReceived += this.Relay;
            started.BeginOutputReadLine();
            started.BeginErrorReadLine();

            // The parameterless wait, and the difference matters: it is the one that also
            // waits for the redirected streams to finish. Waiting with a timeout returns
            // as soon as the process ends and can leave the application's last lines
            // unread - evidence lost at exactly the moment it becomes interesting.
            started.WaitForExit();

            return LaunchOutcome.Ran(started.ExitCode);
        }
        catch (Win32Exception refused)
        {
            // The usual shapes: the program is not there, the path names a directory, or
            // the working directory does not exist. The system's own sentence travels
            // with ours because "cannot find the file" and "access is denied" send a
            // person to two completely different repairs.
            return LaunchOutcome.CouldNotStart(LaunchMessageKeys.CouldNotStart, refused.Message);
        }
        catch (InvalidOperationException malformed)
        {
            return LaunchOutcome.CouldNotStart(LaunchMessageKeys.CouldNotStart, malformed.Message);
        }
    }

    /// <summary>Passes one line of the application's output on, exactly as it came.</summary>
    /// <remarks>
    /// ⚠️ VERBATIM, INCLUDING ANYTHING HOSTILE IN IT, and that is a decision rather than
    /// an oversight. This is the application's own output, which is evidence: rewriting it
    /// would corrupt the thing a person is trying to read, and it would reach them
    /// unchanged anyway if they started the program themselves. verbatimDisplay exists for
    /// values THIS TOOL shows from somebody's file before acting on them, which is a
    /// different question from relaying what a program printed.
    ///
    /// Locked because both streams raise this on their own threads.
    /// </remarks>
    private void Relay(object sender, DataReceivedEventArgs line)
    {
        // Null marks the end of the stream rather than an empty line. Writing it would
        // add a blank line to somebody's log for every process that ever finished.
        if (line?.Data is not { } text)
        {
            return;
        }

        lock (this.forwarding)
        {
            this.applicationOutput.WriteLine(text);
        }
    }
}

/// <summary>Translation keys this adapter reports through.</summary>
/// <remarks>
/// Named here rather than spelled at each use, in the same shape the device adapter uses.
/// The adapter owns the KEY and the surface owns the sentence, so a message can be worded
/// differently on a screen than on a terminal without the adapter knowing either exists.
/// </remarks>
public static class LaunchMessageKeys
{
    public const string CouldNotStart = "error.launch.couldNotStart";
}
