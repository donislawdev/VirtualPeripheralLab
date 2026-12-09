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
/// application that hangs hangs the run. Since W11 a person can end it - Ctrl+C cancels
/// the wait, this ends the application's tree and the run releases its device (ADR-57) -
/// but a pipeline with nobody at the keyboard still waits for ever. The repair is a time
/// limit on this role, and a time limit is a contract for somebody else's pipeline rather
/// than a constant, so it waits for the slice that can measure a real application.
/// </remarks>
public sealed class ProcessLauncher : IApplicationLauncher
{
    private readonly TextWriter applicationOutput;
    private readonly Lock forwarding = new();

    /// <summary>Why relaying stopped, or null while it works. Guarded by the lock above.</summary>
    private string? relayFailure;

    /// <summary>Why a stop may have missed part of the tree, or null. Guarded by the lock above.</summary>
    private string? treeNotEnded;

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
    public LaunchOutcome StartAndWait(LaunchProfile profile, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ProcessStartInfo request = LaunchRequest.For(profile);

        // Asked before starting rather than discovered after. A run interrupted in the
        // moment between holding its device and reaching this line has nothing to gain from
        // a program that would be ended a millisecond later.
        if (stop.IsCancellationRequested)
        {
            return LaunchOutcome.Interrupted(started: false, applicationExitCode: null);
        }

        lock (this.forwarding)
        {
            this.relayFailure = null;
            this.treeNotEnded = null;
        }

        try
        {
            // 🔴 READ BEFORE THE PROCESS IS ASKED FOR - ADR-62, A3. The system creates it somewhere
            // inside the call, so its own start lies after this instant, which is the window the
            // input-output monitor picks the root of the application's tree by.
            var startRequestedAt = new RunInstant(Stopwatch.GetTimestamp());
            using Process? started = Process.Start(request);

            if (started is null)
            {
                // Documented as possible when an existing process was reused rather than
                // a new one created. Nothing was started that we can wait for, so this
                // is reported as a failure to start rather than as a run of length zero.
                return LaunchOutcome.CouldNotStart(LaunchMessageKeys.CouldNotStart);
            }

            // First, before the application can get far: whatever it starts from here on joins
            // the job, including what it starts through a program that then ends (OBS-113).
            using ApplicationTreeJob tree = ApplicationTreeJob.Hold(started);

            started.OutputDataReceived += this.Relay;
            started.ErrorDataReceived += this.Relay;
            started.BeginOutputReadLine();
            started.BeginErrorReadLine();

            // 🔴 REGISTERED AFTER THE START, AND A TOKEN CANCELLED IN BETWEEN STILL COUNTS:
            // registering on a cancelled token runs the callback at once, so the program is
            // ended right after it started rather than left running under a stopped run.
            using (stop.Register(() => this.EndTheTree(started, tree)))
            {
                // The parameterless wait, and the difference matters: it is the one that
                // also waits for the redirected streams to finish. Waiting with a timeout
                // returns as soon as the process ends and can leave the application's last
                // lines unread - evidence lost at exactly the moment it becomes interesting.
                // A process holding those streams outside the tree a stop can reach would hold
                // this wait as well, which is what the job above is for.
                started.WaitForExit();
            }

            var launched = new LaunchedProcess(
                started.Id, startRequestedAt, new RunInstant(Stopwatch.GetTimestamp()));

            string notRelayed;
            string notEnded;
            lock (this.forwarding)
            {
                notRelayed = this.relayFailure ?? string.Empty;
                notEnded = this.treeNotEnded ?? string.Empty;
            }

            LaunchOutcome outcome = stop.IsCancellationRequested
                ? LaunchOutcome.Interrupted(started: true, started.ExitCode, notRelayed, notEnded)
                : LaunchOutcome.Ran(started.ExitCode, notRelayed);

            return outcome with { Process = launched };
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
            // Once relaying has failed, the rest is dropped rather than tried line by line:
            // the channel that refused one line will refuse the next, and the reason is
            // already kept for the run to state.
            if (this.relayFailure is not null)
            {
                return;
            }

            try
            {
                this.applicationOutput.WriteLine(text);
            }
            catch (Exception failure) when (failure is IOException or ObjectDisposedException)
            {
                // 🔴 R05. This runs on a reader thread, where an exception nobody catches ends
                // the process and leaves the device attached. A broken pipe never gets here -
                // measured, the console swallows it - but a full disk under a redirected
                // channel throws (read in the .NET source), and so would a writer closed
                // under us. Kept, stated after the application ends, never thrown.
                this.relayFailure = failure.Message;
            }
        }
    }

    /// <summary>Ends the application and everything it started.</summary>
    /// <remarks>
    /// 🔴 THE WHOLE TREE - ADR-57, applicationTree in the glossary. An application under test
    /// may hand its work to a child, and a child left alive keeps writing into a device the run
    /// is about to put down, or keeps our pipes open so the wait above never returns. The job
    /// ends everything that joined it, including what was started through a program that has
    /// already ended. The walk from the top comes second and only matters for a process started
    /// in the moment before the application joined the job.
    ///
    /// 🔴 NOTHING HERE IS ALLOWED TO THROW: it runs on whichever thread cancelled the token - the
    /// window's worker or the console's Ctrl+C handler - where an exception ends the request
    /// with the device still attached. What could not be ended is kept and said by the run
    /// instead (TreeNotEnded), because the device is released either way.
    /// </remarks>
    private void EndTheTree(Process started, ApplicationTreeJob tree)
    {
        var missed = new List<string>();
        if (tree.NotHeld.Length > 0)
        {
            missed.Add(tree.NotHeld);
        }

        string refusedByTheJob = tree.EndAll();
        if (refusedByTheJob.Length > 0)
        {
            missed.Add(refusedByTheJob);
        }

        // When the job ended the tree, the application itself is already ending, and Windows
        // answers a second request for it with a refusal that means nothing.
        bool theJobEndedIt = missed.Count == 0;

        try
        {
            started.Kill(entireProcessTree: true);
        }
        catch (AggregateException some)
        {
            // Documented for .NET 10: not every process in the descendant tree could be ended.
            missed.AddRange(some.Flatten().InnerExceptions.Select(failure => failure.Message));
        }
        catch (Win32Exception refused) when (!theJobEndedIt)
        {
            missed.Add(refused.Message);
        }
        catch (Exception refused) when (refused is InvalidOperationException or Win32Exception
            or NotSupportedException)
        {
            // Already gone, or already ending because the job ended it. Either way the wait
            // above decides what happened, and it will.
        }

        if (missed.Count > 0)
        {
            lock (this.forwarding)
            {
                this.treeNotEnded = string.Join(" | ", missed.Distinct(StringComparer.Ordinal));
            }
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

    // OutputNotRelayed moved to RunMessageKeys in the core in A4a, with the same value: it
    // describes a field of LaunchOutcome, and the use case that says it has no reference here.
}
