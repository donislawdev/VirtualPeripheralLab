using Vpl.Core;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// What exit code a fault proof earns.
/// </summary>
/// <remarks>
/// 🔴 THIS FILE EXISTS BECAUSE OF A DEFECT FOUND ON HARDWARE, not from review. The
/// first version asked whether the fault had been ARMED, so a run refused before
/// arming - a device with no writable range, or a fault this version cannot inject -
/// printed "the fault was not injected" and then exited 0. The prose was right and
/// the exit code said success, which is what a pipeline reads.
///
/// It was reachable only on the test machine, so nothing guarded it. Moving the
/// verdict into the core is what makes these four assertions possible at all.
/// </remarks>
public sealed class FaultProofTests
{
    [Fact]
    public void AskingForNothingEarnsSuccess()
    {
        // Silence about a fault nobody requested is not an incomplete result.
        Assert.Equal(ExitCode.Ok, FaultProof.NothingAsked().Verdict);
    }

    [Fact]
    public void AskedAndRefusedBeforeArmingStillProvesNothing()
    {
        // 🔴 THE REGRESSION. Armed is false here, and the run must NOT be a success.
        FaultProof proof = FaultProof.AskedAndFailed("write-error");

        Assert.False(proof.Armed);
        Assert.Equal(ExitCode.FaultNotInjected, proof.Verdict);
    }

    [Fact]
    public void ArmedAndIgnoredByTheDeviceProvesNothing()
    {
        // The device accepted a write after the injection, so the fault never reached
        // the medium whatever the arming call returned.
        var proof = new FaultProof(
            "write-error",
            AnyFaultRequested: true,
            Armed: true,
            Provoked: false,
            RefusedOperations: 0,
            DeliveredErrorCode: 0);

        Assert.Equal(ExitCode.FaultNotInjected, proof.Verdict);
    }

    [Fact]
    public void AFaultThatActuallyRefusedAWriteEarnsSuccess()
    {
        var proof = new FaultProof(
            "write-error",
            AnyFaultRequested: true,
            Armed: true,
            Provoked: true,
            RefusedOperations: 5,
            DeliveredErrorCode: 1117);

        Assert.Equal(ExitCode.Ok, proof.Verdict);
    }

    [Fact]
    public void TheVerdictIgnoresArmingAndAsksOnlyWhetherItWasProven()
    {
        // Pins the shape of the question rather than one answer. A proof marked as
        // provoked earns success even with arming unset, because provoking IS the
        // evidence - and the reverse pairing is the defect this file guards.
        var oddPair = new FaultProof(
            "write-error",
            AnyFaultRequested: true,
            Armed: false,
            Provoked: true,
            RefusedOperations: 1,
            DeliveredErrorCode: 1117);

        Assert.Equal(ExitCode.Ok, oddPair.Verdict);
    }
}
