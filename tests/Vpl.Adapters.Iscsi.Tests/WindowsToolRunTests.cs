using System.Runtime.Versioning;
using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Running a Windows tool without hanging on it and without being thrown through.
/// </summary>
/// <remarks>
/// 🔴 THESE RUN A REAL CHILD PROCESS ON PURPOSE. The defect they guard cannot be
/// expressed any other way: reading one redirected stream to its end and then the other
/// deadlocks only when a real pipe buffer really fills, and no test double has a pipe
/// buffer. A unit test around a seam here would assert that the code calls what it
/// calls, which is the shape of test this project has already measured to survive the
/// mutation that matters.
///
/// ⚠️ NOTHING HERE CREATES A DEVICE, TOUCHES STORAGE OR NEEDS ADMINISTRATOR RIGHTS.
/// The child is cmd.exe printing text. These are safe on the owner's machine, which is
/// the bar every test in this repository has to clear.
///
/// The platform attribute is on the class rather than suppressed, because that is what
/// it means: WindowsStorage is Windows only and so is anything calling it.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsToolRunTests
{
    /// <summary>
    /// How long a correct implementation may take before the test calls it a hang.
    /// </summary>
    /// <remarks>
    /// Generous by design. It is not a performance budget - the correct code answers in
    /// well under a second - it is the line between "slow" and "never", and only the
    /// second one is being tested.
    /// </remarks>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>
    /// 🔴 THE DEADLOCK TEST. A child that fills the error pipe must not stop the caller.
    /// </summary>
    /// <remarks>
    /// The pipe buffer is a few kilobytes, so this writes far more than that to standard
    /// error and nothing to standard output. That is the exact shape that hangs when the
    /// streams are read one after the other: the child blocks writing, the caller blocks
    /// reading the stream that will never close, and neither ever moves.
    ///
    /// 🔴 THE ASSERTION IS ON THE CALL RETURNING, NOT ON A FLAG. Run is invoked on
    /// another thread so that the broken version produces a RED TEST rather than a test
    /// run that never finishes - a hang reports nothing, and a suite that hangs is worse
    /// than one that fails.
    /// </remarks>
    [Fact]
    public async Task AToolThatFillsTheErrorPipeDoesNotHangTheCaller()
    {
        Task<(int ExitCode, string Output)> call = Task.Run(
            () => WindowsStorage.Run("cmd.exe", "/c", ErrorFloodCommand));

        Task finished = await Task.WhenAny(
            call,
            Task.Delay(Patience, TestContext.Current.CancellationToken));

        Assert.True(
            ReferenceEquals(finished, call),
            "Run did not come back. The output streams are being read one after the other, "
            + "so a child filling the pipe that is not being read blocks forever.");

        // Awaited only after the race proved it finished, so this never blocks either.
        (int exitCode, string output) = await call;

        Assert.Equal(0, exitCode);
        Assert.True(
            output.Length > PipeBufferBytes,
            $"Expected more than {PipeBufferBytes} characters back so that the pipe really "
            + $"filled, and got {output.Length}. The test proves nothing below that size.");
    }

    /// <summary>
    /// Standard output and standard error both come back, and neither is lost.
    /// </summary>
    /// <remarks>
    /// The repair reads both streams at once, and a repair that dropped one would still
    /// pass the deadlock test above. This is the half of the contract that test does not
    /// cover.
    /// </remarks>
    [Fact]
    public void BothStreamsComeBackInTheCombinedOutput()
    {
        (int exitCode, string output) = WindowsStorage.Run(
            "cmd.exe", "/c", "echo VPL_ON_OUTPUT & echo VPL_ON_ERROR 1>&2");

        Assert.Equal(0, exitCode);
        Assert.Contains("VPL_ON_OUTPUT", output, StringComparison.Ordinal);
        Assert.Contains("VPL_ON_ERROR", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A TOOL THAT IS NOT THERE COMES BACK AS A RESULT, NEVER AS AN EXCEPTION.
    /// </summary>
    /// <remarks>
    /// This is the one that matters for cleanup. Releasing a device runs these tools, so
    /// an exception thrown from here abandoned the remaining teardown steps and left the
    /// device attached. Every caller already handles a non-zero code.
    /// </remarks>
    [Fact]
    public void AToolThatDoesNotExistIsAFailedResultRatherThanAThrow()
    {
        (int exitCode, string output) = WindowsStorage.Run("vpl-no-such-tool-exists.exe");

        Assert.Equal(-1, exitCode);
        Assert.NotEqual(string.Empty, output);
    }

    /// <summary>
    /// A file that IS in the system directory and cannot be started comes back as a result too.
    /// </summary>
    /// <remarks>
    /// Since S04 a missing tool never reaches the start, so the test above no longer proves
    /// that a failed start is caught. This one does: the hosts file is where every Windows
    /// keeps it and is not a program, so starting it fails inside the system call.
    /// </remarks>
    [Fact]
    public void AFileInTheSystemDirectoryThatCannotStartIsAFailedResultRatherThanAThrow()
    {
        (int exitCode, string output) = WindowsStorage.Run(Path.Combine("drivers", "etc", "hosts"));

        Assert.Equal(-1, exitCode);
        Assert.NotEqual(string.Empty, output);
        Assert.NotEqual(WindowsStorage.NotInSystemDirectoryMarker, output);
    }

    /// <summary>
    /// 🔴 S04: A TOOL MISSING FROM THE SYSTEM DIRECTORY IS NOT STARTED FROM ANYWHERE ELSE.
    /// </summary>
    /// <remarks>
    /// A bare name is searched for in the program's own directory and the current one before
    /// the system's, and the process asking is elevated. So a program planted next to this
    /// test under a tool's name must come back unstarted - the copy of cmd.exe used here
    /// would print its marker if it ran.
    ///
    /// The copy lives in the test's own output directory for the length of the test and no
    /// longer. It is a copy of a system program and does nothing but echo.
    /// </remarks>
    [Fact]
    public void AToolMissingFromTheSystemDirectoryIsNotStartedFromAnywhereElse()
    {
        const string PlantedName = "vpl-planted-tool.exe";
        string planted = Path.Combine(AppContext.BaseDirectory, PlantedName);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), planted, overwrite: true);

        try
        {
            (int exitCode, string output) = WindowsStorage.Run(PlantedName, "/c", "echo VPL_PLANTED_TOOL_RAN");

            Assert.DoesNotContain("VPL_PLANTED_TOOL_RAN", output, StringComparison.Ordinal);
            Assert.Equal(-1, exitCode);
            Assert.Equal(WindowsStorage.NotInSystemDirectoryMarker, output);
        }
        finally
        {
            File.Delete(planted);
        }
    }

    /// <summary>
    /// 🔴 K02: A TOOL WHOSE CHILD KEEPS THE PIPE OPEN DOES NOT HOLD THE CALLER PAST THE LIMIT.
    /// </summary>
    /// <remarks>
    /// cmd.exe exits at once and leaves ping running with our pipes inherited, so the output
    /// stays open for half a minute after the tool is gone. Waiting for it to end used to have
    /// no limit at all. The call runs on another thread for the reason the deadlock test gives:
    /// a broken version must produce a red test, not a run that never finishes.
    /// </remarks>
    [Fact]
    public async Task AToolWhoseChildKeepsThePipeOpenDoesNotHoldTheCallerPastTheLimit()
    {
        TimeSpan limit = TimeSpan.FromSeconds(2);
        TimeSpan patience = TimeSpan.FromSeconds(10);

        Task<(int ExitCode, string Output)> call = Task.Run(
            () => WindowsStorage.Run(limit, "cmd.exe", "/c", "start /b ping -n 31 127.0.0.1"));

        Task finished = await Task.WhenAny(
            call,
            Task.Delay(patience, TestContext.Current.CancellationToken));

        Assert.True(
            ReferenceEquals(finished, call),
            "Run did not come back within " + patience.TotalSeconds + " s although its limit was "
            + limit.TotalSeconds + " s. The output is being read to its end without the limit, "
            + "so a child holding the pipe holds the caller.");

        (int exitCode, string output) = await call;

        Assert.Equal(-1, exitCode);
        Assert.Equal(WindowsStorage.TimedOutMarker, output);
    }

    /// <summary>The exit code of the child is reported rather than flattened.</summary>
    /// <remarks>
    /// The negative control for the test above: -1 has to mean "could not run it" and
    /// nothing else, so a tool that ran and failed must report its own code.
    /// </remarks>
    [Fact]
    public void AToolThatRanAndFailedReportsItsOwnCode()
    {
        (int exitCode, _) = WindowsStorage.Run("cmd.exe", "/c", "exit 3");

        Assert.Equal(3, exitCode);
    }

    /// <summary>Roughly the size of a pipe buffer, used as the floor for the flood.</summary>
    private const int PipeBufferBytes = 8192;

    /// <summary>
    /// A command line that writes well past the pipe buffer to standard error only.
    /// </summary>
    /// <remarks>
    /// Passed as ONE argument after /c, which is how cmd.exe expects its command. The
    /// text carries no quotes of its own, so nothing here depends on how quotes survive
    /// the two different sets of escaping rules between this process and cmd.
    /// </remarks>
    private const string ErrorFloodCommand =
        "for /L %i in (1,1,600) do @echo "
        + "0123456789012345678901234567890123456789 1>&2";
}
