using System.Diagnostics;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// The program that ships does not run what the DOTNET_STARTUP_HOOKS variable names.
/// </summary>
/// <remarks>
/// Asked with a hook that does not exist. A runtime that honours hooks cannot start the program
/// then, so no planted assembly is needed. StartupHookGuards in the structure suite reads the
/// setting for both programs and says why it matters. This one asks the running program, which is
/// the only way to know that the runtime still honours the setting.
/// </remarks>
public sealed class StartupHookTests
{
    [Fact]
    public void AHookNamedInTheEnvironmentIsNotRun()
    {
        CommandResult result = WithAHook(CommandRunner.BuildStartInfo(["--help"]));

        Assert.True(result.ExitCode == 0, $"The program tried to run the hook and ended with {result.ExitCode}: {result.StandardError}");
        Assert.Contains("vpl", result.StandardOutput, StringComparison.Ordinal);
    }

    /// <summary>The same program with hooks switched back on fails, so the test above can.</summary>
    [Fact]
    public void WithHooksSwitchedOnTheSameQuestionFails()
    {
        string beside = AppContext.BaseDirectory;
        string shipped = File.ReadAllText(Path.Combine(beside, "vpl.runtimeconfig.json"));
        string switchedOn = shipped.Replace(
            "\"System.StartupHookProvider.IsSupported\": false", "\"System.StartupHookProvider.IsSupported\": true", StringComparison.Ordinal);
        Assert.NotEqual(shipped, switchedOn);

        string settings = Path.Combine(Path.GetTempPath(), "vpl-hooks-on-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(settings, switchedOn);
            var start = new ProcessStartInfo("dotnet");
            foreach (string argument in new[] { "exec", "--runtimeconfig", settings, "--depsfile", Path.Combine(beside, "vpl.deps.json"), Path.Combine(beside, "vpl.dll"), "--help" })
            {
                start.ArgumentList.Add(argument);
            }

            CommandResult result = WithAHook(start);

            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("planted-hook", result.StandardError, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(settings);
        }
    }

    private static CommandResult WithAHook(ProcessStartInfo start)
    {
        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(Path.GetTempPath(), "planted-hook-" + Guid.NewGuid().ToString("N") + ".dll");
        return CommandRunner.Capture(start);
    }
}
