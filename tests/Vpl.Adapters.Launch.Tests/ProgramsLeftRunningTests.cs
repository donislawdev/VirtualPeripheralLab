using System.Diagnostics;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>
/// What a launch does about programs the application started and did not wait for - ADR-72, ADR-57.
/// </summary>
/// <remarks>
/// Ping stands for such a program: it is on every Windows, it lives as long as it is told to, and it
/// prints a line a second. Every one started here is ended here, by the id the launch reported or by
/// the stop under test, and lives a minute at most if a test fails in between.
/// </remarks>
public sealed class ProgramsLeftRunningTests : IDisposable
{
    /// <summary>Far less than the minute ping lives, far more than any machine needs.</summary>
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(30);

    /// <summary>For the tests that ask what is left, not how long the launch waited to find out.</summary>
    private static readonly TimeSpan SettlingSoon = TimeSpan.FromMilliseconds(500);

    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-left-running-" + Guid.NewGuid().ToString("N"));

    private readonly SeenOutput output = new();
    private readonly List<int> leftRunning = [];

    public ProgramsLeftRunningTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        foreach (int id in this.leftRunning)
        {
            End(id);
        }

        this.output.Dispose();

        // The folder is the working directory of what ran here, and Windows keeps it until the last
        // of those programs is gone, a moment after it was told to end.
        bool gone = SpinWait.SpinUntil(this.FolderIsGone, TimeSpan.FromSeconds(5));
        Assert.True(gone, "Something this test started still holds " + this.directory);
    }

    private bool FolderIsGone()
    {
        try
        {
            if (Directory.Exists(this.directory))
            {
                Directory.Delete(this.directory, recursive: true);
            }

            return true;
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 🔴 OBS-133: a program left in the background does not keep the run, and is named.
    /// </summary>
    /// <remarks>
    /// The time limit is the assertion: ping holds the application's output for a minute, and a launch
    /// that waits for the output to close waits exactly as long with the device attached.
    /// </remarks>
    [Fact]
    public async Task AProgramLeftRunningDoesNotKeepTheRunAndIsNamed()
    {
        LaunchOutcome outcome = await this.Launch(
            "start /b ping -n 60 127.0.0.1 & echo last words& exit 3", ApplicationTreeJob.Create, settling: null);

        Assert.False(outcome.WasInterrupted);
        Assert.Equal(3, outcome.ApplicationExitCode);
        Assert.True(outcome.OutputStillHeld);
        ProgramLeftRunning left = Assert.Single(outcome.LeftRunning);
        Assert.Equal("ping", left.Name, ignoreCase: true);
        Assert.True(IsRunning(left.ProcessId), "The launch reported a program that was not running.");
        Assert.Contains("last words", this.output.Text, StringComparison.Ordinal);
    }

    /// <summary>What such a program prints afterwards goes nowhere, and the program lives on.</summary>
    /// <remarks>
    /// The channel is still read, because closing it would make the program's next line fail. Two and
    /// a half seconds are two or three lines of ping.
    /// </remarks>
    [Fact]
    public async Task WhatItPrintsAfterTheRunIsDroppedAndDoesNotEndIt()
    {
        LaunchOutcome outcome = await this.Launch("start /b ping -n 60 127.0.0.1 & echo last words");
        string until = this.output.Text;

        await Task.Delay(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);

        Assert.Equal(until, this.output.Text);
        Assert.True(IsRunning(Assert.Single(outcome.LeftRunning).ProcessId));
    }

    /// <summary>A program that prints without a pause does not keep the run either.</summary>
    /// <remarks>
    /// Its channel is never empty, so waiting for the pipe to run dry would never end. The
    /// application ends only once that program has printed something, because on a busy machine it
    /// may not have started yet when the settling time is over (seen 2026-12-22).
    /// </remarks>
    [Fact]
    public async Task AProgramThatPrintsWithoutAPauseDoesNotKeepTheRun()
    {
        await File.WriteAllLinesAsync(
            Path.Combine(this.directory, "flood.cmd"),
            ["@echo ~~~", "@type nul > flowing", "@for /l %%i in (0,0,1) do @echo " + new string('~', 200)],
            TestContext.Current.CancellationToken);
        await File.WriteAllLinesAsync(
            Path.Combine(this.directory, "wait.cmd"),
            [":again", "@if not exist flowing ping -n 2 127.0.0.1 >nul", "@if not exist flowing goto again"],
            TestContext.Current.CancellationToken);

        LaunchOutcome outcome = await this.Launch(@"start /b cmd /c .\flood.cmd & .\wait.cmd & echo last words");

        Assert.True(outcome.OutputStillHeld);
        Assert.Equal("cmd", Assert.Single(outcome.LeftRunning).Name, ignoreCase: true);
        Assert.Contains("last words", this.output.Text, StringComparison.Ordinal);
        Assert.Contains("~~~", this.output.Text, StringComparison.Ordinal);
    }

    /// <summary>A program that took none of the application's channels is named all the same.</summary>
    /// <remarks>
    /// Started the way the shell starts programs, which hands on no channel. A command processor hands
    /// its own on even when it sends the program's output elsewhere.
    /// </remarks>
    [Fact]
    public async Task AProgramThatHoldsNoChannelIsNamedToo()
    {
        LaunchOutcome outcome = await this.Launch("powershell -NoProfile -Command Start-Process ping -ArgumentList '-n','60','127.0.0.1' -WindowStyle Hidden");

        Assert.False(outcome.OutputStillHeld);
        Assert.Equal("ping", Assert.Single(outcome.LeftRunning).Name, ignoreCase: true);
    }

    /// <summary>Without a job nobody can say what is running, but the run still ends and says that much.</summary>
    [Fact]
    public async Task WithoutAJobTheRunStillEndsAndKnowsSomethingIsRunning()
    {
        LaunchOutcome outcome = await this.Launch(
            "start /b ping -n 5 127.0.0.1",
            () => ApplicationTreeJob.Refused("The job was refused (simulated)."),
            SettlingSoon);

        Assert.True(outcome.OutputStillHeld);
        Assert.Empty(outcome.LeftRunning);
    }

    /// <summary>An application that leaves nothing behind reports nothing.</summary>
    /// <remarks>
    /// The program it starts here ends within the settling time, which is what a helper finishing its
    /// work looks like. The time given for it is long, so a slow machine does not change the answer.
    /// </remarks>
    [Fact]
    public async Task AProgramThatEndsSoonAfterTheApplicationIsNotLeftRunning()
    {
        LaunchOutcome outcome = await this.Launch(
            "start /b ping -n 2 127.0.0.1", ApplicationTreeJob.Create, TimeSpan.FromMinutes(1));

        Assert.False(outcome.OutputStillHeld);
        Assert.Empty(outcome.LeftRunning);
    }

    /// <summary>The end that is reported is the application's own, not the moment the waiting stopped.</summary>
    [Fact]
    public async Task TheReportedEndIsTheApplicationsOwn()
    {
        TimeSpan settling = TimeSpan.FromSeconds(1);

        LaunchOutcome outcome = await this.Launch(
            "start /b ping -n 60 127.0.0.1", ApplicationTreeJob.Create, settling);

        TimeSpan since = Stopwatch.GetElapsedTime(outcome.Process!.EndedAt.Ticks);
        Assert.True(since >= settling, $"The end was read {since} before now, so after the wait.");
    }

    /// <summary>
    /// 🔴 A stop also ends a process the application started through a program that has already
    /// ended - OBS-113, ADR-57.
    /// </summary>
    /// <remarks>
    /// The application is a command processor that starts a second one, and that one starts ping and
    /// ends. Ping is then nobody's child any more, so a stop that walks the tree from the top never
    /// finds it. Measured 2026-12-01 with tools/sondy/s2-sierota.
    ///
    /// Whether ping still runs is read from the file it writes: while it does, nobody can open it alone.
    /// The first assertion is the canary - without a running ping this test proves nothing.
    /// </remarks>
    [Fact]
    public async Task AStopAlsoEndsWhatWasStartedThroughAProgramThatHasEnded()
    {
        string held = Path.Combine(this.directory, "orphan.txt");
        using var stop = new CancellationTokenSource();

        Task<LaunchOutcome> running = this.Start(
            "start /b cmd /c start /b ping -n 60 127.0.0.1 > orphan.txt & echo started& ping -n 60 127.0.0.1 >nul",
            ApplicationTreeJob.Create, settling: null, stop.Token);
        await this.output.WaitFor("started");
        await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken);
        Assert.Throws<IOException>(() => OpenAlone(held));

        await stop.CancelAsync();
        LaunchOutcome outcome = await running.WaitAsync(LongEnough, TestContext.Current.CancellationToken);

        Assert.True(outcome.WasInterrupted);
        Assert.Empty(outcome.TreeNotEnded);
        await Released(held);
    }

    /// <summary>A stop asked for after the application ended still ends what it left running.</summary>
    [Fact]
    public async Task AStopAskedForWhileTheRestSettlesEndsIt()
    {
        string held = Path.Combine(this.directory, "left.txt");
        using var stop = new CancellationTokenSource();

        Task<LaunchOutcome> running = this.Start(
            "start /b ping -n 60 127.0.0.1 > left.txt & echo started",
            ApplicationTreeJob.Create, settling: TimeSpan.FromMinutes(5), stop.Token);
        await this.output.WaitFor("started");
        await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken);
        Assert.False(running.IsCompleted, "The launch did not wait for the rest to settle.");
        Assert.Throws<IOException>(() => OpenAlone(held));

        await stop.CancelAsync();
        LaunchOutcome outcome = await running.WaitAsync(LongEnough, TestContext.Current.CancellationToken);

        Assert.True(outcome.WasInterrupted);
        Assert.Empty(outcome.LeftRunning);
        await Released(held);
    }

    private Task<LaunchOutcome> Launch(string command) =>
        this.Launch(command, ApplicationTreeJob.Create, SettlingSoon);

    private async Task<LaunchOutcome> Launch(string command, Func<ApplicationTreeJob> job, TimeSpan? settling)
    {
        Task<LaunchOutcome> running = this.Start(command, job, settling, CancellationToken.None);
        LaunchOutcome outcome = await running.WaitAsync(LongEnough, TestContext.Current.CancellationToken);
        this.leftRunning.AddRange(outcome.LeftRunning.Select(program => program.ProcessId));
        return outcome;
    }

    private Task<LaunchOutcome> Start(
        string command, Func<ApplicationTreeJob> job, TimeSpan? settling, CancellationToken stop) =>
        Task.Run(
            () => new ProcessLauncher(this.output, job, settling).StartAndWait(
                new LaunchProfile
                {
                    Executable = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                    Arguments = ["/c", command],
                    WorkingDirectory = this.directory,
                },
                stop),
            TestContext.Current.CancellationToken);

    /// <summary>Waits until nobody holds the file, which a process just ended may take a moment for.</summary>
    private static async Task Released(string path)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                OpenAlone(path);
                return;
            }
            catch (IOException) when (waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }
    }

    /// <summary>Throws while anybody else has the file open.</summary>
    private static void OpenAlone(string path)
    {
        using var alone = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    private static bool IsRunning(int id)
    {
        try
        {
            using Process found = Process.GetProcessById(id);
            return !found.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void End(int id)
    {
        try
        {
            using Process left = Process.GetProcessById(id);
            left.Kill(entireProcessTree: true);
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
        {
            // It has ended by itself.
        }
    }

    /// <summary>Keeps what the application printed and lets a test wait for a word in it.</summary>
    private sealed class SeenOutput : TextWriter
    {
        private readonly Lock guard = new();
        private readonly System.Text.StringBuilder seen = new();

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public string Text
        {
            get
            {
                lock (this.guard)
                {
                    return this.seen.ToString();
                }
            }
        }

        public override void WriteLine(string? value)
        {
            lock (this.guard)
            {
                this.seen.Append(value).Append('\n');
            }
        }

        public async Task WaitFor(string word)
        {
            var waited = Stopwatch.StartNew();
            while (!this.Text.Contains(word, StringComparison.Ordinal))
            {
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), "The application never printed: " + word);
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }
    }
}
