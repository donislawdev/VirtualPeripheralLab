using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The command line answers interruptions and failures, and every device a use case creates is
/// released on every way out - W11, ADR-57.
/// </summary>
/// <remarks>
/// 🔴 READ AS SOURCE TEXT, AND THAT IS A COMPROMISE RATHER THAN A PREFERENCE - the same one
/// UnattendedFailureTests records for the interface. The entry point's half lives in a signal
/// handler on a thread of the system's choosing, and reaching it from a test means a real
/// process and a real signal. The command line tests are a black box by decision (ADR-15) and
/// none of their paths creates anything.
///
/// SINCE A4a THE USE CASES LIVE IN Vpl.Application AND THEIR BEHAVIOUR IS TESTED THERE with
/// fakes - the release on every way out, the interruption in every phase (ScenarioRunTests,
/// DeviceProofRunTests). What stays here is the structure that behaviour rests on: the
/// entry point is wired, each use case that creates a device wraps its lifetime, and the
/// command line makes executors in exactly one place - so deleting one of them reddens here
/// first, including in a use case nobody has written a test for yet.
///
/// ⚠️ WHAT THIS DOES NOT SEE: whether the registered handlers do the right thing, whether
/// the `finally` is around the right lines, and whether the strings sit in live code rather
/// than a comment. Comments are stripped before searching, which closes the cheapest of those.
/// </remarks>
public sealed class InterruptionWiringTests
{
    private static readonly string[] EntryPoint = ["src", "Vpl.Cli", "Program.cs"];

    private static readonly string[] ApplicationSources = ["src", "Vpl.Application"];

    private static readonly string[] CommandLineSources = ["src", "Vpl.Cli"];

    private static readonly string[] InterfaceSources = ["src", "Vpl.Gui"];

    /// <summary>The run screen, the interface's composition of the run use case.</summary>
    private static readonly string[] RunScreen = ["src", "Vpl.Gui", "Views", "RunScenarioWindow.xaml.cs"];

    /// <summary>What the lifetime of a created device has to be wrapped in, once each.</summary>
    private static readonly string[] LifetimeWrapping =
    [
        "new SingleRelease(",
        "LastResort.Register(",
        "DeviceRelease.ReleaseIfStillHeld(held.Release, interruption, narrator);",
        "interruption.TryEnter(RunPhase.CreatingDevice)",
        "using IDisposable lifetime = handle.Lifetime;",
    ];

    /// <summary>How an executor is asked for - the only way to get one in this layer.</summary>
    private const string AsksForAnExecutor = "executors()";

    /// <summary>The one file that asks for an executor, and holds the wrapping.</summary>
    private const string Lifetime = "DeviceLifetime.cs";

    /// <summary>How a use case creates a device: through the lifetime, never by asking for an executor itself.</summary>
    /// <remarks>The making of the lifetime and not a call on it, because a call can be spelled without a name before it.</remarks>
    private const string GoesThroughTheLifetime = "new DeviceLifetime(";

    /// <summary>The use cases that create a device today, named rather than counted.</summary>
    private static readonly string[] UseCasesThatCreateADevice = ["ScenarioRun.cs", "DeviceProofRun.cs", "ManualSession.cs"];

    /// <summary>A source file with every line comment removed.</summary>
    private static string Code(string path)
    {
        // Line comments and documentation comments, so a sentence that NAMES a call cannot
        // stand in for the call. Block comments are not used in these files.
        return Regex.Replace(File.ReadAllText(path), @"^\s*//.*$", string.Empty, RegexOptions.Multiline, RegexLimit.Time);
    }

    private static string InTheRepository(string[] parts) =>
        System.IO.Path.Combine([ProjectGraph.RepositoryRoot(), .. parts]);

