using System.Diagnostics;

namespace Vpl.Cli.Tests;

/// <summary>
/// Runs the real command line tool as a separate process and captures what a
/// pipeline would see.
/// </summary>
/// <remarks>
/// A test that called into the code instead would miss the thinnest and most
/// dangerous piece of all: the line that turns a resolved exit code into the
/// process result. That line was measured unguarded - replacing it with a constant
/// zero left every unit test green while the tool started reporting success for a
/// run that proved nothing.
/// </remarks>
internal sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError);

internal static class CommandRunner
{
    /// <summary>
    /// Runs the tool, refusing a command line that could make a real device.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS REFUSAL EXISTS BECAUSE dotnet test ONCE MADE EIGHT REAL ISCSI DEVICES
    /// ON THE OWNER'S MACHINE. Nothing in the product was at fault: the tool creates a
    /// device exactly when a launch profile is supplied, which is ADR-33, and these
    /// tests supplied one. The discipline that kept the parity probe harmless was
    /// written in its header a month earlier and was not inherited here, because a
    /// habit written in prose is not a habit the next file has.
    ///
    /// So the condition is enforced rather than remembered, and it is enforced at the
    /// door rather than by reading the sources: a line carrying consent together with a
    /// profile that really exists is stopped BEFORE the process starts.
    ///
    /// ⚠️ WHAT THIS IS NOT. It is not a claim that the run would have made a device -
    /// the scenario may well describe one that cannot be built, which is exactly how
    /// the one deliberate caller stays safe. It is the cheapest condition that is
    /// certainly safe to refuse, and it is refused so that the deliberate caller has to
    /// say so by name.
    /// </remarks>
    public static CommandResult Run(params string[] arguments)
    {
        if (CouldReachTheMachine(arguments))
        {
            throw new InvalidOperationException(
                "This command line makes the tool create a real device: it carries "
                + "--allow-launch together with a launch profile that exists (ADR-33), or it "
                + "holds a device for a person (ADR-78). Tests must not do that on whatever machine happens "
                + "to be running them. If the scenario cannot produce a device and the "
                + "test asserts that it did not, call "
                + nameof(RunAcceptingThatADeviceCouldBeMade) + " instead and say why.");
        }

        return Start(arguments);
    }

    /// <summary>
    /// Runs the tool without that refusal, for the one case that needs the pair.
    /// </summary>
    /// <remarks>
    /// Named so that every use has to be read. The caller owes an assertion that the
    /// run stopped short of the machine - the scenario naming a device that cannot be
    /// created, and the exit code proving the run got no further.
    /// </remarks>
    public static CommandResult RunAcceptingThatADeviceCouldBeMade(params string[] arguments) =>
        Start(arguments);

    /// <summary>
    /// Whether this command line carries both halves of the device making pair.
    /// </summary>
    /// <remarks>
    /// The profile has to name a file that is really there. A profile flag followed by
    /// another flag, or by a path to nothing, is refused by the tool long before it
    /// reaches a device - and those cases are tested here in numbers, so treating them
    /// as dangerous would make the guard cry wolf until somebody turned it off.
    /// </remarks>
    internal static bool CouldReachTheMachine(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // The one command that makes a device without being given anything (ADR-78). With an option or with a file
        // that is not there it is refused before that, and those are the lines a test has a use for.
        if (arguments is ["device", "hold", .. string[] rest]
            && (rest.Length == 0 || rest.Any(NamesAFile)))
        {
            return true;
        }

        if (!arguments.Contains("--allow-launch", StringComparer.Ordinal))
        {
            return false;
        }

        for (int index = 0; index < arguments.Length - 1; index++)
        {
            if (!string.Equals(arguments[index], "--launch-profile", StringComparison.Ordinal))
            {
                continue;
            }

            string value = arguments[index + 1];
            if (value.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            if (NamesAFile(value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool NamesAFile(string word) =>
        File.Exists(word) || File.Exists(Path.Combine(RepositoryRoot(), word));

    /// <summary>
    /// How long a child may take before this harness calls it a hang rather than slow.
    /// </summary>
    /// <remarks>
    /// Generous on purpose, and it is NOT the timeout OBS-38 is about. That one is a
    /// promise to somebody else's pipeline about somebody else's program, and it needs a
    /// measurement nobody has taken. This one bounds a child THIS suite starts on the
    /// machine running the suite, so the only thing it decides is whether a broken build
    /// fails or hangs forever - and a suite that hangs reports nothing at all.
    /// </remarks>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static CommandResult Start(string[] arguments) =>
        Capture(BuildStartInfo(arguments));

    /// <summary>
    /// Starts a child, drains both its channels and waits for it, without deadlocking.
    /// </summary>
    /// <remarks>
    /// 🔴 BOTH READS ARE STARTED BEFORE EITHER IS WAITED ON, and that is the whole point
    /// of this method existing separately. Reading one stream to its end and then the
    /// other is the deadlock the external audit called S-01: the pipe buffer is a few
    /// kilobytes, so a child writing more than that to the channel being read SECOND
    /// blocks, never closes the first, and the caller waits for a stream that will never
    /// end. The product's own tool runner was repaired for exactly this in W1. This
    /// harness kept the broken shape, and the parity probe next door carried a comment
    /// saying it drained both channels to avoid a hang - which it did, in the order that
    /// causes one.
    ///
    /// ⚠️ THE PARAMETERLESS WAIT AFTER THE BOUNDED ONE IS NOT REDUNDANT. WaitForExit
    /// with a timeout returns when the process ends and says nothing about the redirected
    /// streams having been flushed. The overload without one is what waits for those.
    /// Dropping it truncates output at random and only under load, which is the worst
    /// possible way for a test suite to be wrong.
    /// </remarks>
    internal static CommandResult Capture(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);

        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        startInfo.WorkingDirectory = RepositoryRoot();

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The command line tool could not be started.");

        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit((int)Patience.TotalMilliseconds))
        {
            try
            {
                // With its children, because an orphan holding our pipes would keep the
                // reads below waiting for a process nobody is watching any more.
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It exited between the wait giving up and the kill. Nothing to do.
            }

            throw new TimeoutException(
                $"The tool did not finish within {Patience.TotalSeconds} seconds and was "
                + "killed. A test suite that waits forever reports nothing, so this is "
                + "raised rather than endured.");
        }

        process.WaitForExit();

        return new CommandResult(process.ExitCode, output.Result, error.Result);
    }

    internal static ProcessStartInfo BuildStartInfo(string[] arguments)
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

        // No native launcher was produced, which happens on platforms that do not
        // build one. The managed entry point is the same code either way.
        string library = Path.Combine(directory, "vpl.dll");
        if (!File.Exists(library))
        {
            throw new FileNotFoundException(
                "The command line tool was not copied next to its tests.", library);
        }

        var hosted = new ProcessStartInfo("dotnet");
        hosted.ArgumentList.Add(library);
        foreach (string argument in arguments)
        {
            hosted.ArgumentList.Add(argument);
        }

        return hosted;
    }

    /// <summary>
    /// The directory holding the solution file. Scenario paths in these tests are
    /// the ones a person types, so the process runs where a person would run it.
    /// </summary>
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
