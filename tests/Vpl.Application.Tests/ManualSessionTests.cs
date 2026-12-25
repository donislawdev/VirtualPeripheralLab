using Vpl.Application.Sessions;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>A manual session from the making of the device to its release, without a device - ADR-78.</summary>
[Collection(UseCaseCollection.Name)]
public sealed class ManualSessionTests : IDisposable
{
    private const long Formatted = 1_000_000;

    private static readonly DeviceProperties Stick = new()
    {
        SizeBytes = 64 * 1024 * 1024,
        SectorSize = SectorSizeKind.Native512,
        FileSystem = "exFAT",
        Removable = true,
        DriveLetter = RequestedDriveLetter.Auto,
    };

    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();
    private readonly HeldTime time = new();
    private readonly ScriptedStore store = new();
    private readonly List<SessionState> shown = [];
    private readonly ScriptedInbox person = new(Stick);

    public ManualSessionTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log) { MediumBytesNow = Formatted };
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    [Fact]
    public void ASessionThatOnlyHoldsADeviceMakesItSaysWhereItIsAndTakesItAway()
    {
        Assert.Equal(ExitCode.Ok, Run(person.Types("release")));

        log.RequireInOrder(
            "runLock:take",
            "executor:create",
            "say:" + SessionMessageKeys.DeviceReady,
            "executor:close",
            "executor:release",
            "say:" + SessionMessageKeys.DeviceReleased,
            "executor:dispose",
            "runLock:letGo");
        Assert.Equal('T', narrator.The(SessionMessageKeys.DeviceReady).Arguments[0]);

        // Asked for by the session itself, whatever the fault will be: Windows asks about the cache only once.
        Assert.True(executor.CreatedWith!.AdvertisesWriteCache);
    }

    /// <summary>Nothing formats such a device, so what an earlier one left on it is cleared before anybody uses it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADeviceWithoutAFileSystemIsClearedFirst(bool takesTheWrite)
    {
        if (!takesTheWrite)
        {
            executor.WriteWith = _ => WriteOutcome.Failed(1117, "error.device.writeFailed", ExitCode.Io);
        }

        executor.AssignedDriveLetter = null;
        DeviceProperties bare = Stick with { FileSystem = null, DriveLetter = RequestedDriveLetter.None };
        ExitCode code = Session().Run(bare, new ScriptedInbox(bare).Types("release"), shown.Add);

        log.RequireInOrder("executor:create", "executor:write", "executor:release");
        Assert.Equal(takesTheWrite ? ExitCode.Ok : ExitCode.Io, code);
        Assert.Equal(takesTheWrite, narrator.Said(SessionMessageKeys.DeviceReadyWithoutLetter));
        Assert.Equal(!takesTheWrite, narrator.Said("error.device.writeFailed"));
    }

    [Fact]
    public void AFaultActsAtOnceAndASavedScenarioBeginsWithIt()
    {
        person.Types("latency delayMs=200 oneIn=3").Meanwhile(() => executor.WriteUpTo(Formatted + 5000));

        Assert.Equal(ExitCode.Ok, Run(person.Types("save C:/tests/slow-one.yaml").Types("release")));

        FaultScheduleEntry asked = Assert.Single(executor.SwitchedOn);
        Assert.Equal((0, FaultKind.Latency, 200, 3), (asked.ThresholdBytes, asked.Kind, asked.Parameters.DelayMs, asked.Frequency.OneIn));
        Assert.Equal(CoordinateDraw.KeyFor(SessionScenario.Seed, 1), asked.DrawKey);
        Assert.Equal("latency delayMs=200 oneIn=3", narrator.The(SessionMessageKeys.FaultActs).Arguments[0]);
        Assert.Contains("  - on: { start: true }\n    apply: latency\n", store.Scenario, StringComparison.Ordinal);
        Assert.Contains("name: \"slow-one\"", store.Scenario, StringComparison.Ordinal);
        Assert.Equal(["1", "C:/tests/slow-one.yaml"], narrator.The(SessionMessageKeys.Saved).Arguments);
    }

    /// <summary>Measured 2026-12-24 on a full drive: one file of 80 came back changed on exFAT, none on FAT32 and NTFS.</summary>
    [Theory]
    [InlineData("silent-corruption", true)]
    [InlineData("write-error", false)]
    public void AFaultThatHardlyAnyFileShowsSaysSo(string fault, bool saysWhere)
    {
        Run(person.Types(fault).Types("release"));

        Assert.True(narrator.Said(SessionMessageKeys.FaultActs));
        Assert.Equal(saysWhere, narrator.Said(SessionMessageKeys.CorruptionIsAtTheEnd));
    }

    /// <summary>The byte it was asked for, and not the one it was noticed at, goes into the scenario.</summary>
    [Fact]
    public void AFaultWaitsForItsBytesAndIsSaidWhenItActs()
    {
        executor.MediumBytesNow = Formatted;
        person.Types("write-error bytesWritten=4000")
            .Meanwhile(() => executor.WriteUpTo(Formatted + 1000))
            .Meanwhile(() => executor.WriteUpTo(Formatted + 9000))
            .Types("save a.yaml")
            .Types("release");

        Assert.Equal(ExitCode.Ok, Run(person));

        Assert.Equal(Formatted + 4000, Assert.Single(executor.SwitchedOn).ThresholdBytes);
        Assert.Contains(shown, state => state is { Acting: null, Waiting: { BytesLeft: 3000, SecondsLeft: null } });
        Assert.Contains(shown, state => state is { Acting.Kind: FaultKind.WriteError, Waiting: null, BytesWritten: 9000 });
        Assert.Equal(["write-error", "4000"], narrator.The(SessionMessageKeys.FaultActsSinceBytes).Arguments);
        Assert.Contains($"bytesWritten: {Formatted + 4000} }}\n    apply: write-error", store.Scenario, StringComparison.Ordinal);
    }

    [Fact]
    public void AFaultWaitsForItsSeconds()
    {
        person.Types("write-error seconds=5")
            .Meanwhile(() => time.Pass(4.5))
            .Meanwhile(() => Assert.Empty(executor.SwitchedOn))
            .Meanwhile(() => time.Pass(0.6))
            .Types("release");

        Assert.Equal(ExitCode.Ok, Run(person));

        Assert.Equal(0, Assert.Single(executor.SwitchedOn).ThresholdBytes);
        Assert.Contains(shown, state => state.Waiting is { SecondsLeft: 5, BytesLeft: null });
        Assert.Contains(shown, state => state.Waiting is { SecondsLeft: 1 });
        log.RequireInOrder("say:" + SessionMessageKeys.FaultWaitsForSeconds, "say:" + SessionMessageKeys.FaultActs);
    }

    [Theory]
    [InlineData("write-error bytesWritten=4000", "latency delayMs=5")]
    [InlineData("write-error bytesWritten=4000", "latency delayMs=5 seconds=2")]
    [InlineData("write-error seconds=9", "latency delayMs=5 bytesWritten=10")]
    [InlineData("write-error seconds=9", "healthy")]
    public void AFaultThatLosesItsTurnIsSaidNotToStart(string first, string then)
    {
        Run(person.Types(first).Types(then).Meanwhile(() => time.Pass(60)).Meanwhile(() => executor.WriteUpTo(Formatted * 2)).Types("release"));

        Assert.Equal("write-error", narrator.The(SessionMessageKeys.FaultCalledOff).Arguments[0]);
        Assert.DoesNotContain(shown, state => state.Acting?.Kind == FaultKind.WriteError);
    }

    /// <summary>It took effect a moment before the person changed their mind, and the device shows it.</summary>
    [Fact]
    public void AFaultCalledOffTooLateIsSaidToAct()
    {
        person.Types("write-error bytesWritten=4000").Types("cancel").Types("release");
        executor.DuringCallOff = () => executor.WriteUpTo(Formatted + 4000);

        Run(person);

        Assert.False(narrator.Said(SessionMessageKeys.FaultCalledOff));
        Assert.True(narrator.Said(SessionMessageKeys.FaultActsSinceBytes));
        Assert.Equal(FaultKind.WriteError, shown[^1].Acting?.Kind);
    }

    [Fact]
    public void ADevicePulledOutComesBackHealthy()
    {
        person.Types("abrupt-disconnect").Types("write-error seconds=3").Types("healthy").Types("save a.yaml").Types("release");

        Assert.Equal(ExitCode.FaultNotInjected, Run(person));

        Assert.Contains(shown, state => state is { IsPulledOut: true, DriveLetter: null });
        Assert.Equal("abrupt-disconnect", narrator.The(SessionMessageKeys.DeviceIsOut).Arguments[0]);
        Assert.False(narrator.Said(SessionMessageKeys.FaultWaitsForSeconds));
        Assert.Equal('T', narrator.The(SessionMessageKeys.DeviceBack).Arguments[0]);
        Assert.Contains("apply: abrupt-disconnect", store.Scenario, StringComparison.Ordinal);
        Assert.True(narrator.Said(SessionMessageKeys.SavedWithoutTheRepair));
        Assert.False(narrator.Said(SessionMessageKeys.SavedWithoutEarlier));
    }

    /// <summary>A scenario cannot repair a device halfway through, so it holds the faults after the last repair.</summary>
    [Fact]
    public void FaultsBeforeAnEarlierRepairAreLeftOutAndCounted()
    {
        _ = Run(person.Types("write-error").Types("healthy").Types("latency delayMs=5").Types("save a.yaml").Types("release"));

        Assert.Contains("apply: latency", store.Scenario, StringComparison.Ordinal);
        Assert.DoesNotContain("write-error", store.Scenario, StringComparison.Ordinal);
        Assert.Equal("1", narrator.The(SessionMessageKeys.SavedWithoutEarlier).Arguments[0]);
        Assert.False(narrator.Said(SessionMessageKeys.SavedWithoutTheRepair));
    }

    /// <summary>Nothing can be written to a full device, so one that waits for bytes would wait for ever.</summary>
    [Fact]
    public void AFullDeviceIsSaidToBePutRightWhenTheNextFaultHasToWait()
    {
        Run(person.Types("no-space").Types("write-error bytesWritten=10").Types("cancel").Types("release"));

        Assert.Equal("no-space", narrator.The(SessionMessageKeys.FaultTakenBackFirst).Arguments[0]);
        Assert.Null(shown[^1].Acting);
        Assert.Equal((1, 0), (shown[^1].FaultsToSave, shown[^1].FaultsLeftOut));
    }

    [Fact]
    public void AFaultWhoseMomentCameAndFailedIsSaidWithItsReason()
    {
        person.Types("write-protect bytesWritten=10")
            .Meanwhile(() => executor.Control = new ControlReading(FaultKind.None, null, IsPulledOut: false, "why.not"))
            .Types("release");

        Assert.Equal(ExitCode.FaultNotInjected, Run(person));

        log.RequireInOrder("say:" + SessionMessageKeys.FaultNotSwitchedOn, "say:why.not", "executor:release");
        Assert.Equal(0, shown[^1].FaultsToSave);
    }

    /// <summary>The one before it may have been switched off to make room, and then nothing acts at all.</summary>
    [Fact]
    public void AFaultThatFailedAndEndedTheOneBeforeSaysSo()
    {
        person.Types("write-error")
            .Meanwhile(() => executor.RefuseControlWith = ControlOutcome.Failed("why.not"))
            .Meanwhile(() => executor.DuringSwitchOn = () => executor.Control = ControlReading.Healthy)
            .Types("no-space")
            .Types("release");

        Assert.Equal(ExitCode.FaultNotInjected, Run(person));

        Assert.True(narrator.Said(SessionMessageKeys.NothingActs));
        Assert.Null(shown[^1].Acting);
        Assert.Equal(1, shown[^1].FaultsToSave);
    }

    [Theory]
    [InlineData(ExitCode.Usage, "write-eror")]
    [InlineData(ExitCode.Usage, "write-eror", "write-error seconds=9")]
    [InlineData(ExitCode.FaultNotInjected, "write-error seconds=9")]
    [InlineData(ExitCode.FaultNotInjected, "write-error bytesWritten=9")]
    [InlineData(ExitCode.Ok, "write-error seconds=9", "cancel")]
    [InlineData(ExitCode.Ok, "healthy", "cancel", "status", "help", "")]
    public void TheCodeSaysWhetherEveryRequestWasCarriedOut(ExitCode expected, params string[] lines)
    {
        Array.ForEach(lines, line => person.Types(line));

        Assert.Equal(expected, Run(person.Types("release")));
        Assert.Equal(lines.Length + 1, shown[^1].RequestsDone);
        Assert.Equal(expected == ExitCode.FaultNotInjected, narrator.Said(SessionMessageKeys.StillWaiting) && lines.Length == 1);
    }

    [Fact]
    public void AFileThatCannotBeWrittenIsSaidWithItsReason()
    {
        store.RefuseWith = "The disk is full.";

        Assert.Equal(ExitCode.Io, Run(person.Types("save a.yaml").Types("release")));
        Assert.Equal(["a.yaml", "The disk is full."], narrator.The(SessionMessageKeys.NotSaved).Arguments);
    }

    /// <summary>The virtual drive is the one a person has just been looking at, and what is saved on it goes away with it.</summary>
    [Theory]
    [InlineData("T:/a.yaml", true)]
    [InlineData("t:a.yaml", true)]
    [InlineData("C:/T/a.yaml", false)]
    [InlineData("a.yaml", false)]
    public void AScenarioIsNotSavedOnTheDeviceItself(string path, bool refused)
    {
        ExitCode code = Run(person.Types($"save {path}").Types("release"));

        Assert.Equal(refused ? ExitCode.Io : ExitCode.Ok, code);
        Assert.Equal(refused, narrator.Said(SessionMessageKeys.NotSavedOnTheDevice));
        Assert.Equal(!refused, narrator.Said(SessionMessageKeys.SavedWithoutFaults));
    }

    /// <summary>A window asks before it lets a device go, and says more when there is something to lose.</summary>
    [Fact]
    public void FaultsAreUnsavedUntilAScenarioHoldsThem()
    {
        _ = Run(person.Types("status").Types("latency delayMs=5").Types("save a.yaml").Types("write-error").Types("healthy").Types("save b.yaml").Types("release"));

        Assert.Equal([false, true, false, true, true, false], shown.Select(state => (state.RequestsDone, state.HasUnsavedFaults)).Distinct().Where(seen => seen.RequestsDone > 0).Select(seen => seen.HasUnsavedFaults).Take(6));
    }

    /// <summary>The reason stands beside what was asked until the next request, and no longer.</summary>
    [Fact]
    public void ARefusedRequestLeavesItsReasonUntilTheNextOne()
    {
        store.RefuseWith = "The disk is full.";

        _ = Run(person.Types("save a.yaml").Types("status").Types("release"));

        Assert.Equal(SessionMessageKeys.NotSaved, Assert.Single(shown.Last(state => state.RequestsDone == 1).Trouble).Key);
        Assert.Empty(shown.Last(state => state.RequestsDone == 2).Trouble);
    }

    [Fact]
    public void AReleaseThatFailedDecidesTheCode()
    {
        executor.ReleaseWith = () => ReleaseOutcome.Failed("error.device.stillAttached", ExitCode.Io);

        Assert.Equal(ExitCode.Io, Run(person.Types("write-eror").Types("release")));
        Assert.False(narrator.Said(SessionMessageKeys.DeviceReleased));
    }

    [Fact]
    public void TheEndOfTheInputEndsTheSession()
    {
        Assert.Equal(ExitCode.Ok, Run(person.Types("status")));

        log.RequireInOrder("say:" + SessionMessageKeys.InputEnded, "executor:release", "say:" + SessionMessageKeys.DeviceReleased);
    }

    [Fact]
    public void ARequestToStopEndsTheSessionAndDecidesTheCode()
    {
        person.Types("write-error seconds=9").Meanwhile(() => interruption.Request(InterruptionSource.Person)).Types("healthy");

        Assert.Equal(ExitCode.Interrupted, Run(person));

        Assert.False(log.Saw("executor:make-healthy"));
        Assert.True(narrator.Said(SessionMessageKeys.StillWaiting));
        Assert.True(executor.WasReleased);
    }

    [Fact]
    public void ARequestToStopDuringCreationOnlyTakesTheDeviceAway()
    {
        executor.DuringCreate = () => interruption.Request(InterruptionSource.Person);

        Assert.Equal(ExitCode.Interrupted, Run(person.Types("write-error")));

        Assert.Empty(executor.SwitchedOn);
        Assert.False(narrator.Said(SessionMessageKeys.DeviceReady));
        Assert.True(executor.WasReleased);
    }

    [Fact]
    public void AFailureOfWhoeverShowsTheStateLeavesNoDeviceBehind()
    {
        Assert.Throws<InvalidTimeZoneException>(() =>
            Session().Run(Stick, person.Types("release"), _ => throw new InvalidTimeZoneException()));

        Assert.True(executor.WasReleased);
        Assert.True(executor.WasDisposed);
    }

    [Fact]
    public void ADeviceWithAPropertyMissingIsNotCreated()
    {
        Assert.Equal(ExitCode.Config, Session().Run(Stick with { SizeBytes = null }, person));
        Assert.False(executor.WasCreated);
    }

    private ExitCode Run(ISessionInbox inbox) => Session().Run(Stick, inbox, shown.Add);

    private ManualSession Session() => new(
        narrator, interruption, executor.Factory(), new SessionInstruments(new ScriptedRunLock(log), time, store, new ScriptedWatcher(log)));
}
