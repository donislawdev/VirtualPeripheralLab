using Vpl.Adapters.Launch;
using Vpl.Core;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>
/// The live half of a launch: a real process really starts and really ends.
/// </summary>
/// <remarks>
/// 🔴 THE SHAPING TESTS NEXT DOOR PROVE THE SHAPE AND NOTHING ELSE. A request with every
/// field correct still proves nothing about whether the program runs, whether its exit
/// code arrives whole, or whether its output reaches the person - and this project has
/// already paid for treating a checked shape as a checked behaviour. So this suite starts
/// the system's own command processor, which is short lived and writes nothing.
///
/// Everything runs inside the test's own temporary directory. Nothing here touches a
/// device, and nothing here writes inside the project.
/// </remarks>
public sealed class ProcessLauncherTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-launcher-" + Guid.NewGuid().ToString("N"));

    private readonly StringWriter relayed = new();

    public ProcessLauncherTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        this.relayed.Dispose();

        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    /// <summary>The system's command processor, found rather than assumed.</summary>
    private static string CommandProcessor() =>
        Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";

    private LaunchOutcome Run(params string[] arguments) =>
        new ProcessLauncher(this.relayed).StartAndWait(
            new LaunchProfile { Executable = CommandProcessor(), Arguments = arguments });

    /// <summary>
    /// 🔴 The application's exit code arrives whole and is not the tool's own.
    /// </summary>
    /// <remarks>
    /// Seven is chosen because it is not 0 and not 1: a launcher that reported "it
    /// worked" or "it failed" would pass a test written against either of those, and the
    /// number an application ends with is evidence a verdict rule will be asked to judge.
    /// </remarks>
    [Fact]
    public void TheCodeTheApplicationEndedWithIsReportedExactly()
    {
        LaunchOutcome outcome = this.Run("/c", "exit", "7");

        Assert.True(outcome.Started);
        Assert.Equal(7, outcome.ApplicationExitCode);
    }

    /// <summary>An application that ends cleanly is still an application that ran.</summary>
    [Fact]
    public void AnApplicationEndingWithZeroIsReportedAsHavingRun()
    {
        LaunchOutcome outcome = this.Run("/c", "exit", "0");

        Assert.True(outcome.Started);
        Assert.Equal(0, outcome.ApplicationExitCode);
    }

    /// <summary>
    /// 🔴 A program that is not there is REPORTED, never thrown out of the port.
    /// </summary>
    /// <remarks>
    /// An exception escaping here would end the run with a stack trace and, worse, would
    /// skip everything the caller does afterwards - which by then includes releasing a
    /// device. The system's own sentence travels alongside ours because "cannot find the
    /// file" and "access is denied" are two different repairs.
    /// </remarks>
    [Fact]
    public void AProgramThatIsNotThereIsReportedRatherThanThrown()
    {
        LaunchOutcome outcome = new ProcessLauncher(this.relayed).StartAndWait(
            new LaunchProfile
            {
                Executable = Path.Combine(this.directory, "there-is-no-such-program.exe"),
            });

        Assert.False(outcome.Started);
        Assert.Null(outcome.ApplicationExitCode);
        Assert.Equal(ExitCode.Data, outcome.FailureExitCode);
        Assert.Equal(LaunchMessageKeys.CouldNotStart, outcome.MessageKey);

        Assert.True(
            outcome.Detail.Length > 0,
            "The system said why and the launcher dropped it, leaving 'could not start' "
            + "as the whole of what a person is told.");
    }

    /// <summary>A working directory that does not exist is reported the same way.</summary>
    [Fact]
    public void AWorkingDirectoryThatIsNotThereIsReportedRatherThanThrown()
    {
        LaunchOutcome outcome = new ProcessLauncher(this.relayed).StartAndWait(
            new LaunchProfile
            {
                Executable = CommandProcessor(),
                Arguments = ["/c", "exit", "0"],
                WorkingDirectory = Path.Combine(this.directory, "no-such-directory"),
            });

        Assert.False(outcome.Started);
        Assert.Null(outcome.ApplicationExitCode);
    }

    /// <summary>What the application printed reaches the writer it was given.</summary>
    /// <remarks>
    /// Both channels, because an application that only complains on its error channel is
    /// the interesting case - it is the one whose words a person needs when a fault has
    /// just been injected underneath it.
    /// </remarks>
    [Fact]
    public void WhatTheApplicationPrintedIsRelayedToTheWriterItWasGiven()
    {
        LaunchOutcome outcome = this.Run("/c", "echo out-channel& echo err-channel 1>&2");

        Assert.True(outcome.Started);

        string seen = this.relayed.ToString();
        Assert.Contains("out-channel", seen, StringComparison.Ordinal);
        Assert.Contains("err-channel", seen, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The end to end proof that an argument is never split on its spaces.
    /// </summary>
    /// <remarks>
    /// The shaping test asserts the argument list is built one item at a time. This one
    /// asserts the same thing survives the operating system boundary, which is the half
    /// no unit test can reach: a script that is handed exactly one argument answers 7,
    /// and a script that is handed "a" and "b" separately answers 9.
    ///
    /// Written as a script because Windows cannot start a batch file directly and this is
    /// the shortest program that can report what it was given.
    /// </remarks>
    [Fact]
    public void AnArgumentContainingASpaceArrivesAsOneArgument()
    {
        string script = Path.Combine(this.directory, "probe.cmd");
        File.WriteAllText(
            script,
            "@echo off\r\nif \"%~1\"==\"a b\" exit /b 7\r\nexit /b 9\r\n");

        LaunchOutcome outcome = this.Run("/c", script, "a b");

        Assert.True(outcome.Started);
        Assert.Equal(7, outcome.ApplicationExitCode);
    }
}
