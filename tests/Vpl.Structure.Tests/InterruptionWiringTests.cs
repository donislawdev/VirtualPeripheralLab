using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The command line answers interruptions and failures, and every device it creates is
/// released on every way out - W11, ADR-57.
/// </summary>
/// <remarks>
/// 🔴 READ AS SOURCE TEXT, AND THAT IS A COMPROMISE RATHER THAN A PREFERENCE - the same one
/// UnattendedFailureTests records for the interface. The behaviour lives in a signal handler
/// on a thread of the system's choosing and in a `finally` around a real device, and
/// reaching it from a test means creating one (ADR-33), which this project paid for once
/// with eight devices on the owner's machine. The command line tests are a black box by
/// decision (ADR-15) and none of their paths creates anything.
///
/// So the proof of the BEHAVIOUR is the live run on the test machine - forced exception,
/// Ctrl+C while the application works, Ctrl+C at the consent question, a failure on another
/// thread, the console closed - and these guards pin the structural facts that run rests
/// on, so that deleting one of them reddens here first. The decisions themselves are tested
/// in the core: RunInterruptionTests, SingleReleaseTests, ExitCodePrecedenceTests.
///
/// ⚠️ WHAT THIS DOES NOT SEE: whether the registered handlers do the right thing, whether
/// the `finally` is around the right lines, and whether the strings sit in live code rather
/// than a comment. Comments are stripped before searching, which closes the cheapest of those.
/// </remarks>
public sealed class InterruptionWiringTests
{
    private static readonly string[] CommandLineSource = ["src", "Vpl.Cli", "Program.cs"];

    /// <summary>The program's source with every line comment removed.</summary>
    private static string Code()
    {
        string text = File.ReadAllText(Path.Combine([ProjectGraph.RepositoryRoot(), .. CommandLineSource]));

        // Line comments and documentation comments, so a sentence that NAMES a call cannot
        // stand in for the call. Block comments are not used in this file.
        return Regex.Replace(text, @"^\s*//.*$", string.Empty, RegexOptions.Multiline);
    }

    private static int Count(string code, string needle) =>
        Regex.Matches(code, Regex.Escape(needle)).Count;

    /// <summary>
    /// 🔴 THE FLOOR. A guard that read nothing finds nothing wrong.
    /// </summary>
    [Fact]
    public void TheGuardReadTheRealEntryPoint()
    {
        string code = Code();

        Assert.True(code.Length > 10_000, $"Only {code.Length} characters were read from the command line source.");
        Assert.Contains("private static int Main(", code, StringComparison.Ordinal);
    }

    /// <summary>All four signals are answered: two from a person, two from the system.</summary>
    [Theory]
    [InlineData("PosixSignal.SIGINT")]
    [InlineData("PosixSignal.SIGQUIT")]
    [InlineData("PosixSignal.SIGHUP")]
    [InlineData("PosixSignal.SIGTERM")]
    public void EverySignalTheRunCanReceiveHasAHandler(string signal)
    {
        Assert.True(
            Count(Code(), signal) == 1,
            $"{signal} is not registered exactly once, so that signal ends the process the "
            + "way it did before W11: at once, with the device attached.");
    }

    /// <summary>
    /// 🔴 A failure nobody catches has somewhere to arrive, on this thread and on others,
    /// and it reaches the release rather than only a message.
    /// </summary>
    [Fact]
    public void AFailureOnAnyThreadReachesTheReleaseAndEndsWithOne()
    {
        string code = Code();

        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", code, StringComparison.Ordinal);
        Assert.Contains("LastResort.Release()", code, StringComparison.Ordinal);
        Assert.Contains("return RunCommand(args);", code, StringComparison.Ordinal);
        Assert.Contains("return ReportUnexpectedFailure(failure);", code, StringComparison.Ordinal);
        Assert.Contains("Environment.Exit((int)ExitCode.Runtime);", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 Both commands that create a device hold it through one release, a registered last
    /// resort and a `finally`.
    /// </summary>
    /// <remarks>
    /// Counted rather than merely present, because there are two such commands and the
    /// failure this guards is the second one being added - or kept - without the wrapping.
    /// A third command creating devices should redden this and be wrapped the same way.
    /// </remarks>
    [Theory]
    [InlineData("new SingleRelease(")]
    [InlineData("LastResort.Register(")]
    [InlineData("ReleaseIfStillHeld(release);")]
    [InlineData("Interruption.TryEnter(RunPhase.CreatingDevice)")]
    [InlineData("new IscsiDeviceExecutor()")]
    public void EachCommandThatCreatesADeviceWrapsItsLifetime(string wrapping)
    {
        Assert.True(
            Count(Code(), wrapping) == 2,
            $"'{wrapping}' appears {Count(Code(), wrapping)} times and there are two commands "
            + "that create a device. One of them holds a device that an exception, Ctrl+C or a "
            + "failure on another thread would leave attached.");
    }

    /// <summary>The application is started with the interruption's token, so Ctrl+C can end it.</summary>
    [Fact]
    public void TheApplicationCanBeEndedByTheInterruption()
    {
        Assert.Contains(
            "StartAndWait(profile, Interruption.StopRequested)", Code(), StringComparison.Ordinal);
    }

    /// <summary>
    /// An application that ended of the signal before our handler ran is not left described
    /// as having chosen its code - measured on the test machine with the console closed.
    /// </summary>
    [Fact]
    public void AnApplicationThatEndedAroundTheInterruptionIsSaidToHave()
    {
        string code = Code();

        Assert.Contains("Interruption.RequestedDuring == RunPhase.HoldingDevice", code, StringComparison.Ordinal);
        Assert.Contains("RunMessageKeys.ApplicationEndedAroundInterruption", code, StringComparison.Ordinal);
    }
}
