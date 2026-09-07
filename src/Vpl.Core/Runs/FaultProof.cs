using Vpl.Core.Devices;

namespace Vpl.Core.Runs;

/// <summary>
/// What trying to inject a fault and provoke it produced.
/// </summary>
/// <remarks>
/// 🔴 THREE SEPARATE CLAIMS, and the whole type exists to keep them apart: ASKED is
/// not ARMED, and ARMED is not PROVEN. A run can be asked for a fault it cannot arm,
/// and can arm one the device then ignores. Those are three different findings and a
/// single boolean would collapse them into one sentence.
///
/// In the core rather than beside the command, for the same reason RunOutcome is: it
/// answers "what did this run prove", which is a domain question. Keeping it in the
/// command line project also put it out of reach of tests, and the defect described
/// below was found on hardware because of exactly that.
/// </remarks>
public readonly record struct FaultProof(
    string? FaultName,
    bool AnyFaultRequested,
    bool Armed,
    bool Provoked,
    long RefusedOperations,
    int DeliveredErrorCode,
    ReadPath ProofReadPath,
    int DifferingBytes,
    long ProofOffset,
    long ProofLength)
{
    /// <summary>Whether this fault's proof rests on reading the device back.</summary>
    /// <remarks>
    /// The two faults are proven by different instruments and the report has to say
    /// different sentences about them. write-error is proven by an error code, so it
    /// owes no read; silent-corruption succeeds at everything and can only be proven by
    /// comparing content. Asking the route rather than the fault NAME keeps this from
    /// becoming a second list of faults that has to be kept in step with the first.
    /// </remarks>
    public bool RestsOnReading => ProofReadPath != ReadPath.NotNeeded;

    /// <summary>The scenario asked for no fault at all.</summary>
    public static FaultProof NothingAsked() =>
        new(null, false, false, false, 0, 0, ReadPath.NotNeeded, 0, 0, 0);

    /// <summary>The scenario asked, and this run could not deliver.</summary>
    /// <remarks>
    /// 🔴 SEPARATE FROM NothingAsked, and the separation was paid for on real
    /// hardware. The first version had one empty state for both, so a run asked for a
    /// fault and delivering none exited 0 - printing "the fault was not injected" in
    /// prose while reporting success to anything reading the exit code. Measured on
    /// the test machine 2026-08-30.
    ///
    /// It is the same failure as a release that reported success without checking:
    /// inviolable rule 1 broken by code written to keep it.
    ///
    /// The route is NotNeeded rather than Missing, and the difference decides the exit
    /// code. Missing means "this proof rests on a read and none happened", which earns
    /// blocked. Here the run never reached the point of owing a read at all - it was
    /// refused before arming - and that is a delivered answer: asked, not injected.
    /// Marking it Missing would quietly turn code 12 into code 11 and undo the fix
    /// measured on hardware 2026-08-30.
    /// </remarks>
    public static FaultProof AskedAndFailed(string? faultName) =>
        new(faultName, true, false, false, 0, 0, ReadPath.NotNeeded, 0, 0, 0);

    /// <summary>
    /// The proof of a fault whose evidence is CONTENT rather than an error code.
    /// </summary>
    /// <remarks>
    /// 🔴 A FACTORY RATHER THAN A CONSTRUCTOR CALL, so that the count of differing
    /// bytes and the claim "it was provoked" cannot drift apart. They are the same
    /// finding said twice, and this project has already paid for reporting an intention
    /// beside a result that did not match it.
    ///
    /// silent-corruption succeeds at everything: the write is accepted, the read
    /// completes, no error is delivered. What remains is the content, so the comparison
    /// IS the measurement.
    /// </remarks>
    /// <param name="written">What was put on the device before the fault was armed.</param>
    /// <param name="readBack">What the device returned afterwards.</param>
    /// <param name="path">How that read reached the device - never assumed.</param>
    /// <param name="offset">Where on the device the comparison was made.</param>
    public static FaultProof FromContentComparison(
        string? faultName,
        ReadOnlyMemory<byte> written,
        ReadOnlyMemory<byte> readBack,
        ReadPath path,
        long offset)
    {
        int differing = CountDifferingBytes(written.Span, readBack.Span);

        return new FaultProof(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: differing > 0,
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            path,
            differing,
            // 🔴 The offset and the length travel WITH the finding, because the verdict
            // rule that will judge this fault is required to carry "the offset and
            // length of the corruption". A proof that knows bytes differed and not
            // where would have to be measured again to be reported.
            offset,
            written.Length);
    }

    /// <summary>The proof of a fault whose evidence is TIME rather than an outcome.</summary>
    /// <remarks>
    /// 🔴 THE THIRD SHAPE OF PROOF, AND THE FIRST WHERE THE OPERATION SUCCEEDING IS PART
    /// OF THE EVIDENCE RATHER THAN ITS ABSENCE. write-error is proven by a write that
    /// came back refused; silent-corruption by a read that came back wrong. latency is
    /// proven by a write that came back CORRECT and LATE - so a proving write that failed
    /// here disproves the fault instead of confirming it, which is the opposite of the
    /// first shape and worth saying out loud.
    ///
    /// THE ROUTE IS NotNeeded, and that decides the exit code. This proof does not rest
    /// on reading the medium back at all: the count comes from the device, which is the
    /// only thing that can know it waited. Marking it Missing would earn code 11 for a
    /// read nobody ever owed.
    ///
    /// A count rather than an elapsed figure, for the reason the port states: elapsed
    /// time would make the same scenario prove different things on different machines,
    /// and D24 promises it does not.
    /// </remarks>
    /// <param name="delayedOperations">Operations the device held back while armed.</param>
    public static FaultProof FromDelayedOperations(string? faultName, long delayedOperations) =>
        new(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: delayedOperations > 0,
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 0);

    /// <summary>How far two buffers differ, counting a length mismatch as difference.</summary>
    /// <remarks>
    /// A short read is not an equal read. Comparing only the overlap would report a
    /// device that returned half the bytes as intact, which is the truncation half of
    /// what this product exists to catch.
    /// </remarks>
    private static int CountDifferingBytes(ReadOnlySpan<byte> written, ReadOnlySpan<byte> readBack)
    {
        int shared = Math.Min(written.Length, readBack.Length);
        int differing = Math.Abs(written.Length - readBack.Length);

        for (int i = 0; i < shared; i++)
        {
            if (written[i] != readBack[i])
            {
                differing++;
            }
        }

        return differing;
    }

    /// <summary>What exit code this proof earns.</summary>
    /// <remarks>
    /// 🔴 ASKED AND NOT PROVEN, whatever the reason. The question is deliberately not
    /// "was it armed" - a run refused BEFORE arming, because there was no writable
    /// range or the fault is one this version cannot inject, has proved just as little
    /// as one where the arming worked and nothing happened.
    ///
    /// A run that was asked for nothing earns Ok. Silence about a fault nobody
    /// requested is not an incomplete result.
    ///
    /// 🔴 AN UNTRUSTWORTHY ROUTE BEATS A POSITIVE RESULT, and this order is deliberate
    /// enough that a future reader will want to reverse it. The argument for reversing
    /// goes: a cache can hide a difference but cannot invent one, so differing bytes
    /// read through the cache still prove the fault bit. That argument is probably
    /// true and it is REASONING, not measurement - and ADR-2 is the entry in this
    /// project where reasoning about the cache was wrong in the other direction.
    ///
    /// The practical value is that our own path is DeviceDirect by construction, so
    /// SystemBuffered should never occur here. It exists so that wiring a buffered read
    /// by mistake later produces exit code 11 instead of a quiet pass. A guard that
    /// only fires when somebody has already made the mistake is the only kind worth
    /// having.
    /// </remarks>
    public ExitCode Verdict =>
        !AnyFaultRequested ? ExitCode.Ok
        : ProofReadPath is ReadPath.Missing or ReadPath.SystemBuffered ? ExitCode.NotEvaluable
        : Provoked ? ExitCode.Ok
        : ExitCode.FaultNotInjected;
}
