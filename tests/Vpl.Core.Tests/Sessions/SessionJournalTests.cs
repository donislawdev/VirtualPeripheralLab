using Vpl.Core.Devices;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Core.Tests.Sessions;

/// <summary>The byte counts a session hands to a scenario - ADR-78 point 9.</summary>
public sealed class SessionJournalTests
{
    private const long Ready = 1000;

    private static readonly FaultByHand Error = Fault(FaultNames.WriteError, FaultKind.WriteError);

    private static readonly FaultByHand Protect = Fault(FaultNames.WriteProtect, FaultKind.WriteProtect);

    private static readonly FaultByHand Corruption = Fault(FaultNames.SilentCorruption, FaultKind.SilentCorruption);

    private readonly SessionJournal journal = new(Ready);

    [Fact]
    public void AFaultBeforeAnythingIsWrittenActsFromTheStart()
    {
        this.journal.TookEffect(Error, Ready);

        Assert.Equal(new SessionStep(Error, 0), Assert.Single(this.journal.Steps));
    }

    [Fact]
    public void AFaultAfterWritingWaitsForTheSameAmountOnTopOfTheMaking()
    {
        this.journal.TookEffect(Error, Ready + 500);

        Assert.Equal(Ready + 500, Assert.Single(this.journal.Steps).ThresholdBytes);
    }

    [Fact]
    public void WhatWasWrittenBeforeTheDeviceWasHealthyAgainDoesNotCount()
    {
        this.journal.TookEffect(Error, Ready + 500);
        this.journal.MadeHealthy(Ready + 700);
        this.journal.TookEffect(Corruption, Ready + 900);

        Assert.Equal(new SessionStep(Corruption, Ready + 200), Assert.Single(this.journal.Steps));
        Assert.Equal(1, this.journal.LeftOut);
    }

    /// <summary>A person sees what the fault did, repairs the device, and only then saves.</summary>
    [Fact]
    public void ARepairKeepsTheFaultsUntilAnotherOneTakesEffect()
    {
        this.journal.TookEffect(Error, Ready + 500);
        this.journal.MadeHealthy(Ready + 700);
        this.journal.AnotherWasAskedFor(Ready + 900);
        this.journal.MadeHealthy(Ready + 1000);

        Assert.Equal(new SessionStep(Error, Ready + 500), Assert.Single(this.journal.Steps));
        Assert.True(this.journal.EndsWithARepair);
        Assert.Equal(0, this.journal.LeftOut);
        Assert.Equal(1, this.journal.NumberOfTheNext(Ready + 1200));

        this.journal.TookEffect(Protect, Ready + 1200);

        Assert.Equal(new SessionStep(Protect, Ready + 200), Assert.Single(this.journal.Steps));
        Assert.False(this.journal.EndsWithARepair);
        Assert.Equal(1, this.journal.LeftOut);
    }

    [Fact]
    public void ARepairOfADeviceNothingWasWrongWithIsNotInTheFile()
    {
        this.journal.MadeHealthy(Ready + 700);

        Assert.False(this.journal.EndsWithARepair);
    }

    [Fact]
    public void OfTwoFaultsWithNothingWrittenBetweenOnlyTheSecondIsKept()
    {
        this.journal.TookEffect(Error, Ready + 500);
        Assert.Equal(1, this.journal.NumberOfTheNext(Ready + 500));
        this.journal.TookEffect(Corruption, Ready + 500);

        Assert.Equal(new SessionStep(Corruption, Ready + 500), Assert.Single(this.journal.Steps));
        Assert.Equal(0, this.journal.LeftOut);
        Assert.Equal(2, this.journal.NumberOfTheNext(Ready + 501));
    }

    /// <summary>
    /// The effect is undone when the next fault is asked for, and the new one may wait for its bytes after that.
    /// Counted from the moment it took effect, it would act from the start of the saved scenario.
    /// </summary>
    [Fact]
    public void AFaultAfterAProtectedMediumCountsFromTheMomentItWasAskedFor()
    {
        this.journal.TookEffect(Protect, Ready + 500);
        this.journal.AnotherWasAskedFor(Ready + 500);
        this.journal.TookEffect(Error, Ready + 550);

        Assert.Equal(new SessionStep(Error, Ready + 50), Assert.Single(this.journal.Steps));
        Assert.Equal(1, this.journal.LeftOut);
    }

    [Fact]
    public void AFaultAfterOneThatLetsOthersFollowKeepsBoth()
    {
        this.journal.TookEffect(Error, Ready + 500);
        this.journal.AnotherWasAskedFor(Ready + 600);
        this.journal.TookEffect(Protect, Ready + 600);

        Assert.Equal([Ready + 500, Ready + 600], this.journal.Steps.Select(step => step.ThresholdBytes));
    }

    private static FaultByHand Fault(string name, FaultKind kind) =>
        new(name, kind, FaultParameters.None, FaultFrequency.Always, FaultMoment.Now);
}
