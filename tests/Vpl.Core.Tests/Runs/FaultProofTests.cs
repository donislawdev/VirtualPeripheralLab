using Vpl.Core;
using Vpl.Core.Devices;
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
            DeliveredErrorCode: 0,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 512);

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
            DeliveredErrorCode: 1117,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 512);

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
            DeliveredErrorCode: 1117,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 512);

        Assert.Equal(ExitCode.Ok, oddPair.Verdict);
    }

    [Fact]
    public void ContentThatCameBackUnchangedProvesNothing()
    {
        var written = new byte[] { 1, 2, 3, 4 };

        FaultProof proof = FaultProof.FromContentComparison(
            "silent-corruption", written, written, ReadPath.DeviceDirect, offset: 8192);

        Assert.Equal(0, proof.DifferingBytes);
        Assert.False(proof.Provoked);
        Assert.Equal(ExitCode.FaultNotInjected, proof.Verdict);
    }

    [Fact]
    public void ContentThatCameBackAlteredIsTheProof()
    {
        FaultProof proof = FaultProof.FromContentComparison(
            "silent-corruption",
            new byte[] { 1, 2, 3, 4 },
            new byte[] { 1, 0xFD, 3, 0xFB },
            ReadPath.DeviceDirect,
            offset: 8192);

        Assert.Equal(2, proof.DifferingBytes);
        Assert.True(proof.Provoked);
        Assert.Equal(ExitCode.Ok, proof.Verdict);

        // Where it happened travels with the finding. The rule that will judge this
        // fault is required to carry the offset and length of the corruption.
        Assert.Equal(8192, proof.ProofOffset);
        Assert.Equal(4, proof.ProofLength);
    }

    [Fact]
    public void AShortReadCountsAsDifferenceRatherThanAsAMatchOnTheOverlap()
    {
        // Truncation is half of what this product exists to catch. Comparing only the
        // shared prefix would call a device that returned two of four bytes intact.
        FaultProof proof = FaultProof.FromContentComparison(
            "silent-corruption",
            new byte[] { 1, 2, 3, 4 },
            new byte[] { 1, 2 },
            ReadPath.DeviceDirect,
            offset: 0);

        Assert.Equal(2, proof.DifferingBytes);
        Assert.True(proof.Provoked);
    }

    /// <summary>
    /// 🔴 The third exit. A route the cache may have served is BLOCKED, never a pass
    /// and never a failure.
    /// </summary>
    /// <remarks>
    /// Measured on our own device: the same content read through the file system showed
    /// 0 differing bytes and through a raw unbuffered read showed 8. So a run that
    /// cannot say its read reached the medium has not measured the device, and saying
    /// either "intact" or "not injected" about it would be inventing a finding.
    ///
    /// The differing count here is deliberately POSITIVE. A version that only blocked
    /// when the bytes matched would pass every run where the cache happened to miss,
    /// which is the same guard with the teeth removed.
    /// </remarks>
    [Fact]
    public void AReadThatMayHaveComeFromTheCacheIsNotEvaluableEvenWhenBytesDiffer()
    {
        FaultProof proof = FaultProof.FromContentComparison(
            "silent-corruption",
            new byte[] { 1, 2, 3, 4 },
            new byte[] { 0xFE, 0xFD, 0xFC, 0xFB },
            ReadPath.SystemBuffered,
            offset: 0);

        Assert.True(proof.Provoked);
        Assert.Equal(ExitCode.NotEvaluable, proof.Verdict);
    }

    [Fact]
    public void AProofThatRestsOnAReadThatNeverHappenedIsNotEvaluable()
    {
        var proof = new FaultProof(
            "silent-corruption",
            AnyFaultRequested: true,
            Armed: true,
            Provoked: false,
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            ReadPath.Missing,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 512);

        // Blocked rather than "the fault did not bite". The device was never asked the
        // question this proof rests on, so it owes no answer.
        Assert.Equal(ExitCode.NotEvaluable, proof.Verdict);
    }

    /// <summary>
    /// A route of NotNeeded does NOT block, which is the half of the rule that is easy
    /// to break while making the other half stricter.
    /// </summary>
    /// <remarks>
    /// write-error owes no verifying read - its evidence is the delivered error code.
    /// A version that treated every route other than DeviceDirect as blocked would send
    /// every successful write-error run to exit 11, and it would look like caution.
    /// </remarks>
    [Fact]
    public void AFaultProvenWithoutAnyReadStillEarnsSuccess()
    {
        var proof = new FaultProof(
            "write-error",
            AnyFaultRequested: true,
            Armed: true,
            Provoked: true,
            RefusedOperations: 5,
            DeliveredErrorCode: 1117,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 512);

        Assert.False(proof.RestsOnReading);
        Assert.Equal(ExitCode.Ok, proof.Verdict);
    }

    [Fact]
    public void AskingForNothingIsNotBlockedByAMissingRead()
    {
        // No fault was requested, so no read is owed and none is missing. The empty
        // state must not leak into the blocked pile.
        Assert.False(FaultProof.NothingAsked().RestsOnReading);
        Assert.Equal(ExitCode.Ok, FaultProof.NothingAsked().Verdict);
    }
}
