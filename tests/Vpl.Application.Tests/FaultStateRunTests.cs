using Vpl.Application.Narration;
using Vpl.Application.Runs;
using Vpl.Application.Tests.Fakes;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>
/// A run under a fault that is a state: the device counts nothing for it, and the evidence is what the
/// system said when asked back.
/// </summary>
[Collection(UseCaseCollection.Name)]
public sealed class FaultStateRunTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();

    public FaultStateRunTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    private ScenarioRun Run() =>
        new(
            narrator,
            interruption,
            executor.Factory(),
            ScriptedLauncher.EndingWith(log, 0),
            new ScriptedConsentPrompt(log, somebodyIsThere: false, answersYes: false),
            new RunInstruments(new SteppingClock(), new ScriptedRunLock(log), new ScriptedMonitor(log)));

    private RequestedLaunch Launch() =>
        new(new FixedProfileSource(log, FixedProfileSource.Valid()), ConsentGivenInAdvance: true);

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
        Assert.Equal(readBack, report.Hold.FaultState.FreeBytes);
        Assert.Equal(fuller, narrator.Said(RunMessageKeys.VolumeWasAlreadyFuller));
    }

    /// <summary>
    /// ADR-76: a scenario that pulls the device out from the start says so instead of promising a device,
    /// and the report keeps the letter the device had.
    /// </summary>
    [Theory]
    [InlineData(true, ApplicationMessageKeys.DeviceGoneBeforeApplication)]
    [InlineData(false, ApplicationMessageKeys.DeviceHeldUntilPulledOut)]
    public void ADevicePulledOutIsAnnouncedAndItsLetterIsKept(bool gone, string announced)
    {
        executor.GoesAwayOnceArmed = gone;

        RunResult result = Run().Execute(
            Scenarios.WriteErrorAtStart(fault: "abrupt-disconnect"), Scenarios.Meta, Launch());

        string[] promises =
        [
            ApplicationMessageKeys.DeviceHeldForApplication,
            ApplicationMessageKeys.DeviceHeldUntilPulledOut,
            ApplicationMessageKeys.DeviceGoneBeforeApplication,
        ];
        Assert.Equal([announced], promises.Where(key => narrator.Said(key)));

        RunReport report = result.Report!;
        Assert.Equal('T', report.Hold.DriveLetter);
        Assert.Equal(gone, report.Hold.FaultState.DiskGone);
        Assert.Equal(gone, Assert.Single(report.Steps).TookEffect);
    }
}
