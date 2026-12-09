using System.Runtime.Versioning;
using Vpl.Adapters.Observation;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Observation.Tests;

/// <summary>The run lock on a real system mutex, under a name no real run uses.</summary>
/// <remarks>
/// Each test makes its own name in the Local namespace, so the tests neither need administrator
/// rights nor can meet the product's Global lock. What they cannot show is the Global namespace
/// itself and a second process - those are proved on the test machine with two real runs.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class MachineRunLockTests
{
    private static MachineRunLock LockNamed(string name) => new(name, () => true);

    private static string FreshName() => @"Local\VplRunLockTest." + Guid.NewGuid().ToString("N");

    [Fact]
    public void ASecondTakerIsRefusedUntilTheFirstLetsGo()
    {
        string name = FreshName();

        RunLockTaking first = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, first.Answer);

        RunLockTaking second = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.HeldByAnotherRun, second.Answer);
        Assert.False(second.MayGoOn);

        first.Hold!.Dispose();

        RunLockTaking third = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, third.Answer);
        third.Hold!.Dispose();
    }

    /// <summary>
    /// The window that creates a device lets the lock go from another thread than the one that took
    /// it. A mutex belongs to its owner thread, so this is the case the owner thread exists for.
    /// </summary>
    [Fact]
    public async Task ALockTakenOnOneThreadIsLetGoFromAnother()
    {
        string name = FreshName();
        RunLockTaking taken = await Task.Run(() => LockNamed(name).TryTake(), TestContext.Current.CancellationToken);
        Assert.Equal(RunLockAnswer.Taken, taken.Answer);

        await Task.Run(() => taken.Hold!.Dispose(), TestContext.Current.CancellationToken);

        RunLockTaking again = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, again.Answer);
        again.Hold!.Dispose();
    }

    [Fact]
    public void LettingGoTwiceDoesNothingTheSecondTime()
    {
        string name = FreshName();
        RunLockTaking taken = LockNamed(name).TryTake();

        taken.Hold!.Dispose();
        taken.Hold.Dispose();

        RunLockTaking again = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, again.Answer);
        again.Hold!.Dispose();
    }

    /// <summary>
    /// Asking keeps nothing - OBS-118: a run asks before it shows the command and takes the lock
    /// only before the device. A question must neither hold the lock nor miss a run that does.
    /// </summary>
    [Fact]
    public void AQuestionKeepsNothingAndSeesARunThatHoldsTheLock()
    {
        string name = FreshName();

        Assert.Equal(RunLockAnswer.Taken, LockNamed(name).Ask().Answer);

        RunLockTaking taken = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, taken.Answer);

        try
        {
            RunLockTaking asked = LockNamed(name).Ask();
            Assert.Equal(RunLockAnswer.HeldByAnotherRun, asked.Answer);
            Assert.False(asked.MayGoOn);
        }
        finally
        {
            taken.Hold!.Dispose();
        }
    }

    /// <summary>
    /// A run that ended while holding the lock - killed, or the power gone - costs the next run
    /// nothing: the system hands over a mutex whose owner died.
    /// </summary>
    [Fact]
    public void ALockWhoseHolderDiedIsTaken()
    {
        string name = FreshName();

        // A thread that takes the mutex and ends without letting go, which is what a killed
        // process leaves behind. The mutex outlives the thread because this test holds a handle.
        using var abandoned = new Mutex(false, name);
        var dying = new Thread(() => abandoned.WaitOne());
        dying.Start();
        dying.Join();

        RunLockTaking taken = LockNamed(name).TryTake();

        Assert.Equal(RunLockAnswer.Taken, taken.Answer);
        taken.Hold!.Dispose();
    }

    /// <summary>
    /// Without administrator rights no device can be created, so the lock is not asked for at all
    /// and the executor's own sentence about the rights is the one a person sees.
    /// </summary>
    [Fact]
    public void WithoutTheRightsToCreateADeviceTheLockIsNotNeededAndNotTaken()
    {
        string name = FreshName();

        RunLockTaking notNeeded = new MachineRunLock(name, () => false).TryTake();
        Assert.Equal(RunLockAnswer.NotNeeded, notNeeded.Answer);
        Assert.True(notNeeded.MayGoOn);

        // Nothing was taken under the name: a real taker gets it.
        RunLockTaking real = LockNamed(name).TryTake();
        Assert.Equal(RunLockAnswer.Taken, real.Answer);
        real.Hold!.Dispose();
        notNeeded.Hold!.Dispose();
    }

    /// <summary>
    /// A name the system will not give a mutex is not "another run": it is a question the system
    /// refused, and its own words go with the answer.
    /// </summary>
    [Fact]
    public void ANameHeldByAnObjectOfAnotherKindIsAQuestionTheSystemRefused()
    {
        string name = FreshName();
        using var squatter = new EventWaitHandle(false, EventResetMode.ManualReset, name);

        RunLockTaking taking = LockNamed(name).TryTake();

        Assert.Equal(RunLockAnswer.CouldNotAsk, taking.Answer);
        Assert.False(taking.MayGoOn);
        Assert.NotEmpty(taking.Detail);
    }
}
