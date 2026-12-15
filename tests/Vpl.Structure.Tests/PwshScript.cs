using System.Diagnostics;
using System.Text;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// A script of the repository run as its own process of PowerShell 7, the way the release
/// is run, with what it said on both channels.
/// </summary>
internal static class PwshScript
{
    internal static (int Code, string Said) Run(string script, TimeSpan limit, params string[] arguments)
    {
        string path = Path.Combine(ProjectGraph.RepositoryRoot(), script.Replace('/', Path.DirectorySeparatorChar));
        return Start(new[] { "-NoProfile", "-NonInteractive", "-File", path }.Concat(arguments), limit, script);
    }

    /// <summary>
    /// The folder of the pwsh.exe that runs these scripts.
    /// </summary>
    /// <remarks>
    /// The pwsh found on PATH can be an execution alias - on the owner's machine it is the one
    /// in WindowsApps - and an alias copies as nothing, so a check that needs the file asks
    /// pwsh where it lives.
    /// </remarks>
    internal static string Home()
    {
        (int code, string said) = Start(["-NoProfile", "-NonInteractive", "-Command", "$PSHOME"], TimeSpan.FromSeconds(30), "pwsh -Command $PSHOME");
        Assert.True(code == 0 && Directory.Exists(said.Trim()), $"pwsh did not name the folder it runs from (exit {code}):{Environment.NewLine}{said}");
        return said.Trim();
    }

    /// <summary>
    /// pwsh with these arguments as they are, ended after the limit, and named in the failure
    /// as <paramref name="what"/>.
    /// </summary>
    internal static (int Code, string Said) Start(IEnumerable<string> arguments, TimeSpan limit, string what)
    {
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Both channels are read as they arrive, so the limit below is the one that holds: a
        // read to the end would wait for pwsh to close its output, and a pwsh that hangs never
        // would. Each channel has its own builder, and the events of one channel come one after
        // another.
        var output = new StringBuilder();
        var error = new StringBuilder();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, line) => output.AppendLine(line.Data);
        process.ErrorDataReceived += (_, line) => error.AppendLine(line.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"{what} did not finish in {limit.TotalSeconds} s and was ended. It had said:{Environment.NewLine}{output}{error}");
        }

        // Without a limit once it has exited: this is what waits for the last line of both channels.
        process.WaitForExit();
        return (process.ExitCode, output.ToString() + error);
    }
}
