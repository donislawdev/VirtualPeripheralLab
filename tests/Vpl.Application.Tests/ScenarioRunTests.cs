using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>
/// The scenario run with a device, driven by fakes - the path that until A4a nothing could
/// reach without creating a real device (ADR-33).
/// </summary>
/// <remarks>
/// 🔴 THESE PIN TODAY'S BEHAVIOUR, they do not propose new behaviour. A4a moved the run out of
/// the command line without changing it (byte comparisons of the command line before and after),
/// so what these assert is what the run did
/// on 9e0ea80 - read from the code it was moved from, and now held where a fake can reach it.
///
/// What a fake cannot show: the real executor, the real launcher and a real Windows. Those stay
/// with the preset on the test machine.
/// </remarks>
[Collection(UseCaseCollection.Name)]
public sealed class ScenarioRunTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();
    private readonly SteppingClock clock = new();

    public ScenarioRunTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    private ScenarioRun Run(
        ScriptedLauncher? launcher = null,
        bool somebodyIsThere = false,
        bool answersYes = false,
        IRunLock? runLock = null,
        ScriptedMonitor? monitor = null) =>
        new(
            narrator,
            interruption,
            executor.Factory(),
            launcher ?? ScriptedLauncher.EndingWith(log, 0),
            new ScriptedConsentPrompt(log, somebodyIsThere, answersYes),
            clock,
            runLock ?? new ScriptedRunLock(log),
            monitor ?? new ScriptedMonitor(log));

    private RequestedLaunch Launch(bool consentGivenInAdvance = true, ScenarioLoadResult? profile = null) =>
        new(new FixedProfileSource(log, profile ?? FixedProfileSource.Valid()), consentGivenInAdvance);

    [Fact]
    public void WithoutAProfileNothingIsCreatedAndAReportIsStillOwed()
    {
        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, launch: null);

        Assert.False(log.Saw("factory:executor"), "A run without a profile asked for an executor.");
        Assert.NotNull(result.Report);
        Assert.False(result.Report.Launch.Requested);
        Assert.False(result.Report.Hold.Created);
        Assert.Equal(ApplicationMessageKeys.ScenarioAccepted, narrator.Lines[0].Key);
    }

    [Fact]
    public void AProfileNobodyCanApproveIsRefusedBeforeAnyDeviceExists()
    {
        RunResult result = Run(somebodyIsThere: false).Execute(
            Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch(consentGivenInAdvance: false));

        Assert.Equal(ExitCode.LaunchRefused, result.Code);
        Assert.Equal(LaunchStep.StoppedAt(ExitCode.LaunchRefused), result.Report!.Launch);
        Assert.True(narrator.Said(ApplicationMessageKeys.LaunchRefusedNobodyToAsk));
        Assert.False(log.Saw("factory:executor"), "A refused launch cost a device.");

        // Shown before it is refused: the person reading the refusal sees what was refused.
        log.RequireInOrder("profile:load", "prompt:show", "say:" + ApplicationMessageKeys.LaunchRefusedNobodyToAsk);
    }

    [Fact]
    public void APersonWhoSaysNoStartsNothing()
    {
        RunResult result = Run(somebodyIsThere: true, answersYes: false).Execute(
            Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch(consentGivenInAdvance: false));

        Assert.Equal(ExitCode.LaunchRefused, result.Code);
        log.RequireInOrder("prompt:show", "prompt:ask", "say:" + ApplicationMessageKeys.LaunchDeclined);
        Assert.False(log.Saw("factory:executor"));
    }

    [Fact]
    public void AProfileThatCannotBeReadIsRefusedWithoutShowingAnything()
    {
        RunResult result = Run().Execute(
            Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch(profile: ScenarioLoadResult.NotFound()));

        Assert.Equal(ExitCode.Config, result.Code);
        Assert.Equal("C:\\profiles\\app.yaml", narrator.The(ApplicationMessageKeys.LaunchProfileNotUsable).Arguments[0]);
        Assert.False(log.Saw("prompt:show"), "A command was shown from a profile that could not be read.");
        Assert.False(log.Saw("factory:executor"));
    }

    /// <summary>
    /// ADR-64: the folder comes from the launch profile and reaches the executor with the device,
    /// and the report carries what the executor read back.
    /// </summary>
    [Fact]
    public void TheProfilesMountFolderReachesTheExecutorAndTheReport()
    {
        ScenarioLoadResult profile = ScenarioLoadResult.Loaded(new DocumentMap(
        [
            new DocumentField("executable", new DocumentScalar("C:\\Tools\\app.exe")),
            new DocumentField("mountPath", new DocumentScalar("C:\\Tests\\AppData")),
        ]));

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch(profile: profile));

        Assert.Equal("C:\\Tests\\AppData", executor.CreatedWith?.MountPath);
        Assert.Equal("C:\\Tests\\AppData", result.Report!.Hold.MountPath);
    }

    /// <summary>Without a folder in the profile, nothing is mounted anywhere but on the letter the scenario asks for.</summary>
    [Fact]
    public void WithoutAMountFolderTheExecutorIsAskedForNone()
    {
        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.NotNull(executor.CreatedWith);
        Assert.Null(executor.CreatedWith!.MountPath);
        Assert.Null(result.Report!.Hold.MountPath);
    }

    /// <summary>
    /// A folder that is not a full path to a folder on a lettered drive is refused with the profile,
    /// before the command is shown and before any device exists - threat model 5a for the share.
    /// </summary>
    [Theory]
    [InlineData("Tests\\AppData")]
    [InlineData("\\\\server\\share\\AppData")]
    [InlineData("C:\\")]
    public void AMountFolderThatIsNotALocalFolderIsRefusedBeforeAnything(string folder)
    {
        ScenarioLoadResult profile = ScenarioLoadResult.Loaded(new DocumentMap(
        [
            new DocumentField("executable", new DocumentScalar("C:\\Tools\\app.exe")),
            new DocumentField("mountPath", new DocumentScalar(folder)),
        ]));

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch(profile: profile));

        Assert.Equal(ExitCode.Config, result.Code);
        Assert.True(narrator.Said(ApplicationMessageKeys.LaunchProfileMountPathNotAFolder));
        Assert.False(log.Saw("prompt:show"), "A command was shown with a folder that was going to be refused.");
        Assert.False(log.Saw("factory:executor"));
    }
    [Fact]
    public void MissingPropertiesAreRefusedBeforeAnyExecutorIsAskedFor()
    {
        RunResult result = Run().Execute(
            Scenarios.WriteErrorAtStart(Scenarios.DeviceWithoutSize()), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Data, result.Code);
        Assert.True(narrator.Said(DeviceRefusalKeys.PropertiesMissingForCreation));
        Assert.False(log.Saw("factory:executor"));

        // 🔴 PAST THE CONSENT GATE AND SHORT OF THE MACHINE, deliberately: the command line tests
        // prove the gate opened by stopping here on whatever machine runs them
        // (LaunchProfileSurfaceTests). Moving this refusal before consent leaves them nothing to
        // stand on, and moving it after the lock is taken leaves the lock held for nothing.
        log.RequireInOrder("prompt:show", "say:" + DeviceRefusalKeys.PropertiesMissingForCreation);
        Assert.False(log.Saw("runLock:take"), "The lock was taken for a device that could not be built.");
        Assert.Equal(LaunchStep.StoppedAt(ExitCode.Data), result.Report!.Launch);
    }

    /// <summary>
    /// A scenario with no device section is named before the machine and the person are asked,
    /// even while another run holds a device - a machine busy for now must not hide what a rerun
    /// would meet later (OBS-118).
    /// </summary>
    [Fact]
    public void AScenarioWithoutADeviceIsNamedBeforeTheMachineOrThePersonIsAsked()
    {
        var noDevice = new DocumentMap([new DocumentField("timeline", DocumentSequence.Of())]);

        RunResult result = Run(runLock: new ScriptedRunLock(log, RunLockAnswer.HeldByAnotherRun))
            .Execute(noDevice, Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Config, result.Code);
        Assert.True(narrator.Said(ApplicationMessageKeys.DeviceSectionMissing));
        Assert.False(narrator.Said(ApplicationMessageKeys.RunLockHeldByAnotherRun));
        Assert.False(log.Saw("runLock:ask"), "The machine was asked about before the files were settled.");
        Assert.False(log.Saw("prompt:show"), "A command was shown for a scenario with no device.");
    }

    /// <summary>
    /// 🔴 THE WHOLE SHAPE OF `vpl run`: the device lives exactly as long as the application.
    /// </summary>
    [Fact]
    public void TheDeviceLivesExactlyAsLongAsTheApplication()
    {
        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        log.RequireInOrder(
            "factory:executor",
            "executor:create",
            "executor:write",
            "executor:arm",
            "say:" + ApplicationMessageKeys.DeviceHeldForApplication,
            "app:start",
            "app:end",
            "executor:close",
            "executor:release",
            "say:" + ApplicationMessageKeys.DeviceReleasedAfterApplication,
            "executor:dispose");

        // OBS-82: the sentence of `vpl device create` says this tool does not keep a device
        // attached, and a run has just held one for the whole of the application.
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceCreatedAndReleased));

        RunReport report = result.Report!;
        Assert.True(report.Hold.Created);
        Assert.True(report.Hold.Released);
        Assert.Equal('T', report.Hold.DriveLetter);
        Assert.Equal(FakeExecutor.Device.Value, report.Hold.DeviceId);
        Assert.Equal(LaunchStep.Ran(0), report.Launch);
    }

    /// <summary>
    /// A device a program saving files cannot find is named before it exists - the owner's
    /// applications "coped" with every scenario because they were saving somewhere else.
    /// </summary>
    [Theory]
    [InlineData(null, ApplicationMessageKeys.DeviceWithoutVolume)]
    [InlineData("RAW", ApplicationMessageKeys.DeviceWithoutVolume)]
    [InlineData("exFAT", ApplicationMessageKeys.DeviceWithoutPath)]
    public void ADeviceNoProgramSavingFilesCanFindIsNamedBeforeItExists(string? fileSystem, string expected)
    {
        executor.AssignedDriveLetter = null;

        RunResult result = Run().Execute(
            Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: fileSystem)), Scenarios.Meta, Launch());

        // Said, not refused: a program writing to the disk directly is a real target.
        Assert.True(result.Report!.Launch.Performed);
        log.RequireInOrder("say:" + expected, "executor:create", "app:start");

        // Named once, before: nothing about where the device stands once it is held.
        Assert.DoesNotContain(narrator.Lines, line => line.Key is ApplicationMessageKeys.DeviceFoundAtLetter
            or ApplicationMessageKeys.DeviceFoundInFolder or ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder
            or ApplicationMessageKeys.DeviceFoundNowhere);
    }

    /// <summary>A device a program can find says nothing before it exists - the control for the theory above.</summary>
    [Fact]
    public void ADeviceWithALetterIsNotWarnedAbout()
    {
        Run().Execute(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT", driveLetter: "auto")), Scenarios.Meta, Launch());

        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceWithoutVolume));
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceWithoutPath));
    }

    /// <summary>
    /// The letter the application is pointed at, said while the device is held and before the
    /// application starts - read from the partition, not echoed from the scenario's "auto".
    /// </summary>
    [Fact]
    public void TheHeldDeviceSaysWhichLetterItWasGivenBeforeTheApplicationStarts()
    {
        executor.AssignedDriveLetter = 'K';

        Run().Execute(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT", driveLetter: "auto")), Scenarios.Meta, Launch());

        log.RequireInOrder(
            "say:" + ApplicationMessageKeys.DeviceHeldForApplication,
            "say:" + ApplicationMessageKeys.DeviceFoundAtLetter,
            "app:start");
        Assert.Equal('K', narrator.The(ApplicationMessageKeys.DeviceFoundAtLetter).Arguments[0]);
    }

    /// <summary>
    /// A folder from the profile, alone and beside a letter, handed to the narrator as the profile
    /// has it. Making it safe to show is the part of whoever writes the sentence out.
    /// </summary>
    [Theory]
    [InlineData('K', ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder)]
    [InlineData(null, ApplicationMessageKeys.DeviceFoundInFolder)]
    public void TheHeldDeviceSaysWhichFolderItStandsIn(char? letter, string expected)
    {
        executor.AssignedDriveLetter = letter;
        const string folder = "C:\\Tests\\App Data";
        ScenarioLoadResult profile = ScenarioLoadResult.Loaded(new DocumentMap(
        [
            new DocumentField("executable", new DocumentScalar("C:\\Tools\\app.exe")),
            new DocumentField("mountPath", new DocumentScalar(folder)),
        ]));

        Run().Execute(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT")), Scenarios.Meta, Launch(profile: profile));

        log.RequireInOrder("say:" + ApplicationMessageKeys.DeviceHeldForApplication, "say:" + expected, "app:start");

        NarratorLine said = narrator.The(expected);
        Assert.Equal(folder, said.Arguments[^1]);

        // A volume with a folder is found by it: nothing was owed before creation.
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceWithoutPath));
    }

    /// <summary>A letter asked for that the partition does not carry is a surprise, and is said.</summary>
    [Fact]
    public void ALetterAskedForAndNotThereIsSaid()
    {
        executor.AssignedDriveLetter = null;

        Run().Execute(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT", driveLetter: "auto")), Scenarios.Meta, Launch());

        log.RequireInOrder("say:" + ApplicationMessageKeys.DeviceFoundNowhere, "app:start");
    }

    /// <summary>
    /// 🔴 W14 (ADR-59): the evidence closes after the application, every step is judged on its own
    /// period, and only a step whose own counters show the fault counts as injected. Until A4a only
    /// the preset on the test machine could show this wiring, and a run that counted a step as
    /// injected because it was armed would have passed every test.
    /// </summary>
    [Theory]
    [InlineData(3L, 1, ExitCode.NotEvaluable)]
    [InlineData(0L, 0, ExitCode.FaultNotInjected)]
    public void AStepCountsAsInjectedOnlyWhenItsOwnCountersShowTheFault(long refused, int injected, ExitCode expected)
    {
        executor.CountersAtClose = new FaultCounters(
            ServedOperations: 10, RefusedOperations: refused, AlteredBytes: 0, DelayedOperations: 0,
            UnflushedBytes: 0, FlushedBytes: 0, FlushRequests: 0, FrequencyCandidates: 0, FrequencyStrikes: 0);

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        RunReport report = result.Report!;
        Assert.Equal(injected, report.Outcome.FaultsInjected);
        Assert.Equal(injected == 1, Assert.Single(report.Steps).TookEffect);
        Assert.Equal(expected, result.Code);
        log.RequireInOrder("app:end", "executor:close", "executor:release");
    }

    /// <summary>
    /// 🔴 ADR-66: "nothing reached the device" is asked of the application's period. The canary is
    /// the formatting - 313 operations before the application, the number measured on the test
    /// machine (OBS-117) - which must not count, and which kept this sentence from ever being said
    /// while it was asked of the whole run.
    /// </summary>
    [Fact]
    public void NothingReachingTheDeviceWhileTheApplicationRanIsSaidThoughFormattingUsedIt()
    {
        executor.CountersNow = Counters(served: 313);
        executor.MediumBytesNow = 54784;
        executor.CountersAtClose = Counters(served: 313);
        executor.MediumBytesAtClose = 54784;

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        log.RequireInOrder(
            "say:" + ApplicationMessageKeys.DeviceReleasedAfterApplication,
            "say:" + ApplicationMessageKeys.DeviceNeverUsedByApplication);
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceUsedWhileApplicationRan));

        ApplicationPeriod period = Assert.NotNull(result.Report!.Hold.ApplicationPeriod);
        Assert.True(period.DeviceUntouched);
        Assert.Equal(0, period.MediumBytesWritten);

        // The whole run's number stays the whole run's.
        Assert.Equal(313, result.Report.Hold.ServedOperations);
    }

    /// <summary>
    /// What reached the device while the application ran is said in numbers, and a refusal is a
    /// use: an application whose every write a fault turned away served nothing and was there.
    /// </summary>
    [Theory]
    [InlineData(7L, 0L, 11776L)]
    [InlineData(0L, 5L, 0L)]
    public void WhatReachedTheDeviceWhileTheApplicationRanIsSaidInNumbers(long served, long refused, long bytes)
    {
        executor.CountersNow = Counters(served: 313);
        executor.MediumBytesNow = 54784;
        executor.CountersAtClose = Counters(served: 313 + served, refused: refused);
        executor.MediumBytesAtClose = 54784 + bytes;

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceNeverUsedByApplication));
        NarratorLine said = narrator.The(ApplicationMessageKeys.DeviceUsedWhileApplicationRan);
        Assert.Equal(
            [Invariant(served), Invariant(refused), Invariant(bytes)],
            said.Arguments.Select(argument => argument?.ToString()));

        ApplicationPeriod period = Assert.NotNull(result.Report!.Hold.ApplicationPeriod);
        Assert.Equal(served, period.Counters.ServedOperations);
        Assert.Equal(refused, period.Counters.RefusedOperations);
        Assert.Equal(bytes, period.MediumBytesWritten);
    }

    /// <summary>
    /// 🔴 Architecture 5e: the monitor starts once the layout made the volume and before any fault is
    /// armed, and listens until the device is gone. Its evidence is the hold's, and the instants it
    /// was told are the report's own. It is let get ready before the device is created, so that the
    /// seconds the creation takes are the ones it uses.
    /// </summary>
    [Fact]
    public void TheMonitorWatchesFromTheLayoutToTheReleaseAndItsEvidenceGoesIntoTheReport()
    {
        MonitorEvidence seen = ScriptedMonitor.Complete();
        var monitor = new ScriptedMonitor(log, seen);

        RunResult result = Run(monitor: monitor).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        log.RequireInOrder(
            "monitor:prepare", "executor:create", "executor:write", "monitor:start", "executor:arm", "app:start", "app:end",
            "executor:close", "executor:release", "monitor:stop", "monitor:dispose");

        DeviceHold hold = result.Report!.Hold;
        Assert.Same(seen, hold.Files.Monitor);
        Assert.Equal(new IoMonitorTarget(executor.VolumeDeviceName, Environment.ProcessId), monitor.Target);
        Assert.Equal(
            new MonitorConclusion(result.Report.Launch.Process, hold.EvidenceClosedAt!.Value, hold.ReleasedAt!.Value),
            monitor.Conclusion);

        NarratorLine said = narrator.The(ApplicationMessageKeys.MonitorApplicationOnDevice);
        Assert.Equal(["4096", "1", "512", "0"], said.Arguments.Select(argument => argument?.ToString()));
        log.RequireInOrder(
            "say:" + ApplicationMessageKeys.DeviceReleasedAfterApplication,
            "say:" + ApplicationMessageKeys.MonitorApplicationOnDevice);
    }

    /// <summary>A monitor that saw less says so with its reasons and the system's words, before its numbers.</summary>
    [Fact]
    public void AMonitorThatSawLessSaysWhyBeforeItsNumbers()
    {
        var monitor = new ScriptedMonitor(log, ScriptedMonitor.Short(
            MonitorCoverage.Incomplete, "Events not read: Kernel-File 16 version 2.",
            MonitorCoverageReason.EventsLost, MonitorCoverageReason.UnknownEventLayout) with
        {
            OnDevice = new ApplicationOnDevice(10, 0, 1, 0, 1),
        });

        Run(monitor: monitor).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal("eventsLost, unknownEventLayout", narrator.The(ApplicationMessageKeys.MonitorIncomplete).Arguments[0]);
        log.RequireInOrder(
            "say:" + ApplicationMessageKeys.MonitorIncomplete,
            "said:Events not read: Kernel-File 16 version 2.",
            "say:" + ApplicationMessageKeys.MonitorApplicationOnDevice);
    }

    /// <summary>
    /// 🔴 A monitor that did not start never stops the run, and nothing is said about the application's
    /// files, because nothing was seen of them.
    /// </summary>
    [Fact]
    public void AMonitorThatDidNotStartLeavesTheRunAsItWasAndSaysSo()
    {
        RunResult watched = Run(monitor: new ScriptedMonitor(log, ScriptedMonitor.Short(
            MonitorCoverage.NotStarted, "Access is denied.", MonitorCoverageReason.AccessDenied)))
            .Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal("accessDenied", narrator.The(ApplicationMessageKeys.MonitorNotStarted).Arguments[0]);
        Assert.True(log.Saw("said:Access is denied."));
        Assert.False(narrator.Said(ApplicationMessageKeys.MonitorApplicationOnDevice));
        Assert.False(narrator.Said(ApplicationMessageKeys.MonitorApplicationNothingOnDevice));
        Assert.True(watched.Report!.Launch.Performed);
        Assert.True(watched.Report.Hold.Released);
    }

    /// <summary>
    /// 🔴 OBS-117: "the application's processes did nothing here" is said while Windows kept the device
    /// busy, and not when the device itself saw nothing, which the sentence before already said.
    /// </summary>
    [Theory]
    [InlineData(7L, true)]
    [InlineData(0L, false)]
    public void TheApplicationLeavingTheDeviceAloneIsSaidOnlyWhenTheDeviceWasBusy(long servedMeanwhile, bool said)
    {
        executor.CountersNow = Counters(served: 313);
        executor.CountersAtClose = Counters(served: 313 + servedMeanwhile);
        var monitor = new ScriptedMonitor(log, ScriptedMonitor.Complete(ApplicationOnDevice.Nothing));

        Run(monitor: monitor).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(said, narrator.Said(ApplicationMessageKeys.MonitorApplicationNothingOnDevice));
        Assert.False(narrator.Said(ApplicationMessageKeys.MonitorApplicationOnDevice));
    }

    /// <summary>🔴 On an exception the device goes first and the monitor's session after it, and no evidence is asked for.</summary>
    [Fact]
    public void AnExceptionWhileTheDeviceIsHeldClosesTheMonitorAfterTheRelease()
    {
        var launcher = new ScriptedLauncher(log, _ => throw new InvalidOperationException("planted"));

        _ = Assert.Throws<InvalidOperationException>(() =>
            Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch()));

        log.RequireInOrder("monitor:start", "executor:release", "monitor:dispose");
        Assert.False(log.Saw("monitor:stop"));
    }

    /// <summary>The last resort, once the monitor runs, releases the device first and then closes the session.</summary>
    [Fact]
    public void TheLastResortClosesTheMonitorAfterReleasingTheDevice()
    {
        var launcher = new ScriptedLauncher(log, token =>
        {
            _ = LastResort.Release();
            return LaunchOutcome.Ran(0);
        });

        Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        // Closed again by the scope at the end, which the session ignores.
        int closedFirst = log.IndexOf("monitor:dispose");
        log.RequireInOrder("monitor:start", "app:start", "executor:release", "app:end");
        Assert.InRange(closedFirst, log.IndexOf("executor:release") + 1, log.IndexOf("app:end") - 1);
        Assert.Equal(1, log.CountOf("executor:release"));
    }

    /// <summary>
    /// 🔴 A last resort that ran before the monitor started leaves it unstarted: a kernel session opened
    /// after the process was told to end would be left for the next run to find.
    /// </summary>
    [Fact]
    public void AMonitorClosedByTheLastResortBeforeItStartedNeverStarts()
    {
        bool fired = false;
        executor.WriteWith = offset =>
        {
            if (!fired)
            {
                fired = true;
                _ = LastResort.Release();
            }

            return WriteOutcome.Success();
        };

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.True(fired);
        Assert.False(log.Saw("monitor:start"));
        Assert.Null(result.Report!.Hold.Files.Monitor);
        Assert.Equal(1, log.CountOf("executor:release"));
    }

    /// <summary>No monitor without a device, and none for a device the run stopped with before its layout was in place.</summary>
    [Fact]
    public void NoMonitorRunsWithoutADevice()
    {
        RunResult reading = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, launch: null);

        Assert.False(log.Saw("monitor:start"));
        Assert.Null(reading.Report!.Hold.Files.Monitor);
    }

    /// <summary>An application that never started has no period, and nothing is said about one.</summary>
    [Fact]
    public void AnApplicationThatNeverStartedHasNoPeriod()
    {
        var launcher = new ScriptedLauncher(log, _ => LaunchOutcome.CouldNotStart("error.launch.couldNotStart", "not found"));

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Null(result.Report!.Hold.ApplicationPeriod);
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceNeverUsedByApplication));
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceUsedWhileApplicationRan));
    }

    /// <summary>
    /// The closing sentence has three answers, and a scenario that asks for no fault gets its own:
    /// a healthy device on purpose is not a run that proved nothing. Every row requires the other
    /// two sentences to be absent, so a choice stuck on any one answer fails two rows.
    /// </summary>
    [Theory]
    [InlineData(false, 0L, ApplicationMessageKeys.ScenarioAsksForNoFault, ExitCode.Ok)]
    [InlineData(true, 3L, ApplicationMessageKeys.FaultTookEffectOnTheDevice, ExitCode.NotEvaluable)]
    [InlineData(true, 0L, ApplicationMessageKeys.ScenarioProvedNothing, ExitCode.FaultNotInjected)]
    public void TheClosingSentenceSaysWhatTheScenariosFaultsCameTo(
        bool asksForAFault, long refused, string expected, ExitCode code)
    {
        executor.CountersAtClose = Counters(served: 10, refused: refused);

        RunResult result = Run().Execute(
            asksForAFault ? Scenarios.WriteErrorAtStart() : Scenarios.NoFault(), Scenarios.Meta, Launch());

        string[] closing =
        [
            ApplicationMessageKeys.ScenarioAsksForNoFault,
            ApplicationMessageKeys.FaultTookEffectOnTheDevice,
            ApplicationMessageKeys.ScenarioProvedNothing,
        ];
        Assert.Equal([expected], closing.Where(key => narrator.Said(key)));
        Assert.Equal(asksForAFault ? 1 : 0, result.Report!.Outcome.FaultsRequested);
        Assert.Equal(code, result.Code);
    }

    private static FaultCounters Counters(long served, long refused = 0) =>
        new(served, refused, 0, 0, 0, 0, 0, 0, 0);

    private static string Invariant(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 🔴 ADR-65: no-space takes effect on the free space read back, the report carries it, and a
    /// volume found fuller than asked is said in a sentence rather than left in two numbers.
    /// </summary>
    [Theory]
    [InlineData(4096L, 4096L, false)]
    [InlineData(1000L, 4096L, false)]
    [InlineData(4096L, 0L, true)]
    [InlineData(1048576L, 4096L, true)]
    public void NoSpaceTakesEffectOnTheFreeSpaceAndSaysWhenTheVolumeWasFuller(
        long asked, long readBack, bool fuller)
    {
        executor.FreeBytesOnceArmed = readBack;

        RunResult result = Run().Execute(Scenarios.NoSpaceAtStart(asked), Scenarios.Meta, Launch());

        RunReport report = result.Report!;
        Assert.True(Assert.Single(report.Steps).TookEffect);
        Assert.Equal(1, report.Outcome.FaultsInjected);
        Assert.Equal(readBack, report.Hold.FaultFreeBytes);
        Assert.Equal(fuller, narrator.Said(RunMessageKeys.VolumeWasAlreadyFuller));
    }

    /// <summary>
    /// 🔴 OBS-74, AND THE LINE THAT UNTIL A4a SAID "NOTHING TESTS THIS LINE". A release that does
    /// not release wins the code, and what the application did stays true in the report.
    /// </summary>
    [Fact]
    public void AReleaseThatFailsWinsTheCodeAndKeepsTheApplicationsFacts()
    {
        executor.ReleaseWith = () => ReleaseOutcome.Failed("error.device.stillAttached", ExitCode.Io);

        RunResult result = Run(ScriptedLauncher.EndingWith(log, 7)).Execute(
            Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Io, result.Code);
        Assert.True(result.Report!.Launch.Performed, "A program that did its whole job was reported as never started.");
        Assert.Equal(7, result.Report.Launch.ApplicationExitCode);
        Assert.False(result.Report.Hold.Released);
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceReleasedAfterApplication));

        // ADR-66: what the device did while the application ran is a fact, and it stays.
        Assert.True(narrator.Said(ApplicationMessageKeys.DeviceNeverUsedByApplication));
    }

    /// <summary>
    /// ADR-68: a device that had to be pulled out changes neither the code nor the report, and the
    /// person learns which program held it before anything else about the release.
    /// </summary>
    [Fact]
    public void ADeviceThatWasPulledOutIsSaidAndChangesNothingElse()
    {
        RunResult ordinary = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());
        Assert.False(narrator.Said(RunMessageKeys.SurpriseRemoval));

        executor.ReleaseWith = () => ReleaseOutcome.Success(["residue.one"]) with { SurpriseRemoval = new SurpriseRemoval("Taskmgr.exe") };
        RunResult pulled = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ordinary.Code, pulled.Code);
        Assert.True(pulled.Report!.Hold.Released);

        NarratorLine said = Assert.Single(narrator.Lines, line => line.Key == RunMessageKeys.SurpriseRemoval);
        Assert.Contains("Taskmgr.exe", (string)said.Arguments[0]!, StringComparison.Ordinal);
        Assert.True(
            narrator.Lines.ToList().FindIndex(line => line.Key == RunMessageKeys.SurpriseRemoval)
                < narrator.Lines.ToList().FindIndex(line => line.Key == "residue.one"),
            "What stayed on the machine was said before why the device had to be pulled out.");
    }

    /// <summary>B04: a schedule that would not arm stops the run before the application, and the device still goes.</summary>
    [Fact]
    public void ArmingRefusedStartsNoApplicationAndStillReleases()
    {
        executor.ArmWith = () => InjectOutcome.NotSupported("error.fault.notSupportedHere");

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.FaultNotInjected, result.Code);
        Assert.False(log.Saw("app:start"), "The application was started against a device the scenario had not made.");
        Assert.True(narrator.Said(RunMessageKeys.ApplicationNotStartedArmingFailed));
        log.RequireInOrder("executor:arm", "executor:close", "executor:release", "executor:dispose");
    }

    [Fact]
    public void AnApplicationThatCannotStartIsSaidThenItsReasonThenTheDeviceGoes()
    {
        var launcher = new ScriptedLauncher(log, _ => LaunchOutcome.CouldNotStart("error.launch.couldNotStart", "The system cannot find the file specified."));

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Data, result.Code);
        log.RequireInOrder(
            "say:error.launch.couldNotStart",
            "said:The system cannot find the file specified.",
            "executor:release",
            "executor:dispose");
    }

    /// <summary>The ways a run reaches the ordinary release, five of them without the application.</summary>
    public enum WayToTheRelease
    {
        StoppedWhileCreating,
        LayoutFailed,
        ArmingRefused,
        CouldNotStart,
        StoppedJustBeforeTheStart,
        ApplicationRan,
    }

    /// <summary>
    /// 🔴 OBS-124: the release sentence says whether the application under test ran. Until the fix
    /// every row below said it had run and ended. Each row requires the other sentence to be
    /// absent, so a choice stuck on either answer fails a row.
    /// </summary>
    [Theory]
    [InlineData(WayToTheRelease.StoppedWhileCreating)]
    [InlineData(WayToTheRelease.LayoutFailed)]
    [InlineData(WayToTheRelease.ArmingRefused)]
    [InlineData(WayToTheRelease.CouldNotStart)]
    [InlineData(WayToTheRelease.StoppedJustBeforeTheStart)]
    [InlineData(WayToTheRelease.ApplicationRan)]
    public void TheReleaseSentenceSaysWhetherTheApplicationRan(WayToTheRelease way)
    {
        ScriptedLauncher launcher = ScriptedLauncher.EndingWith(log, 0);

        switch (way)
        {
            case WayToTheRelease.StoppedWhileCreating:
                executor.DuringCreate = () => interruption.Request(InterruptionSource.Person);
                break;
            case WayToTheRelease.LayoutFailed:
                executor.WriteWith = _ => WriteOutcome.Failed(5, "error.device.writeFailed", ExitCode.Io);
                break;
            case WayToTheRelease.ArmingRefused:
                executor.ArmWith = () => InjectOutcome.NotSupported("error.fault.notSupportedHere");
                break;
            case WayToTheRelease.CouldNotStart:
                launcher = new ScriptedLauncher(log, _ => LaunchOutcome.CouldNotStart("error.launch.couldNotStart"));
                break;
            case WayToTheRelease.StoppedJustBeforeTheStart:
                launcher = new ScriptedLauncher(log, _ =>
                {
                    interruption.Request(InterruptionSource.Person);
                    return LaunchOutcome.Interrupted(started: false, applicationExitCode: null);
                });
                break;
        }

        bool ran = way == WayToTheRelease.ApplicationRan;

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.True(result.Report!.Hold.Released);
        Assert.Equal(ran, result.Report.Launch.Performed);
        Assert.Equal(ran, narrator.Said(ApplicationMessageKeys.DeviceReleasedAfterApplication));
        Assert.Equal(!ran, narrator.Said(ApplicationMessageKeys.DeviceReleasedWithoutApplication));
    }

    /// <summary>🔴 W11: an exception in the application's time still releases the device and lets the executor go.</summary>
    [Fact]
    public void AnExceptionWhileTheDeviceIsHeldStillReleasesIt()
    {
        var launcher = new ScriptedLauncher(log, _ => throw new InvalidOperationException("planted"));

        Assert.Throws<InvalidOperationException>(() =>
            Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch()));

        Assert.True(executor.WasReleased, "An exception left the device attached.");
        Assert.True(executor.WasDisposed, "An exception left the executor undisposed.");
        Assert.Empty(LastResort.Release());
    }

    /// <summary>🔴 W11: a failure on another thread releases through the last resort, and nothing is torn down twice.</summary>
    [Fact]
    public void AFailureOnAnotherThreadReleasesThroughTheLastResortOnce()
    {
        IReadOnlyList<string> saidByTheLastResort = [];
        var launcher = new ScriptedLauncher(log, _ =>
        {
            saidByTheLastResort = LastResort.Release();
            return LaunchOutcome.Ran(0);
        });

        Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(1, log.CountOf("executor:release"));
        Assert.Contains("say:" + ApplicationMessageKeys.DeviceReleasedAfterFailure, saidByTheLastResort);
    }

    /// <summary>
    /// 🔴 OBS-108: the process ending while the device is created - the last resort asked for on
    /// another thread - waits for creation, releases the device once, and nothing is armed or started.
    /// </summary>
    /// <remarks>
    /// 🔴 WHICH THREAD PUTS THE DEVICE DOWN IS A RACE, AND THE TEST DOES NOT BET ON IT. Once creation
    /// answers, the waiting last resort and the run's own release - the ordinary one, which a run
    /// stopped during creation goes straight to - both reach for the one release. On a busy machine
    /// the run releases and withdraws the registration before the waiting thread is scheduled again,
    /// and the last resort then has nothing left to do: measured on a hosted CI runner on 2026-12-14
    /// and 2026-12-15, and forced here by running the waiting thread at the lowest priority on one
    /// processor. What the person ending the process relies on is the order, so that is what is
    /// asserted: the device was down by the time the last resort returned, and somebody said so -
    /// the last resort with its own sentence, or the run with the sentence of its ordinary release -
    /// the one for a run whose application never ran (OBS-124). The wait itself, with nobody racing
    /// it, is LastResortTests' job.
    /// </remarks>
    [Fact]
    public void TheLastResortDuringCreationWaitsReleasesOnceAndStartsNothing()
    {
        IReadOnlyList<string> saidByTheLastResort = [];
        int deviceDown = 0;
        bool downWhenTheLastResortReturned = false;
        Thread? ending = null;

        executor.ReleaseWith = () =>
        {
            _ = Interlocked.Exchange(ref deviceDown, 1);
            return ReleaseOutcome.Success();
        };

        executor.DuringCreate = () =>
        {
            ending = new Thread(() =>
            {
                saidByTheLastResort = LastResort.Release(TimeSpan.FromSeconds(10));
                downWhenTheLastResortReturned = Volatile.Read(ref deviceDown) == 1;
            });
            ending.Start();

            // The storage layer answers only once the waiting release has asked the run to stop.
            _ = interruption.StopRequested.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
        };

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());
        ending!.Join();

        string released = "say:" + ApplicationMessageKeys.DeviceReleasedAfterFailure;

        Assert.Equal(ExitCode.Terminated, result.Code);
        Assert.False(log.Saw("executor:arm"), "A device being put down by the last resort was armed.");
        Assert.False(log.Saw("app:start"), "The application was started on a device the last resort was putting down.");
        Assert.Equal(1, log.CountOf("executor:release"));
        Assert.True(
            downWhenTheLastResortReturned,
            "The last resort returned before the device was released, so a process ending on it would leave the device attached.");
        Assert.True(
            saidByTheLastResort.Contains(released)
                || narrator.TriedLines.Any(line => line.AsIs == released)
                || narrator.Said(ApplicationMessageKeys.DeviceReleasedWithoutApplication),
            "The device was released and nobody said so.");
        Assert.False(
            narrator.Said(ApplicationMessageKeys.DeviceReleasedAfterApplication),
            "A run that started nothing said its application had ended (OBS-124).");
    }

    /// <summary>ADR-57: a request arriving while the device is created lets creation finish, then arms and starts nothing.</summary>
    [Fact]
    public void AnInterruptionWhileCreatingArmsNothingAndStartsNothing()
    {
        executor.DuringCreate = () => interruption.Request(InterruptionSource.Person);

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Interrupted, result.Code);
        Assert.False(log.Saw("executor:arm"));
        Assert.False(log.Saw("app:start"));
        log.RequireInOrder("executor:create", "executor:close", "executor:release", "executor:dispose");
    }

    /// <summary>ADR-57: a request while the application runs ends it, and the device is released afterwards.</summary>
    [Fact]
    public void AnInterruptionWhileTheApplicationRunsEndsTheRunAfterTheRelease()
    {
        var launcher = new ScriptedLauncher(log, _ =>
        {
            interruption.Request(InterruptionSource.System);
            return LaunchOutcome.Interrupted(started: true, applicationExitCode: 1);
        });

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Terminated, result.Code);
        Assert.True(result.Report!.Launch.EndedByInterruption);
        log.RequireInOrder("app:end", "executor:close", "executor:release", "executor:dispose");
    }

    /// <summary>
    /// 🔴 OBS-113: a stop that may have missed part of the application's tree says so, before
    /// the release that goes ahead regardless.
    /// </summary>
    [Fact]
    public void AStopThatMayHaveMissedPartOfTheTreeSaysSoBeforeTheRelease()
    {
        var launcher = new ScriptedLauncher(log, _ =>
        {
            interruption.Request(InterruptionSource.Person);
            return LaunchOutcome.Interrupted(started: true, applicationExitCode: -1, treeNotEnded: "Access is denied.");
        });

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Interrupted, result.Code);
        log.RequireInOrder(
            "say:" + RunMessageKeys.ApplicationEndedByInterruption,
            "say:" + RunMessageKeys.ApplicationTreeNotEnded,
            "executor:release");
    }

    /// <summary>A stop that reached the whole tree adds no such sentence.</summary>
    [Fact]
    public void AStopThatReachedTheWholeTreeSaysNothingAboutIt()
    {
        var launcher = new ScriptedLauncher(log, _ =>
        {
            interruption.Request(InterruptionSource.Person);
            return LaunchOutcome.Interrupted(started: true, applicationExitCode: -1);
        });

        Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.True(log.Saw("say:" + RunMessageKeys.ApplicationEndedByInterruption));
        Assert.False(log.Saw("say:" + RunMessageKeys.ApplicationTreeNotEnded));
    }

    [Fact]
    public void ACreationThatFailsSaysWhatTheSystemSaidAndHasNothingToRelease()
    {
        executor.CreateWith = () => CreateOutcome.Failed("error.device.neverAppeared", ExitCode.Io);
        executor.CreationTranscript = "iscsicli: target not found";

        RunResult result = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Io, result.Code);
        log.RequireInOrder("say:error.device.neverAppeared", "said:iscsicli: target not found", "executor:dispose");
        Assert.False(executor.WasReleased, "Nothing was created, and something was released.");

        // The lock goes once nothing is held, after the executor that failed is gone.
        log.RequireInOrder("runLock:take", "executor:dispose", "runLock:letGo");
        Assert.Null(result.Report!.Clock);
    }

    /// <summary>
    /// Another run holding a device on this machine refuses this one before anything is built -
    /// ADR-67 point 4. Code 1, the code a port in use has always ended with.
    /// </summary>
    [Fact]
    public void AnotherRunHoldingTheLockCreatesNothingAndEndsWithCodeOne()
    {
        RunResult result = Run(runLock: new ScriptedRunLock(log, RunLockAnswer.HeldByAnotherRun))
            .Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Runtime, result.Code);
        Assert.True(narrator.Said(ApplicationMessageKeys.RunLockHeldByAnotherRun));
        Assert.False(log.Saw("factory:executor"), "A refused run asked for an executor.");
        Assert.False(log.Saw("app:start"), "A refused run started the application.");
        Assert.False(log.Saw("runLock:letGo"), "A lock that was never held was let go of.");

        RunReport report = result.Report!;
        Assert.False(report.Hold.Created);
        Assert.Null(report.Clock);
        Assert.Equal(0, clock.Starts);
        Assert.Equal(LaunchStep.StoppedAt(ExitCode.Runtime), report.Launch);

        // OBS-118: nobody is asked to approve a command that nothing would start.
        Assert.False(log.Saw("prompt:show"), "The command was shown on a machine where another run holds a device.");
        Assert.False(log.Saw("runLock:take"), "The lock was taken after the question had already refused.");
    }

    /// <summary>The lock could not be asked for: our sentence, then the system's words after it.</summary>
    [Fact]
    public void ALockThatCouldNotBeAskedForSaysTheSystemsWordsAndCreatesNothing()
    {
        RunResult result = Run(runLock: new ScriptedRunLock(log, RunLockAnswer.CouldNotAsk, "Access is denied."))
            .Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Runtime, result.Code);
        log.RequireInOrder("say:" + ApplicationMessageKeys.RunLockUnavailable, "said:Access is denied.");
        Assert.False(narrator.Said(ApplicationMessageKeys.RunLockHeldByAnotherRun));
        Assert.False(log.Saw("factory:executor"), "A refused run asked for an executor.");
        Assert.False(log.Saw("prompt:show"), "The command was shown although the lock could not be asked for.");
    }

    /// <summary>
    /// Without administrator rights there is nothing for the lock to guard: the run goes on and the
    /// executor's own first sentence says what is missing.
    /// </summary>
    [Fact]
    public void ALockThatIsNotNeededLetsTheRunGoOn()
    {
        RunResult result = Run(runLock: new ScriptedRunLock(log, RunLockAnswer.NotNeeded))
            .Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.True(log.Saw("factory:executor"));
        Assert.False(narrator.Said(ApplicationMessageKeys.RunLockHeldByAnotherRun));
        Assert.False(narrator.Said(ApplicationMessageKeys.RunLockUnavailable));
        Assert.True(result.Report!.Hold.Created);
    }

    /// <summary>
    /// The lock is taken before anything is built and let go of after the device and the executor
    /// are gone, so no second run can start while this one still holds anything.
    /// </summary>
    [Fact]
    public void TheLockIsTakenBeforeAnythingIsBuiltAndLetGoAfterTheRelease()
    {
        _ = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        log.RequireInOrder(
            "runLock:take",
            "factory:executor",
            "executor:create",
            "app:start",
            "executor:release",
            "executor:dispose",
            "runLock:letGo");
    }

    /// <summary>An exception while the device is held still lets the lock go, after the release.</summary>
    [Fact]
    public void AnExceptionWhileTheDeviceIsHeldLetsTheLockGoAfterTheRelease()
    {
        var launcher = new ScriptedLauncher(log, _ => throw new InvalidOperationException("planted"));

        _ = Assert.Throws<InvalidOperationException>(
            () => Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch()));

        log.RequireInOrder("runLock:take", "executor:release", "runLock:letGo");
    }

    /// <summary>
    /// OBS-118: the files first, then the machine, then the person, then the lock for real - and
    /// only then anything built.
    /// </summary>
    [Fact]
    public void TheLockIsAskedAboutAfterTheFilesAndBeforeTheCommandIsShown()
    {
        _ = Run().Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        log.RequireInOrder("profile:load", "runLock:ask", "prompt:show", "runLock:take", "factory:executor");
    }

    /// <summary>
    /// The question binds nothing: a run that takes the lock between the question and the taking
    /// still refuses this one before anything is built, with the same sentence and code.
    /// </summary>
    [Fact]
    public void ARunThatTakesTheLockAfterTheQuestionStillRefusesThisOneBeforeAnythingIsBuilt()
    {
        RunResult result = Run(runLock: new ScriptedRunLock(
                log, RunLockAnswer.HeldByAnotherRun, askAnswer: RunLockAnswer.Taken))
            .Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        Assert.Equal(ExitCode.Runtime, result.Code);
        log.RequireInOrder(
            "runLock:ask", "prompt:show", "runLock:take", "say:" + ApplicationMessageKeys.RunLockHeldByAnotherRun);
        Assert.False(log.Saw("factory:executor"), "A refused run asked for an executor.");
        Assert.False(result.Report!.Hold.Created);
    }

    /// <summary>
    /// Every moment of the run counts from one start, on one clock - ADR-67 point 3: the switch, the
    /// application, the close of the evidence and the release.
    /// </summary>
    [Fact]
    public void TheRunsMomentsCountFromItsOwnStartOnOneClock()
    {
        executor.FiredAt = new RunInstant(5500);
        var launched = new LaunchedProcess(4242, new RunInstant(5200), new RunInstant(5900));
        var launcher = new ScriptedLauncher(log, _ => LaunchOutcome.Ran(0) with { Process = launched });

        RunResult result = Run(launcher).Execute(Scenarios.WriteErrorAtStart(), Scenarios.Meta, Launch());

        RunReport report = result.Report!;
        RunClockAnchor anchor = Assert.IsType<RunClockAnchor>(report.Clock);
        Assert.Equal(1, clock.Starts);
        Assert.Equal(SteppingClock.StartedAtUtc, anchor.StartedAtUtc);

        // The stepping clock answers one second later each time it is read, and the run reads it
        // twice after the start: at the close of the evidence and after the release.
        Assert.Equal(1.0, anchor.SecondsTo(report.Hold.EvidenceClosedAt!.Value));
        Assert.Equal(2.0, anchor.SecondsTo(report.Hold.ReleasedAt!.Value));

        // The executor's and the launcher's instants travel untouched into the report.
        Assert.Equal(new RunInstant(5500), Assert.Single(report.Steps).FiredAt);
        Assert.Equal(launched, report.Launch.Process);
    }
}
