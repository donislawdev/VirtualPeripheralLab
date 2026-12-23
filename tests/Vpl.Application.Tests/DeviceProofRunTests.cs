using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>
/// The create command's use case, driven by fakes: create, prove the fault with this tool's own
/// writes, release, and hand the report over before the sentences that follow it.
/// </summary>
/// <remarks>
/// 🔴 THESE PIN TODAY'S BEHAVIOUR (A4a moved it without changing it). The three refusal arms
/// tested here are the ones RefusalReasonsAreDistinctTests pins by reading source: here each arm
/// is reached and its own sentence is heard.
/// </remarks>
[Collection(UseCaseCollection.Name)]
public sealed class DeviceProofRunTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();
    private readonly List<CreationReport> reports = [];

    public DeviceProofRunTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    private ExitCode Prove(DocumentNode scenario, IRunLock? runLock = null)
    {
        DeviceProperties device = DeviceSection.Read(scenario).Properties!;

        return new DeviceProofRun(narrator, interruption, executor.Factory(), runLock ?? new ScriptedRunLock(log)).Execute(
            device,
            scenario,
            Scenarios.Meta,
            report =>
            {
                log.Add("report");
                reports.Add(report);
            });
    }

    /// <summary>A write-error device refuses the proving write after arming, which is the proof.</summary>
    [Fact]
    public void AProvenFaultEndsWithZeroAndTheReportComesBeforeTheClosingSentences()
    {
        executor.RefusesWritesOnceArmed = true;

        ExitCode code = Prove(Scenarios.WriteErrorAtStart());

        Assert.Equal(ExitCode.Ok, code);
        log.RequireInOrder(
            "executor:create",
            "executor:arm",
            "executor:release",
            "report",
            "say:" + ApplicationMessageKeys.DeviceCreatedAndReleased,
            "executor:dispose");

        CreationReport report = reports.Single();
        Assert.True(report.Proof.Armed);
        Assert.True(report.Released.Succeeded);
        Assert.Equal(41, report.HighestSectorWritten);
        Assert.Equal('T', report.AssignedDriveLetter);
        Assert.Equal(Scenarios.Meta, report.Meta);
    }

    /// <summary>A fault armed that does nothing proves nothing - the walking skeleton's first rule.</summary>
    [Fact]
    public void AFaultThatDoesNothingEndsAsNotInjected()
    {
        // Writes keep succeeding after arming: the refusal this fault promises never came.
        ExitCode code = Prove(Scenarios.WriteErrorAtStart());

        Assert.Equal(ExitCode.FaultNotInjected, code);
        Assert.True(executor.WasReleased);
    }

    [Fact]
    public void AReleaseThatFailsWinsTheCode()
    {
        executor.RefusesWritesOnceArmed = true;
        executor.ReleaseWith = () => ReleaseOutcome.Failed("error.device.stillAttached", ExitCode.Io);

        ExitCode code = Prove(Scenarios.WriteErrorAtStart());

        Assert.Equal(ExitCode.Io, code);
        Assert.False(reports.Single().Released.Succeeded);
        Assert.False(narrator.Said(ApplicationMessageKeys.DeviceCreatedAndReleased));
    }

    /// <summary>ADR-68: Windows did not say who held the device, and the person still learns that it was pulled out.</summary>
    [Fact]
    public void ADeviceThatWasPulledOutIsSaidWithoutANameWhenNobodyWasNamed()
    {
        executor.RefusesWritesOnceArmed = true;
        executor.ReleaseWith = () => ReleaseOutcome.Success() with { SurpriseRemoval = new SurpriseRemoval(null) };

        Prove(Scenarios.WriteErrorAtStart());

        Assert.True(narrator.Said(RunMessageKeys.SurpriseRemovalHolderUnknown));
        Assert.False(narrator.Said(RunMessageKeys.SurpriseRemoval));
    }

    /// <summary>OBS-49: the proving write failed, so no address is known to be writable - its own sentence.</summary>
    [Fact]
    public void AClearingWriteThatFailsSaysSoAndNothingElse()
    {
        executor.WriteWith = _ => WriteOutcome.Failed(5, "error.device.writeFailed", ExitCode.Io);

        Prove(Scenarios.WriteErrorAtStart());

        Assert.True(narrator.Said(ApplicationMessageKeys.FaultNeedsAProvenWritableRange));
        Assert.False(narrator.Said(ApplicationMessageKeys.FaultCannotBeProvenHere));
        Assert.False(log.Saw("executor:arm"), "A fault was armed on a device whose layout never cleared.");
    }

    /// <summary>OBS-49: a device the file system covers has no range to write twice - its own sentence.</summary>
    [Fact]
    public void ADeviceWithAFileSystemHasNoRangeAndSaysThatInstead()
    {
        Prove(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT")));

        Assert.True(narrator.Said(ApplicationMessageKeys.FaultCannotBeProvenHere));
        Assert.False(narrator.Said(ApplicationMessageKeys.FaultNeedsAProvenWritableRange));
    }

    /// <summary>
    /// 🔴 ADR-65 point 8: no-space is proven by the free space read back, on a formatted device -
    /// the one proof that must not stop at "a file system covers the medium".
    /// </summary>
    [Fact]
    public void NoSpaceIsProvenByTheFreeSpaceReadBackOnAFormattedDevice()
    {
        executor.FreeBytesOnceArmed = 0;

        ExitCode code = Prove(Scenarios.NoSpaceAtStart());

        Assert.Equal(ExitCode.Ok, code);
        Assert.True(narrator.Said(ProofNarrationKeys.ProvenBySpace));
        Assert.False(narrator.Said(ApplicationMessageKeys.FaultCannotBeProvenHere));

        CreationReport report = reports.Single();
        Assert.Equal(0, report.FaultState.FreeBytes);
        Assert.Equal(ProofEvidence.Space, report.Proof.Evidence);
        Assert.True(report.Proof.Provoked);
    }

    /// <summary>Armed with nothing read back is not a proof, and says so in its own words.</summary>
    [Fact]
    public void NoSpaceWithNoFreeSpaceReadBackIsNotInjected()
    {
        executor.FreeBytesOnceArmed = null;

        ExitCode code = Prove(Scenarios.NoSpaceAtStart());

        Assert.Equal(ExitCode.FaultNotInjected, code);
        Assert.True(narrator.Said(ProofNarrationKeys.ArmedButSpaceNotConfirmed));
        Assert.Null(reports.Single().FaultState.FreeBytes);
    }

    /// <summary>
    /// ADR-76: a device pulled out is proven by Windows no longer showing its disk, on a formatted device
    /// too, and the report still says which letter and file system that device had.
    /// </summary>
    [Theory]
    [InlineData(true, ExitCode.Ok, ProofNarrationKeys.ProvenByAbsence)]
    [InlineData(false, ExitCode.FaultNotInjected, ProofNarrationKeys.ArmedButStillThere)]
    public void ADevicePulledOutIsProvenByItsDiskBeingGone(bool gone, ExitCode expected, string sentence)
    {
        executor.GoesAwayOnceArmed = gone;
        executor.CreatedFileSystem = "exFAT";

        ExitCode code = Prove(Scenarios.WriteErrorAtStart(Scenarios.Device(fileSystem: "exFAT"), fault: "abrupt-disconnect"));

        Assert.Equal(expected, code);
        Assert.True(narrator.Said(sentence));

        CreationReport report = reports.Single();
        Assert.Equal(gone, report.FaultState.DiskGone);
        Assert.Equal('T', report.AssignedDriveLetter);
        Assert.Equal("exFAT", report.CreatedFileSystem);
    }

    /// <summary>
    /// 🔴 A lost write is proven by reading after the loss: the flushed bytes are back and the later ones are
    /// gone. A device that keeps everything, or loses everything, is not this fault and gets its own sentence.
    /// </summary>
    [Theory]
    [InlineData(true, false, ExitCode.Ok, ProofNarrationKeys.ProvenByLoss)]
    [InlineData(false, false, ExitCode.FaultNotInjected, ProofNarrationKeys.ArmedButNothingWithheld)]
    [InlineData(true, true, ExitCode.FaultNotInjected, ProofNarrationKeys.ArmedButFlushDidNotCommit)]
    public void ALostWriteIsProvenByWhatIsLeftAfterTheLoss(bool holdsBack, bool swallows, ExitCode expected, string sentence)
    {
        executor.HoldsWritesBackOnceArmed = holdsBack;
        executor.SwallowsFlushes = swallows;

        ExitCode code = Prove(Scenarios.WriteErrorAtStart(fault: "unflushed-write-cache"));

        Assert.Equal(expected, code);
        Assert.True(narrator.Said(sentence));
        log.RequireInOrder("executor:arm", "executor:lose", "executor:release", "report");
    }

    /// <summary>When the medium cannot be read after the loss, the run says that and claims nothing about the fault.</summary>
    [Fact]
    public void ALossNobodyCouldReadIsNotJudged()
    {
        executor.ReadAfterLossWith = ReadOutcome.Failed(21, "error.device.readFailed", ExitCode.Io);

        ExitCode code = Prove(Scenarios.WriteErrorAtStart(fault: "unflushed-write-cache"));

        Assert.Equal(ExitCode.NotEvaluable, code);
        Assert.True(narrator.Said("error.device.readFailed"));
        Assert.False(narrator.Said(ProofNarrationKeys.ArmedButNothingWithheld));
    }

    [Fact]
    public void MissingPropertiesAreRefusedBeforeAnyExecutorIsAskedFor()
    {
        DocumentNode scenario = Scenarios.WriteErrorAtStart(Scenarios.DeviceWithoutSize());
        DeviceProperties device = DeviceSection.Read(scenario).Properties!;

        ExitCode code = new DeviceProofRun(narrator, interruption, executor.Factory(), new ScriptedRunLock(log))
            .Execute(device, scenario, Scenarios.Meta, _ => log.Add("report"));

        Assert.Equal(ExitCode.Data, code);
        Assert.False(log.Saw("factory:executor"));
        Assert.False(log.Saw("report"));
    }

    /// <summary>🔴 W11: an exception while the device is held still releases it.</summary>
    [Fact]
    public void AnExceptionWhileTheDeviceIsHeldStillReleasesIt()
    {
        executor.WriteWith = _ => throw new InvalidOperationException("planted");

        Assert.Throws<InvalidOperationException>(() => Prove(Scenarios.WriteErrorAtStart()));

        Assert.True(executor.WasReleased, "An exception left the device attached.");
        Assert.True(executor.WasDisposed);
        log.RequireInOrder("runLock:take", "executor:release", "runLock:letGo");
    }

    /// <summary>
    /// The create command takes the same lock as a scenario run - ADR-67 point 4 - and while another
    /// run holds it, builds nothing and prints no report.
    /// </summary>
    [Fact]
    public void AnotherRunHoldingTheLockCreatesNothingAndEndsWithCodeOne()
    {
        ExitCode code = Prove(
            Scenarios.WriteErrorAtStart(), new ScriptedRunLock(log, RunLockAnswer.HeldByAnotherRun));

        Assert.Equal(ExitCode.Runtime, code);
        Assert.True(narrator.Said(ApplicationMessageKeys.RunLockHeldByAnotherRun));
        Assert.False(log.Saw("factory:executor"), "A refused run asked for an executor.");
        Assert.False(log.Saw("report"), "A refused run printed a report.");
    }

    /// <summary>The lock is taken before the executor exists and let go of after it is gone.</summary>
    [Fact]
    public void TheLockIsTakenBeforeAnythingIsBuiltAndLetGoAfterTheRelease()
    {
        _ = Prove(Scenarios.WriteErrorAtStart());

        log.RequireInOrder(
            "runLock:take", "factory:executor", "executor:create", "executor:release", "executor:dispose", "runLock:letGo");
    }
}
