using Vpl.Application.Narration;
using Vpl.Application.Tests;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// The create screen's custody of its one device, without a window and without a device.
/// </summary>
/// <remarks>
/// 🔴 THE SEQUENCE THAT LEFT A PHANTOM DISK IS A TEST HERE - OBS-77. Create, close with
/// leftovers to read, press create again, close: the window used to let the second device
/// go unreleased. With the custody the second press is refused, because a window that has
/// released is Spent - the owner's decision of 2026-10-27.
///
/// ⚠️ THESE TESTS TOUCH THE PROCESS WIDE LAST RESORT, so they share a collection with every
/// other class that does, and run one after another. Each one starts and ends with nothing
/// registered.
/// </remarks>
[Collection(UseCaseCollection.Name)]
public sealed class DeviceCustodyTests : IDisposable
{
    private static readonly DeviceProperties Complete = new()
    {
        SizeBytes = 64L * 1024 * 1024,
        SectorSize = SectorSizeKind.Native512,
        Removable = true,
    };

    private static readonly DeviceProperties Incomplete = new() { SizeBytes = 64L * 1024 * 1024 };

    private static readonly IReadOnlyList<string> TwoLeftovers =
        ["device.targetEntryRemains", "device.initiatorServiceLeftRunning"];

    public DeviceCustodyTests() => LastResort.Forget();

    public void Dispose() => LastResort.Forget();

    [Fact]
    public void AWindowHoldingNothingMayCreateACompleteScenarioAndCloseAtOnce()
    {
        var custody = new DeviceCustody(Bracket);

        Assert.Equal(CustodyPhase.Idle, custody.Phase);
        Assert.True(custody.CanCreate(Complete));
        Assert.False(custody.CanCreate(Incomplete));
        Assert.False(custody.CanCreate(null));
        Assert.True(custody.CanLoad);
        Assert.False(custody.IsWorking);
        Assert.Equal("scenario.status", custody.StatusKey("scenario.status"));
        Assert.Null(custody.WorkingKey);
        Assert.Equal(CloseAnswer.LetThrough, custody.AnswerClose());
        Assert.Null(custody.Release());
        Assert.False(LastResort.IsHoldingSomething);
    }

    [Fact]
    public void WhileCreatingNothingElseMayStartAndACloseIsRefusedByName()
    {
        var custody = new DeviceCustody(Bracket);

        Assert.True(custody.TryBeginCreating());
        Assert.False(custody.TryBeginCreating());

        Assert.False(custody.CanCreate(Complete));
        Assert.False(custody.CanLoad);
        Assert.True(custody.IsWorking);
        Assert.Equal(UiStrings.CreateWorking, custody.StatusKey("scenario.status"));
        Assert.Equal(CloseAnswer.RefuseWhileWorking, custody.AnswerClose());
        Assert.Equal(UiStrings.CreateWorking, custody.WorkingKey);
        Assert.Equal(CustodyPhase.Creating, custody.Phase);
    }

    [Fact]
    public void ACreationThatProducedNothingHoldsNothingAndMayBeTriedAgain()
    {
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();

        custody.CreationEnded();

        Assert.Equal(CustodyPhase.Idle, custody.Phase);
        Assert.False(LastResort.IsHoldingSomething);
        Assert.True(custody.CanCreate(Complete));
        Assert.True(custody.TryBeginCreating());
    }

    [Fact]
    public void ADeviceIsProtectedTheMomentItIsHeldAndTheButtonsSaySo()
    {
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();

        custody.Hold(() => ReleaseOutcome.Success(TwoLeftovers));

        Assert.Equal(CustodyPhase.Holding, custody.Phase);
        Assert.True(LastResort.IsHoldingSomething);
        Assert.False(custody.CanCreate(Complete));
        Assert.False(custody.CanLoad);
        Assert.False(custody.IsWorking);
        Assert.Equal(UiStrings.CreateHolding, custody.StatusKey("scenario.status"));
    }

