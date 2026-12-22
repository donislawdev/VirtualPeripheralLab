using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>The one place in this adapter that starts a program, and only one of the system's own.</summary>
[SupportedOSPlatform("windows")]
internal static class SystemTool
{
    /// <summary>How long a Windows tool may take before this run stops waiting for it.</summary>
    /// <remarks>
    /// 🔴 THE LIMIT EXISTS BECAUSE THE CALLER IS SOMETIMES THE CLEANUP PATH. Releasing a
    /// device logs a session out by running one of these tools, so a tool that hangs -
    /// and the initiator does hang when its service is in a bad state - used to hang the
    /// release, and a release that never finishes leaves the device attached. An
    /// unbounded wait inside cleanup is the one place where patience is the failure.
    ///
    /// Thirty seconds rather than a measured number, and saying so plainly is better
    /// than implying a measurement: it matches the attach timeout this adapter already
    /// uses, and every tool called here answers in well under a second when the machine
    /// is healthy. It bounds a failure, it does not pace a success.
    /// </remarks>
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Runs a Windows tool and returns its exit code and combined output.</summary>
    /// <remarks>
    /// Every argument passed through here is a constant or a value this tool itself
    /// generated - an address of our own loopback, an IQN we composed. NOTHING from a
    /// scenario file reaches a command line, which is what keeps the six input
    /// surfaces away from process creation.
    ///
    /// 🔴 BOTH STREAMS ARE READ AT ONCE AND THAT IS NOT TIDINESS. Reading one to the end
    /// and then the other deadlocks whenever the child fills the pipe buffer of the one
    /// not being read: it blocks writing, we block reading, and neither ever moves. The
    /// buffer is a few kilobytes, so one chatty driver warning on standard error is
    /// enough. Started before the wait, awaited after it, which is the shape that has no
    /// such window.
    ///
    /// A failure to start comes back as a RESULT rather than an exception, because every
    /// caller already handles a non-zero code and none of them handles being thrown
    /// through - least of all the cleanup path, where an exception would abandon the
    /// remaining steps.
    /// </remarks>
    public static (int ExitCode, string Output) Run(string fileName, params string[] arguments) =>
        Run(ToolTimeout, fileName, arguments);

    /// <summary>The same, with the limit named by the caller.</summary>
    /// <remarks>
    /// Exists for the tests: the limit is what K02 is about, and a test waiting thirty seconds
    /// for it would be a test nobody runs. Every caller in the product goes through the
    /// overload above.
    ///
    /// 🔴 THE LIMIT COVERS THE OUTPUT TOO, NOT ONLY THE EXIT - K02. A tool that leaves a child
    /// of its own holding our pipes has exited while its output has not ended, and reading
    /// that output to its end waited for the child, with no limit at all. Neither tool called
    /// here starts such a child, so this bounds a failure nobody has seen rather than one
    /// that happens - the same footing the limit itself stands on.
    /// </remarks>
    internal static (int ExitCode, string Output) Run(TimeSpan limit, string fileName, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        // 🔴 REFUSED RATHER THAN SEARCHED FOR - S04. The caller is elevated and the search
        // path a bare name goes through starts with the directories a planted file can sit
        // in, so a tool missing from the system directory is a tool this run does not start.
        if (ResolveSystemTool(fileName) is not { } fullPath)
        {
            return (-1, NotInSystemDirectoryMarker);
        }

        Stopwatch elapsed = Stopwatch.StartNew();

        var info = new ProcessStartInfo(fullPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        Process? process;
        try
        {
            process = Process.Start(info);
        }
        catch (Win32Exception exception)
        {
            // The tool is not there, or this account may not start it. Both are things
            // the caller reports. Neither is a reason to end the run from here.
            return (-1, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return (-1, exception.Message);
        }

        if (process is null)
        {
            return (-1, string.Empty);
        }

        using (process)
        {
            Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
            Task<string> standardError = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(limit))
            {
                // Killed with its children, because the tools called here start helpers
                // of their own and an orphan holding our pipes would keep the reads
                // below waiting for a process nobody is watching any more.
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It exited between the wait giving up and the kill. Nothing to do.
                }
                catch (Win32Exception)
                {
                    // Access to the process was refused. The run continues and reports
                    // the timeout, which is the fact the caller needs either way.
                }

                return (-1, TimedOutMarker);
            }

            // The output gets what is left of the same limit. Both reads end the moment the
            // tool exits in every normal case, so this waits for nothing then - and a pipe
            // still held open by a child the tool left behind is a tool this run stops
            // waiting for, exactly like one that never exited.
            TimeSpan left = limit - elapsed.Elapsed;
            if (!Task.WaitAll([standardOutput, standardError], left > TimeSpan.Zero ? left : TimeSpan.Zero))
            {
                return (-1, TimedOutMarker);
            }

            return (process.ExitCode, standardOutput.Result + standardError.Result);
        }
    }

    /// <summary>What the combined output says when this run stopped waiting for a tool.</summary>
    /// <remarks>
    /// A marker rather than a translated sentence, because this string is EVIDENCE that
    /// travels into the initiator transcript, not a message shown on its own. The tool's
    /// own wording for the failure comes from the message catalogue at the surface.
    /// </remarks>
    internal const string TimedOutMarker = "(timed out)";

    /// <summary>What the combined output says when a tool was not started because it is not where it belongs.</summary>
    /// <remarks>Evidence for the transcript, like the marker above.</remarks>
    internal const string NotInSystemDirectoryMarker = "(not in the system directory, not started)";

    /// <summary>The full path to a Windows tool, or null when it is not in the system directory.</summary>
    /// <remarks>
    /// 🔴 A BARE NAME IS RESOLVED THROUGH THE SEARCH PATH, AND THE WORKING DIRECTORY IS
    /// ON IT. That makes a file dropped next to a scenario a candidate for being run as
    /// sc.exe, which is a door this tool has no reason to leave open when the real
    /// location is known.
    ///
    /// 🔴 NO FALLBACK TO THE BARE NAME SINCE W16 (S04), and that reverses a choice this
    /// comment used to defend. The fallback was meant for a machine laying its system files
    /// out unusually, and it reopened the same door on exactly that machine, in a process
    /// with administrator rights. Every tool called here ships in the system directory of
    /// every supported Windows, so a missing one is reported as a failed call - which every
    /// caller already handles - rather than looked for somewhere a stranger can put it.
    /// </remarks>
    private static string? ResolveSystemTool(string fileName)
    {
        string directory = Environment.SystemDirectory;

        if (directory.Length == 0)
        {
            return null;
        }

        string full = Path.Combine(directory, fileName);
        return File.Exists(full) ? full : null;
    }
}
