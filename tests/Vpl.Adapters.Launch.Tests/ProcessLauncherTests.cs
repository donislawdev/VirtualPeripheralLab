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
            new LaunchProfile { Executable = CommandProcessor(), Arguments = arguments },
            CancellationToken.None);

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
        Assert.False(outcome.WasInterrupted);
        Assert.Empty(outcome.OutputNotRelayed);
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
            },
            CancellationToken.None);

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
            },
            CancellationToken.None);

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

    /// <summary>
    /// 🔴 Cancelling ends the application AND what it started - ADR-57.
    /// </summary>
    /// <remarks>
    /// The application here is a command processor that starts a second program and waits
    /// on it for about a minute. That second program inherits the error channel, and the
    /// launcher's wait is the one that also waits for the channels to close - so if only
    /// the command processor were ended, the wait would go on for the whole minute. The
    /// time limit below is what tells the two apart, which makes it the assertion rather
    /// than a convenience: a launcher that ended only the top of the tree fails here.
    /// </remarks>
    [Fact]
    public async Task CancellingEndsTheApplicationAndEverythingItStarted()
    {
        using var output = new StringWriter();
        TextWriter shared = TextWriter.Synchronized(output);
        using var stop = new CancellationTokenSource();

        var launcher = new ProcessLauncher(shared);
        Task<LaunchOutcome> running = Task.Run(
            () => launcher.StartAndWait(
                new LaunchProfile
                {
                    Executable = CommandProcessor(),
                    Arguments = ["/c", "echo started& ping -n 60 127.0.0.1 >nul"],
                },
                stop.Token),
            TestContext.Current.CancellationToken);

        // Cancelled only once the application has visibly started, so the test is about
        // ending a running tree rather than refusing to start one.
        //
        // ⚠️ READ FROM THE INNER WRITER, UNDER THE WRAPPER'S OWN LOCK. The synchronized
        // wrapper does not forward ToString - it answers with its type name, which never
        // contains "started" - and it serialises its writes by locking itself.
        string Seen()
        {
            lock (shared)
            {
                return output.ToString();
            }
        }

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!Seen().Contains("started", StringComparison.Ordinal))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "The application never said it started.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await stop.CancelAsync();

        Task first = await Task.WhenAny(
            running, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.True(
            first == running,
            "The launch was still waiting 20 s after the stop, so part of the application's "
            + "tree was left running and holding its channels.");

        LaunchOutcome outcome = await running;
        Assert.True(outcome.WasInterrupted);
        Assert.True(outcome.Started);
        Assert.Equal(RunMessageKeys.ApplicationEndedByInterruption, outcome.MessageKey);
    }

    /// <summary>
    /// 🔴 Cancelling also ends a process the application started through a program that has
    /// already ended - OBS-113, ADR-57.
    /// </summary>
    /// <remarks>
    /// The application is a command processor that starts a second one and ends at once,
    /// and the second starts ping and ends too. Ping is then an orphan: its parent is gone,
    /// so it is nobody's child any more and a stop that walks the tree from the top never
    /// finds it. It still holds the application's output, which it inherited, so the wait
    /// for that output lasts as long as ping does. Measured 2026-12-01 with
    /// tools/sondy/s2-sierota: 17.5 s and 18.3 s after the stop for an orphan living 20 s,
    /// against 0.05 s with the tree held in a job object.
    ///
    /// The first assertion is the canary. The application's own command processor ends a
    /// moment after it says "started", so a launch still waiting well after that is waiting
    /// for the orphan and nothing else - if it is not, this test no longer sets up the case
    /// it is about and says so rather than passing.
    /// </remarks>
    [Fact]
    public async Task CancellingAlsoEndsWhatTheApplicationStartedThroughAProgramThatHasEnded()
    {
        using var output = new StringWriter();
        TextWriter shared = TextWriter.Synchronized(output);
        using var stop = new CancellationTokenSource();

        var launcher = new ProcessLauncher(shared);
        Task<LaunchOutcome> running = Task.Run(
            () => launcher.StartAndWait(
                new LaunchProfile
                {
                    Executable = CommandProcessor(),
                    Arguments = ["/c", "start /b cmd /c start /b ping -n 60 127.0.0.1 >nul & echo started"],
                },
                stop.Token),
            TestContext.Current.CancellationToken);

        string Seen()
        {
            lock (shared)
            {
                return output.ToString();
            }
        }

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!Seen().Contains("started", StringComparison.Ordinal))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "The application never said it started.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken);
        Assert.False(
            running.IsCompleted,
            "The launch had already returned before the stop, so nothing the application started "
            + "was holding its output - this test no longer sets up the orphan it is about.");

        await stop.CancelAsync();

        Task first = await Task.WhenAny(
            running, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.True(
            first == running,
            "The launch was still waiting 20 s after the stop: a process the application started "
            + "through a program that had already ended was left running and holding its output.");

        LaunchOutcome outcome = await running;
        Assert.True(outcome.WasInterrupted);
        Assert.Empty(outcome.TreeNotEnded);
    }

    /// <summary>A stop asked for before the start means nothing is started at all.</summary>
    [Fact]
    public void AStopAskedBeforeTheStartStartsNothing()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        LaunchOutcome outcome = new ProcessLauncher(this.relayed).StartAndWait(
            new LaunchProfile { Executable = CommandProcessor(), Arguments = ["/c", "echo ran"] },
            stop.Token);

        Assert.True(outcome.WasInterrupted);
        Assert.False(outcome.Started);
        Assert.Null(outcome.ApplicationExitCode);
        Assert.Equal(RunMessageKeys.ApplicationNotStartedByInterruption, outcome.MessageKey);
        Assert.DoesNotContain("ran", this.relayed.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 R05: a writer that fails stops the relay and is reported, never thrown.
    /// </summary>
    /// <remarks>
    /// Relaying runs on a reader thread. An exception escaping there would end this test
    /// process outright - which is exactly what it would do to a run holding a device. The
    /// application still runs to its own end and its code still arrives.
    /// </remarks>
    [Fact]
    public void AWriterThatFailsStopsTheRelayAndIsReportedRatherThanThrown()
    {
        using var failing = new WriterThatFails();

        LaunchOutcome outcome = new ProcessLauncher(failing).StartAndWait(
            new LaunchProfile
            {
                Executable = CommandProcessor(),
                Arguments = ["/c", "echo one& echo two& exit 7"],
            },
            CancellationToken.None);

        Assert.True(outcome.Started);
        Assert.Equal(7, outcome.ApplicationExitCode);
        Assert.Contains(WriterThatFails.Reason, outcome.OutputNotRelayed, StringComparison.Ordinal);
    }

    /// <summary>
    /// Without a job a stop still ends the application and its children, and says what it may have missed.
    /// </summary>
    /// <remarks>
    /// Windows can refuse a job and cannot be asked to, so the refusal is handed in. The time limit is
    /// the assertion, as above: ping holds the error channel for a minute unless it is ended.
    /// </remarks>
    [Fact]
    public async Task WithoutAJobTheTreeIsWalkedAndTheRunSaysSo()
    {
        const string reason = "The job was refused (simulated).";
        using var output = new StringWriter();
        TextWriter shared = TextWriter.Synchronized(output);
        using var stop = new CancellationTokenSource();

        var launcher = new ProcessLauncher(shared, () => ApplicationTreeJob.Refused(reason));
        Task<LaunchOutcome> running = Task.Run(
            () => launcher.StartAndWait(
                new LaunchProfile
                {
                    Executable = CommandProcessor(),
                    Arguments = ["/c", "echo started& ping -n 60 127.0.0.1 >nul"],
                },
                stop.Token),
            TestContext.Current.CancellationToken);

        string Seen()
        {
            lock (shared)
            {
                return output.ToString();
            }
        }

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!Seen().Contains("started", StringComparison.Ordinal))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "The application never said it started.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await stop.CancelAsync();
        Task first = await Task.WhenAny(
            running, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.True(first == running, "The launch was still waiting 20 s after the stop, so the tree was not walked.");
        LaunchOutcome outcome = await running;
        Assert.True(outcome.WasInterrupted);
        Assert.Contains(reason, outcome.TreeNotEnded, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 The application receives its own three channels and none of our other handles.
    /// </summary>
    /// <remarks>
    /// A handle it received by accident stays open for as long as the application or anything it
    /// started lives. The file here is opened so that nobody else may open it, closed by us while the
    /// application is still running, and opened again - which only works when nobody else has it.
    /// </remarks>
    [Fact]
    public async Task TheApplicationInheritsNothingButItsOwnChannels()
    {
        string path = Path.Combine(this.directory, "ours.bin");
        using var stop = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<LaunchOutcome> running;

        await using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Inheritable))
        {
            Assert.Throws<IOException>(() => OpenAndClose(path));

            running = Task.Run(
                () => new ProcessLauncher(new WriterThatSignals(started)).StartAndWait(
                    new LaunchProfile
                    {
                        Executable = CommandProcessor(),
                        Arguments = ["/c", "echo started& ping -n 60 127.0.0.1 >nul"],
                    },
                    stop.Token),
                TestContext.Current.CancellationToken);

            await started.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        }

        Assert.False(running.IsCompleted, "The application had already ended, so nothing could have been holding the file.");
        OpenAndClose(path);

        await stop.CancelAsync();
        Assert.True((await running).WasInterrupted);
    }

    /// <summary>Letters outside ASCII survive the application's code page.</summary>
    /// <remarks>
    /// The letter is one every Western and Central European console code page has, at a place the
    /// Windows code pages give to something else - so reading with the wrong one shows here.
    /// </remarks>
    [Fact]
    public void ALetterOutsideAsciiArrivesAsItWasPrinted()
    {
        string letter = ((char)0x00E9).ToString();

        LaunchOutcome outcome = this.Run("/c", "echo caf" + letter);

        Assert.True(outcome.Started);
        Assert.Contains("caf" + letter, this.relayed.ToString(), StringComparison.Ordinal);
    }

    /// <summary>An argument Windows would cut short starts nothing, and the reason is given.</summary>
    [Fact]
    public void AnArgumentWindowsWouldCutShortStartsNothing()
    {
        LaunchOutcome outcome = this.Run("/c", "echo ran\0 and more");

        Assert.False(outcome.Started);
        Assert.Equal(LaunchMessageKeys.CouldNotStart, outcome.MessageKey);
        Assert.Contains("null character", outcome.Detail, StringComparison.Ordinal);
        Assert.Empty(this.relayed.ToString());
    }

    /// <summary>Throws while anybody still holds the file.</summary>
    private static void OpenAndClose(string path)
    {
        using FileStream opened = File.OpenRead(path);
    }

    /// <summary>Says when the application printed its first line.</summary>
    private sealed class WriterThatSignals(TaskCompletionSource printed) : TextWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void WriteLine(string? value) => printed.TrySetResult();
    }

    /// <summary>A diagnostic channel that refuses every line, like a full disk under a redirect.</summary>
    private sealed class WriterThatFails : TextWriter
    {
        public const string Reason = "There is not enough space on the disk (simulated).";

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void Write(char value) => throw new IOException(Reason);

        public override void WriteLine(string? value) => throw new IOException(Reason);
    }
}
