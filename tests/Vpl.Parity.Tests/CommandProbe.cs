using System.Diagnostics;
using Vpl.Core;

namespace Vpl.Parity.Tests;

/// <summary>
/// Asks the built tool whether it RECOGNISES a command, without ever running one.
/// </summary>
/// <remarks>
/// This is deliberately not the command runner in the command line suite, and the
/// difference is the whole reason it exists. That one watches what a pipeline sees
/// from a real run. This one must never cause a run at all: once the device executor
/// exists, a guard that ran a scenario would create a device on every test pass, on
/// whatever machine happened to be running them.
///
/// So the question is put with a scenario path that cannot exist. There is nothing
/// for a command to act on, whatever the command turns out to do later.
///
/// Measured against the real binary on 2026-08-20, which is what makes this readable
/// at all rather than a guess:
///
///   run &lt;missing&gt;              exit 3, CONFIG    - recognised, then refused the file
///   device preview &lt;missing&gt;   exit 3, CONFIG    - recognised, then refused the file
///   frobnicate &lt;missing&gt;       exit 2, USAGE     - not recognised
///   device frobnicate &lt;missing&gt; exit 2, USAGE    - not recognised
///
/// USAGE against anything else is the signal, and it is a gap the tool already draws
/// for its own reasons rather than one invented for this guard.
/// </remarks>
internal static class CommandProbe
{
    /// <summary>
    /// A scenario path nothing can act on. Not a temporary file, because a temporary
    /// file is a thing that exists and a command could open it.
    /// </summary>
    private const string UnusableScenario = "vpl-parity-guard-no-such-scenario.yaml";

    /// <summary>
    /// Whether the tool knows this sequence of words as one of its commands.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The command reported success on a scenario that does not exist. This guard is
    /// built on the assumption that no command can do anything without its file, and
    /// that is the assumption failing rather than the command misbehaving - so it is
    /// raised loudly instead of being read as a recognised command.
    /// </exception>
    public static bool IsRecognised(string[] command)
    {
        int code = Run([.. command, UnusableScenario]);

        if (code == (int)ExitCode.Ok)
        {
            throw new InvalidOperationException(
                $"'{string.Join(' ', command)}' reported success on a scenario path that does not "
                + "exist. This guard never runs a command for real, and that rests on no command "
                + "being able to act without its file. Rework the probe before trusting it again.");
        }

        return code != (int)ExitCode.Usage;
    }

    /// <summary>
    /// The help text the built tool prints, read from the tool rather than described.
    /// </summary>
    /// <remarks>
    /// Asking for help creates nothing and runs nothing, so it is safe here for the
    /// same reason the recognition probe is: there is no scenario for it to act on.
    ///
    /// This exists so the registry can be compared against what a person actually sees
    /// when they type vpl --help. A command the registry claims and the help omits is
    /// a command nobody can find, which is a broken surface even though the dispatcher
    /// would answer it.
    /// </remarks>
    public static string Help() => Capture(["--help"]).Output;

    private static int Run(string[] arguments) => Capture(arguments).ExitCode;

    private static (int ExitCode, string Output) Capture(string[] arguments)
    {
        ProcessStartInfo startInfo = BuildStartInfo(arguments);
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        startInfo.WorkingDirectory = RepositoryRoot();

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The command line tool could not be started.");

        // Both channels are drained even when only one is wanted. A child filling a
        // pipe nobody reads would hang instead of exiting.
        string output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output);
    }

    private static ProcessStartInfo BuildStartInfo(string[] arguments)
    {
        string directory = AppContext.BaseDirectory;

        foreach (string candidate in new[] { "vpl.exe", "vpl" })
        {
            string path = Path.Combine(directory, candidate);
            if (File.Exists(path))
            {
                var native = new ProcessStartInfo(path);
                foreach (string argument in arguments)
                {
                    native.ArgumentList.Add(argument);
                }

                return native;
            }
        }

        string library = Path.Combine(directory, "vpl.dll");
        if (!File.Exists(library))
        {
            throw new FileNotFoundException(
                "The command line tool was not copied next to these tests.", library);
        }

        var hosted = new ProcessStartInfo("dotnet");
        hosted.ArgumentList.Add(library);
        foreach (string argument in arguments)
        {
            hosted.ArgumentList.Add(argument);
        }

        return hosted;
    }

    /// <summary>The directory holding the solution file.</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root could not be located.");
    }
}
