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
    public static CommandResult Run(params string[] arguments)
    {
        ProcessStartInfo startInfo = BuildStartInfo(arguments);
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        startInfo.WorkingDirectory = RepositoryRoot();

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The command line tool could not be started.");

        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return new CommandResult(process.ExitCode, output, error);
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