    [Fact]
    public void AClosePutsTheDeviceDownFirstAndASecondCloseMeanwhileIsRefused()
    {
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        custody.Hold(() => ReleaseOutcome.Success(TwoLeftovers));

        Assert.Equal(CloseAnswer.ReleaseFirst, custody.AnswerClose());
        Assert.Equal(CustodyPhase.Releasing, custody.Phase);
        Assert.Equal(CloseAnswer.RefuseWhileWorking, custody.AnswerClose());
        Assert.Equal(UiStrings.ReleaseWorking, custody.WorkingKey);
        Assert.Equal(UiStrings.ReleaseWorking, custody.StatusKey("scenario.status"));
    }

    /// <summary>🔴 OBS-77, as the steps a person takes.</summary>
    [Fact]
    public void TheSecondDeviceThatUsedToCloseUnreleasedCannotBeMadeAtAll()
    {
        int releases = 0;
        var custody = new DeviceCustody(Bracket);

        custody.TryBeginCreating();
        custody.Hold(() =>
        {
            releases++;
            return ReleaseOutcome.Success(TwoLeftovers);
        });

        Assert.Equal(CloseAnswer.ReleaseFirst, custody.AnswerClose());
        ReleaseReport report = custody.Release()!;

        // The window stays open, because there is always something to read.
        Assert.False(report.NothingToRead);
        Assert.Equal(CustodyPhase.Spent, custody.Phase);

        // The press that used to make the second device.
        Assert.False(custody.CanCreate(Complete));
        Assert.False(custody.TryBeginCreating());
        Assert.False(custody.CanLoad);
        Assert.Equal(UiStrings.CreateSpent, custody.StatusKey("scenario.status"));

        // And the close that used to let it go unreleased now has nothing to let go.
        Assert.Equal(CloseAnswer.LetThrough, custody.AnswerClose());
        Assert.False(LastResort.IsHoldingSomething);
        Assert.Equal(1, releases);
    }

    [Fact]
    public void AReleaseWithNothingLeftBehindHasNothingToRead()
    {
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() => ReleaseOutcome.Success());

        ReleaseReport report = custody.Release()!;

