using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Which sentence a proof earns, and which sentences it must never be given.
/// </summary>
/// <remarks>
/// 🔴 THIS FILE EXISTS BECAUSE A RUN ON THE MEASUREMENT MACHINE PRINTED A FALSE
/// SENTENCE ON 2026-09-07, WITH EVERY TEST GREEN. A proven latency was described as
/// "the same write that succeeded before the injection was refused after it, with error
/// code 0". Nothing was refused - the write succeeded, late, which is the entire fault.
///
/// ⚠️ THE CONDITION THAT PRODUCED IT WAS NOT WRONG, IT WAS EXHAUSTED. It asked whether
/// the proof rested on reading the medium back, which separated the two faults that
/// existed at the time. The third fault did not make it fail; it made it keep answering,
/// with the wrong half. **A two way split reads like a decision for exactly as long as
/// there are two cases.**
///
/// Nothing could redden, because the sentence is only produced after a real device has
/// been created - the failure mode ADR-43 named. So the choice moved into the core and
/// this file asks it without a device.
///
/// 🔴 EVERY TEST HERE ASSERTS WHAT IS **NOT** SAID AS WELL AS WHAT IS. A test that only
/// checked the right key would have passed on the broken code for two of the three
/// shapes, which is how this survived in the first place.
/// </remarks>
public sealed class ProofNarrationKeysTests
{
    private static FaultProof Armed(ProofEvidence evidence, bool provoked) =>
        new(
            "some-fault",
            AnyFaultRequested: true,
            Armed: true,
            provoked,
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 0,
            evidence);

    [Fact]
    public void ARefusalProvenEarnsTheSentenceAboutAnErrorCode()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Refusal, provoked: true));

        Assert.Equal(ProofNarrationKeys.ProvenByRefusal, key);
    }

    [Fact]
    public void ContentProvenEarnsTheSentenceAboutBytes()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Content, provoked: true));

        Assert.Equal(ProofNarrationKeys.ProvenByContent, key);
        Assert.NotEqual(ProofNarrationKeys.ProvenByRefusal, key);
    }

    /// <summary>
    /// 🔴 THE ONE THAT WAS WRONG ON HARDWARE.
    /// </summary>
    [Fact]
    public void ADelayProvenEarnsTheSentenceAboutWaiting()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Delay, provoked: true));

        Assert.Equal(ProofNarrationKeys.ProvenByDelay, key);

        // The two it must never borrow. Saying "was refused" about this fault is false,
        // and saying "returned bytes other than the stored ones" is false as well.
        Assert.NotEqual(ProofNarrationKeys.ProvenByRefusal, key);
        Assert.NotEqual(ProofNarrationKeys.ProvenByContent, key);
    }

    [Fact]
    public void ADelayThatNeverBitEarnsItsOwnFailureSentence()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Delay, provoked: false));

        Assert.Equal(ProofNarrationKeys.ArmedButNothingWasDelayed, key);

        // "The device accepted a write anyway" is true of EVERY latency run, including
        // the ones where the fault worked perfectly, so it says nothing here.
        Assert.NotEqual(ProofNarrationKeys.ArmedButNotProvoked, key);
        Assert.NotEqual(ProofNarrationKeys.ArmedButContentUnchanged, key);
    }

    [Fact]
    public void ContentThatNeverBitEarnsTheSentenceAboutUnchangedBytes()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Content, provoked: false));

        Assert.Equal(ProofNarrationKeys.ArmedButContentUnchanged, key);
        Assert.NotEqual(ProofNarrationKeys.ArmedButNotProvoked, key);
    }

    [Fact]
    public void ARefusalThatNeverBitEarnsTheSentenceAboutAnAcceptedWrite()
    {
        string? key = ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Refusal, provoked: false));

        Assert.Equal(ProofNarrationKeys.ArmedButNotProvoked, key);
    }

    /// <summary>
    /// A fault that was never armed is told nothing here, and that is a real answer.
    /// </summary>
    /// <remarks>
    /// It has already been told why, by name, one message per reason. Adding "the device
    /// accepted a write anyway" on top would describe an injection that never happened.
    /// </remarks>
    [Fact]
    public void AProofThatWasNeverArmedEarnsNoSentenceAtAll()
    {
        FaultProof refused = FaultProof.AskedAndFailed("some-fault");

        Assert.Null(ProofNarrationKeys.KeyFor(refused));
        Assert.Null(ProofNarrationKeys.KeyFor(FaultProof.NothingAsked()));
    }

    /// <summary>
    /// 🔴 SIX DISTINCT SENTENCES, NOT FIVE. Held as a set so that two shapes collapsing
    /// onto one key reddens here rather than on somebody's machine.
    /// </summary>
    /// <remarks>
    /// This is the assertion the original defect would have failed: a Delay proof and a
    /// Refusal proof both returned the same key, and every other check in this file
    /// would still have been satisfiable one test at a time.
    /// </remarks>
    [Fact]
    public void EveryShapeOfEvidenceHasItsOwnPairOfSentences()
    {
        string?[] keys =
        [
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Refusal, provoked: true)),
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Refusal, provoked: false)),
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Content, provoked: true)),
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Content, provoked: false)),
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Delay, provoked: true)),
            ProofNarrationKeys.KeyFor(Armed(ProofEvidence.Delay, provoked: false)),
        ];

        int distinct = keys.Distinct(StringComparer.Ordinal).Count();

        Assert.True(
            distinct == 6,
            $"Six shapes of finding share {distinct} sentences: {string.Join(", ", keys)}");
    }

    /// <summary>Which shape of evidence each fault leaves behind.</summary>
    /// <remarks>
    /// ⚠️ TWO FAULTS SHARE A SHAPE ON PURPOSE, so this is not a copy of the fault set.
    /// write-error and write-protect are both proven by an operation coming back refused;
    /// they differ in the CODE the application receives, which is the report's business
    /// rather than this sentence's.
    /// </remarks>
    [Fact]
    public void EachFaultLeavesTheShapeOfEvidenceItsMechanismProduces()
    {
        Assert.Equal(ProofEvidence.Refusal, FaultProof.EvidenceFor(FaultKind.WriteError));
        Assert.Equal(ProofEvidence.Refusal, FaultProof.EvidenceFor(FaultKind.WriteProtect));
        Assert.Equal(ProofEvidence.Content, FaultProof.EvidenceFor(FaultKind.SilentCorruption));
        Assert.Equal(ProofEvidence.Delay, FaultProof.EvidenceFor(FaultKind.Latency));
        Assert.Equal(ProofEvidence.None, FaultProof.EvidenceFor(FaultKind.None));
    }

    /// <summary>The delay proof carries its own count, and says it was proven by it.</summary>
    [Fact]
    public void ADelayProofCarriesTheCountThatProvesIt()
    {
        FaultProof proven = FaultProof.FromDelayedOperations("latency", delayedOperations: 3);
        FaultProof empty = FaultProof.FromDelayedOperations("latency", delayedOperations: 0);

        Assert.Equal(ProofEvidence.Delay, proven.Evidence);
        Assert.Equal(3, proven.DelayedOperations);
        Assert.True(proven.Provoked);

        Assert.False(empty.Provoked);
        Assert.Equal(0, empty.DelayedOperations);

        // The route is NotNeeded, so a delay proof never earns "could not be evaluated"
        // for a read nobody ever owed.
        Assert.False(proven.RestsOnReading);
    }
}