    private static string[] SourcesUnder(string[] parts) =>
        Directory.GetFiles(InTheRepository(parts), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !file.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();

    private static string[] ApplicationFilesContaining(string needle) =>
        SourcesUnder(ApplicationSources)
            .Where(file => Code(file).Contains(needle, StringComparison.Ordinal))
            .Select(file => System.IO.Path.GetFileName(file)!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    private static int Count(string code, string needle) =>
        Regex.Matches(code, Regex.Escape(needle), RegexOptions.None, RegexLimit.Time).Count;

    /// <summary>
    /// 🔴 THE FLOOR. A guard that read nothing finds nothing wrong.
    /// </summary>
    [Fact]
    public void TheGuardReadTheRealEntryPointAndTheRealUseCases()
    {
        string entry = Code(InTheRepository(EntryPoint));

        Assert.True(entry.Length > 3_000, $"Only {entry.Length} characters were read from the entry point.");
        Assert.Contains("private static int Main(", entry, StringComparison.Ordinal);

        // Named, not counted: another use case that creates a device has to be added here on
        // purpose, and one that disappears cannot be replaced by another without anybody noticing.
        Assert.Equal(
            UseCasesThatCreateADevice.OrderBy(name => name, StringComparer.Ordinal),
            ApplicationFilesContaining(GoesThroughTheLifetime));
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
            Count(Code(InTheRepository(EntryPoint)), signal) == 1,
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
        string code = Code(InTheRepository(EntryPoint));

        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", code, StringComparison.Ordinal);
        Assert.Contains("LastResort.Release()", code, StringComparison.Ordinal);
        Assert.Contains("return RunCommand(args);", code, StringComparison.Ordinal);
        Assert.Contains("return ReportUnexpectedFailure(failure);", code, StringComparison.Ordinal);
        Assert.Contains("Environment.Exit((int)ExitCode.Runtime);", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A device is created in one place, and that place holds it through one release, a registered
    /// last resort, a `finally` and a disposed executor.
    /// </summary>
    /// <remarks>
    /// Both halves are needed. The wrapping in one file says nothing about a use case that asks for an
    /// executor itself, and one file asking says nothing about what it wraps the device in.
    /// </remarks>
    [Fact]
    public void TheOnePlaceThatCreatesADeviceWrapsItsLifetime()
    {
        Assert.Equal([Lifetime], ApplicationFilesContaining(AsksForAnExecutor));

        string code = Code(InTheRepository([.. ApplicationSources, "Devices", Lifetime]));

        string[] offences = LifetimeWrapping
            .Where(wrapping => Count(code, wrapping) != 1)
            .Select(wrapping =>
                $"{Lifetime}: '{wrapping}' appears {Count(code, wrapping)} times and has to appear once. "
                + "Without it a device that an exception, Ctrl+C or a failure on another thread meets is "
                + "left attached.")
            .ToArray();

        Assert.True(offences.Length == 0, string.Join(Environment.NewLine, offences));
    }

    /// <summary>The command line makes a device executor in exactly one place.</summary>
    /// <remarks>
    /// The use cases decide WHEN an executor exists and the command line decides WHICH. One
    /// construction means a command that creates devices without going through the factory a
    /// use case is handed cannot appear without reddening this.
    /// </remarks>
    [Fact]
    public void TheCommandLineMakesExecutorsInOnePlace()
    {
        int constructions = SourcesUnder(CommandLineSources)
            .Sum(file => Count(Code(file), "new IscsiDeviceExecutor()"));

        Assert.Equal(1, constructions);
    }

    /// <summary>The interface makes a device executor in exactly one place, for both screens that create one.</summary>
    /// <remarks>
    /// The same reasoning as the command line's, on the other surface. The create screen holds
    /// its executor for the life of the window and the run screen hands the use case a
    /// factory, and both go through the one construction.
    /// </remarks>
    [Fact]
    public void TheInterfaceMakesExecutorsInOnePlace()
    {
        int constructions = SourcesUnder(InterfaceSources)
            .Sum(file => Count(Code(file), "new IscsiDeviceExecutor()"));

        Assert.Equal(1, constructions);
    }

    /// <summary>
    /// 🔴 The run screen gives every run its own interruption, stops it through that, and lets go
    /// of a held device when the window goes without a close it could cancel.
    /// </summary>
    /// <remarks>
    /// An interruption is sticky by design, so one shared between runs would end every run after
    /// the first one stopped. The release in OnClosed covers an application shutdown, which closes
    /// the window whatever the closing handler answered.
    /// </remarks>
    [Fact]
    public void TheRunScreenStopsAndReleasesThroughTheRun()
    {
        string code = Code(InTheRepository(RunScreen));

        Assert.Contains("new RunInterruption()", code, StringComparison.Ordinal);
        Assert.Contains(".Request(InterruptionSource.System)", code, StringComparison.Ordinal);
        Assert.Contains("LastResort.Release()", code, StringComparison.Ordinal);
        Assert.Contains("DeviceExecutors.Create", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 Both surfaces say what a request will do from inside the request, before the
    /// application is ended - OBS-111.
    /// </summary>
    /// <remarks>
    /// The core keeps the order (RunInterruptionTests), but only for a sentence handed to it. A
    /// surface that asks with no sentence and says its own once the request returns is back to
    /// the measured fault: the run's "the application was ended because the run was stopped"
    /// before "Stopping". The person's request on the run screen and every signal on the
    /// command line are the requests somebody reads. The run screen's request as the system,
    /// when the window is going anyway, has nobody to tell.
    /// </remarks>
    [Fact]
    public void EveryRequestSomebodyReadsAnnouncesThroughTheRequest()
    {
        string screen = Code(InTheRepository(RunScreen));
        string entry = Code(InTheRepository(EntryPoint));

        Assert.Matches(@"\.Request\(\s*InterruptionSource\.Person\s*,", screen);
        Assert.DoesNotMatch(@"\.Request\(\s*InterruptionSource\.Person\s*\)", screen);
        Assert.Matches(@"Interruption\.Request\(\s*source\s*,", entry);
        Assert.DoesNotMatch(@"Interruption\.Request\(\s*source\s*\)", entry);
    }

    /// <summary>The application is started with the interruption's token, so Ctrl+C can end it.</summary>
    [Fact]
    public void TheApplicationCanBeEndedByTheInterruption()
    {
        Assert.Contains(
            "StartAndWait(profile, interruption.StopRequested)",
            Code(InTheRepository(["src", "Vpl.Application", "Runs", "ApplicationStart.cs"])),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// An application that ended of the signal before our handler ran is not left described
    /// as having chosen its code - measured on the test machine with the console closed.
    /// </summary>
    [Fact]
    public void AnApplicationThatEndedAroundTheInterruptionIsSaidToHave()
    {
        string code = Code(InTheRepository(["src", "Vpl.Application", "Runs", "ScenarioRun.cs"]));

        Assert.Contains("interruption.RequestedDuring == RunPhase.HoldingDevice", code, StringComparison.Ordinal);
        Assert.Contains("RunMessageKeys.ApplicationEndedAroundInterruption", code, StringComparison.Ordinal);
    }
}