        Assert.True(report.NothingToRead);
        Assert.Equal([UiStrings.ReleaseSucceeded], report.LineKeys);
    }

    /// <summary>ADR-68: a device that had to be pulled out is worth a sentence although it is gone.</summary>
    [Fact]
    public void ADeviceThatWasPulledOutIsSaidWithTheProgramThatHeldIt()
    {
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() => ReleaseOutcome.Success() with { SurpriseRemoval = new SurpriseRemoval("Taskmgr.exe") });

        ReleaseReport report = custody.Release()!;

        Assert.True(report.Succeeded);
        Assert.False(report.NothingToRead);
        NarratorLine said = Assert.Single(report.HowItWent);
        Assert.Equal(RunMessageKeys.SurpriseRemoval, said.Key);
        Assert.Contains("Taskmgr.exe", Assert.IsType<string>(Assert.Single(said.Arguments)), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedReleaseIsShownOnceAndNeverTriedAgain()
    {
        int releases = 0;
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() =>
        {
            releases++;
            return ReleaseOutcome.Failed(
                "error.device.stillAttachedAfterRelease",
                ExitCode.Runtime,
                ["error.device.stillAttachedAfterRelease", "device.targetEntryRemains"]);
        });

        ReleaseReport first = custody.Release()!;
        ReleaseReport second = custody.Release()!;

        Assert.False(first.Succeeded);
        Assert.False(first.NothingToRead);

        // Said once, by the residue, rather than once there and once again here.
        Assert.Equal([UiStrings.ReleaseFailed], first.LineKeys);

        Assert.Equal(CustodyPhase.Spent, custody.Phase);
        Assert.Equal(CloseAnswer.LetThrough, custody.AnswerClose());
        Assert.Equivalent(first, second, strict: true);
        Assert.Equal(1, releases);
    }

    [Fact]
    public void AReasonTheResidueDoesNotNameIsSaidBesideTheFailure()
    {
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() => ReleaseOutcome.Failed("error.some.reason", ExitCode.Runtime));

        ReleaseReport report = custody.Release()!;

        Assert.Equal([UiStrings.ReleaseFailed, "error.some.reason"], report.LineKeys);
    }

    [Fact]
    public void AReleaseThatThrewBecomesAFailureCarryingTheExceptionsWords()
    {
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() => throw new InvalidOperationException("the session vanished"));

        ReleaseReport report = custody.Release()!;

        Assert.False(report.Succeeded);
        Assert.Contains("the session vanished", report.FailureDetail, StringComparison.Ordinal);
        Assert.Contains(RunMessageKeys.ReleaseThrew, report.ResidueKeys);
        Assert.False(report.NothingToRead);
        Assert.Equal(CustodyPhase.Spent, custody.Phase);
    }

    [Fact]
    public void ALateFailureDoesNotLetGoOfADeviceAlreadyHeld()
    {
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        custody.Hold(() => ReleaseOutcome.Success());

        custody.CreationEnded();

        Assert.Equal(CustodyPhase.Holding, custody.Phase);
        Assert.True(LastResort.IsHoldingSomething);
    }

    /// <summary>A device that exists is held, whatever the window believed.</summary>
    [Fact]
    public void HoldingIsTakenEvenWhenTheWindowDidNotThinkItWasCreating()
    {
        var custody = new DeviceCustody(Bracket);

        custody.Hold(() => ReleaseOutcome.Success());

        Assert.Equal(CustodyPhase.Holding, custody.Phase);
        Assert.True(LastResort.IsHoldingSomething);
    }

    [Fact]
    public void TheLastResortReleasesThroughTheCustodyAndSpeaksInSentences()
    {
        var custody = new DeviceCustody(Bracket);
        custody.Hold(() => ReleaseOutcome.Success(TwoLeftovers));

        IReadOnlyList<string> sentences = LastResort.Release();

        Assert.Equal(
            [
                Bracket(NarratorLine.Of(UiStrings.ReleaseSucceeded)),
                Bracket(NarratorLine.Of("device.targetEntryRemains")),
                Bracket(NarratorLine.Of("device.initiatorServiceLeftRunning")),
            ],
            sentences);
        Assert.Equal(CustodyPhase.Spent, custody.Phase);
        Assert.False(LastResort.IsHoldingSomething);
    }

    /// <summary>
    /// 🔴 OBS-83: a failure elsewhere during the ordinary release waits for it rather than
    /// starting a second teardown on the same executor.
    /// </summary>
    [Fact]
    public async Task AFailureElsewhereDuringTheReleaseWaitsForItInsteadOfStartingAnother()
    {
        int releases = 0;
        using var entered = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();

        var custody = new DeviceCustody(Bracket);
        custody.Hold(() =>
        {
            Interlocked.Increment(ref releases);
            entered.Set();
            letGo.Wait(TimeSpan.FromSeconds(10));
            return ReleaseOutcome.Success();
        });

        custody.AnswerClose();
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Task<ReleaseReport?> ordinary = Task.Run(custody.Release, cancel);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), cancel), "The ordinary release never started.");

        Task<IReadOnlyList<string>> lastResort = Task.Run(LastResort.Release, cancel);

        // Given a moment to start a second teardown if it were going to.
        await Task.Delay(200, cancel);
        Assert.False(lastResort.IsCompleted, "The last resort returned before the release it should wait for.");

        letGo.Set();
        ReleaseReport? report = await ordinary;
        IReadOnlyList<string> sentences = await lastResort;

        Assert.Equal(1, releases);
        Assert.True(report!.Succeeded);
        Assert.Equal([Bracket(NarratorLine.Of(UiStrings.ReleaseSucceeded))], sentences);
    }

    /// <summary>The device is held by the time the creation answers, on the thread that made it.</summary>
    /// <remarks>
    /// Between the executor answering and the continuation on the interface thread there used to be a
    /// moment with a device attached and no last resort.
    /// </remarks>
    [Fact]
    public void ACreatedDeviceIsHeldBeforeTheCreationAnswersAndTheRunLockGoesAfterItsRelease()
    {
        var log = new EventLog();
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        using var executor = new FakeExecutor(log);

        DeviceCreationAnswer answer = DeviceCreation.Make(Complete, executor, new ScriptedRunLock(log), custody);

        Assert.True(answer.Created.Succeeded);
        Assert.Null(answer.LockRefused);
        Assert.Equal(CustodyPhase.Holding, custody.Phase);
        Assert.True(LastResort.IsHoldingSomething);
        Assert.Equal(["runLock:take", "executor:create"], log.Events);

        Assert.True(custody.Release()!.Succeeded);
        Assert.Equal(["runLock:take", "executor:create", "executor:release", "runLock:letGo"], log.Events);
    }

    [Fact]
    public void AReleaseThatThrowsStillLetsGoOfTheRunLock()
    {
        var log = new EventLog();
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        using var executor = new FakeExecutor(log) { ReleaseWith = () => throw new InvalidOperationException("no answer") };
        _ = DeviceCreation.Make(Complete, executor, new ScriptedRunLock(log), custody);

        Assert.False(custody.Release()!.Succeeded);
        Assert.Equal(["runLock:take", "executor:create", "executor:release", "runLock:letGo"], log.Events);
    }

    [Fact]
    public void ACreationThatFailedHoldsNothingAndLetsGoOfTheRunLock()
    {
        var log = new EventLog();
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        using var executor = new FakeExecutor(log) { CreateWith = () => CreateOutcome.Failed("device.someReason", ExitCode.Runtime) };

        DeviceCreationAnswer answer = DeviceCreation.Make(Complete, executor, new ScriptedRunLock(log), custody);

        Assert.Equal("device.someReason", answer.Created.MessageKey);
        Assert.Null(answer.LockRefused);
        Assert.Equal(["runLock:take", "executor:create", "runLock:letGo"], log.Events);
        Assert.False(LastResort.IsHoldingSomething);
    }

    [Fact]
    public void ACreationThatThrewHoldsNothingAndLetsGoOfTheRunLock()
    {
        var log = new EventLog();
        var custody = new DeviceCustody(Bracket);
        custody.TryBeginCreating();
        using var executor = new FakeExecutor(log) { CreateWith = () => throw new InvalidOperationException("no answer") };

        Assert.Throws<InvalidOperationException>(
            () => DeviceCreation.Make(Complete, executor, new ScriptedRunLock(log), custody));

        Assert.Equal(["runLock:take", "executor:create", "runLock:letGo"], log.Events);
        Assert.False(LastResort.IsHoldingSomething);
    }

    [Theory]
    [InlineData(RunLockAnswer.HeldByAnotherRun, ApplicationMessageKeys.RunLockHeldByAnotherRun)]
    [InlineData(RunLockAnswer.CouldNotAsk, ApplicationMessageKeys.RunLockUnavailable)]
    public void ARefusedRunLockNeverReachesTheExecutorAndSaysWhy(RunLockAnswer refusal, string expectedKey)
    {
        var log = new EventLog();
        var custody = new DeviceCustody(Bracket);
        using var executor = new FakeExecutor(log);

        DeviceCreationAnswer answer = DeviceCreation.Make(Complete, executor, new ScriptedRunLock(log, refusal), custody);

        Assert.False(answer.Created.Succeeded);
        Assert.Equal(expectedKey, answer.Created.MessageKey);
        Assert.Equal(refusal, answer.LockRefused!.Answer);
        Assert.Equal(["runLock:take"], log.Events);
        Assert.False(LastResort.IsHoldingSomething);
    }

    private static string Bracket(NarratorLine line) => $"<{line.Key}{string.Concat(line.Arguments.Select(argument => "|" + argument))}>";
}
