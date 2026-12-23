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
    long ProofLength,

    // What kind of evidence this proof rests on.
    //
    // 🔴 ADDED 2026-09-07 BECAUSE A RUN ON THE MEASUREMENT MACHINE PRINTED A FALSE
    // SENTENCE, and the shape of the mistake is worth more than the fix. The sentence a
    // proven fault gets was chosen by asking RestsOnReading - a question that separated
    // the two faults that existed and stopped separating anything when a third arrived.
    // A proven latency run therefore read: "the same write that succeeded before the
    // injection was refused after it, with error code 0". Nothing was refused. The write
    // succeeded, late, which is the entire point of that fault.
    //
    // ⚠️ THE OLD QUESTION WAS NOT WRONG, IT WAS EXHAUSTED - and that is the failure mode
    // to watch for. A two way split reads as a decision for as long as there are two
    // cases. The third case does not make it fail, it makes it answer the wrong half.
    // Nothing reddened, because this sentence is only reachable with a real device.
    //
    // Still a property of the PROOF rather than the fault's name. The reason the
    // original comment gave holds: a switch on names here would be a second list of
    // faults to keep in step with the first.
    ProofEvidence Evidence = ProofEvidence.None,

    // Operations the device held back, when that is what proves the fault.
    long DelayedOperations = 0,

    // Bytes the device acknowledged that the medium does not hold, when that is what
    // proves the fault.
    //
    // 🔴 THE FOURTH SHAPE OF EVIDENCE NEEDS TWO NUMBERS, NOT ONE, and the second is
    // what keeps the first honest. unflushed-write-cache is proven by bytes the medium
    // LACKS - but an application that flushed everything leaves that at zero while the
    // fault worked perfectly, so the bytes committed ON REQUEST travel beside it.
    // Together they say what happened: held and lost, held and rescued, or never held.
    long UnflushedBytes = 0,

    // Bytes the device committed to the medium on flush requests while armed.
    long FlushedBytes = 0,

    // Flush requests the device received while armed.
    //
    // Zero here is a finding rather than a gap: "nobody asked the medium to make
    // anything durable". Above zero it does not say who asked - IDeviceExecutor says why.
    long FlushRequests = 0)
{
    /// <summary>Whether this fault's proof rests on reading the device back.</summary>
    /// <remarks>
    /// The two faults are proven by different instruments and the report has to say
    /// different sentences about them. write-error is proven by an error code, so it
    /// owes no read. silent-corruption succeeds at everything and can only be proven by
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

    /// <summary>The proof rests on a read of the medium, and that read never happened.</summary>
    /// <remarks>
    /// The route is Missing, which earns not evaluable: the device was never asked the question
    /// this proof rests on, so nothing is known about the fault either way.
    /// </remarks>
    /// <param name="armed">Whether the device was already carrying the fault when the read failed.</param>
    /// <param name="deliveredErrorCode">The code the system gave for the read.</param>
    public static FaultProof NotEvaluable(
        string? faultName, bool armed, int deliveredErrorCode, long offset, long length, ProofEvidence evidence) =>
        new(
            faultName,
            AnyFaultRequested: true,
            Armed: armed,
            Provoked: false,
            RefusedOperations: 0,
            deliveredErrorCode,
            ReadPath.Missing,
            DifferingBytes: 0,
            offset,
            length,
            evidence);

    /// <summary>The proof of a fault whose evidence is a write the device turned away.</summary>
    /// <remarks>
    /// 🔴 A FAILED WRITE IS NOT ENOUGH, IT HAS TO BE OUR FAULT THAT FAILED IT - B06, ADR-59. Until
    /// W14 any write that came back failed proved the fault: a device that had gone away, or an
    /// input-output error with nothing to do with the injection, read as a refusal we delivered.
    /// Now the failure has to carry the fault's own trace, asked of FaultBehaviour exactly as a
    /// run asks it of a step - write-error raised the target's refusal count on this write, and
    /// write-protect left the medium read only by the system's own account. The second has no
    /// refusal to count: Windows turns the write away before any command leaves the machine
    /// (catalogue 3h.6).
    ///
    /// A fault with no refusal shape answers not provoked, which under claims - the safe side.
    /// </remarks>
    /// <param name="write">What became of the proving write.</param>
    /// <param name="trace">What the fault left behind around it.</param>
    public static FaultProof FromRefusedWrite(
        string? faultName,
        FaultKind kind,
        WriteOutcome write,
        RefusalTrace trace,
        long offset,
        long length)
    {
        ArgumentNullException.ThrowIfNull(write);

        bool oursRefused = FaultBehaviour.TookEffect(
            kind,
            new FaultCounters { RefusedOperations = trace.RefusedAfter - trace.RefusedBefore },
            trace.State);

        return new FaultProof(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: !write.Succeeded && oursRefused,
            trace.RefusedAfter,
            write.DeliveredErrorCode,
            // No read is owed. The error code IS the evidence, and marking this Missing
            // would send an answered question to the not evaluable pile.
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            offset,
            length,
            ProofEvidence.Refusal);
    }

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
            written.Length,
            ProofEvidence.Content);
    }

    /// <summary>Which shape of evidence a fault leaves behind when it is armed.</summary>
    /// <remarks>
    /// 🔴 ONE SWITCH IN ONE PLACE, WHICH IS THE THING THE OTHER COMMENT WARNS ABOUT ONLY
    /// WHEN IT IS COPIED. The proving paths do not need this: each of them CHOSE its
    /// instrument, so each states its own shape. The launch path cannot - it arms a
    /// fault, hands the device to somebody else's application and reads counters
    /// afterwards, so nothing there ever picked an instrument.
    ///
    /// Two faults share a shape, which is why this maps onto three values rather than
    /// growing with the fault set.
    /// </remarks>
    public static ProofEvidence EvidenceFor(FaultKind fault) => fault switch
    {
        FaultKind.WriteError or FaultKind.WriteProtect => ProofEvidence.Refusal,
        FaultKind.SilentCorruption => ProofEvidence.Content,
        FaultKind.Latency => ProofEvidence.Delay,
        FaultKind.UnflushedWriteCache => ProofEvidence.Loss,
        FaultKind.NoSpace => ProofEvidence.Space,
        FaultKind.AbruptDisconnect => ProofEvidence.Absence,

        // A fault with no branch answers None rather than guessing, and None earns the
        // sentence that names no instrument. Under claiming, which is the safe side.
        _ => ProofEvidence.None,
    };

    /// <summary>
    /// The proof of a fault whose evidence is what the medium LACKS, taken in two halves.
    /// </summary>
    /// <remarks>
    /// 🔴 TWO HALVES, AND A PROOF WITH ONLY THE FIRST IS NOT THIS FAULT. Two writes went to one
    /// place: the first was flushed, the second was not, and then the device was taken away. The
    /// second write has to be gone, or nothing was withheld. The first has to be back, or the flush
    /// did not commit - a device that swallows data whatever the application does, which is the
    /// probe of 2026-08-17 and not the catalogue's fault: that one exists to expose an application
    /// that never asked, so asking has to work. Provoked therefore needs both, and the sentence for
    /// a half proven run names which half failed.
    /// </remarks>
    /// <param name="flushed">The bytes written first and flushed.</param>
    /// <param name="unflushed">The bytes written over them and never flushed. Every byte differs.</param>
    /// <param name="readAfterLoss">What the device returned once it showed the medium alone.</param>
    /// <param name="offset">Where on the device the comparison was made.</param>
    /// <param name="counters">What the device counted by then.</param>
    public static FaultProof FromLostWrite(
        string? faultName,
        ReadOnlyMemory<byte> flushed,
        ReadOnlyMemory<byte> unflushed,
        ReadOutcome readAfterLoss,
        long offset,
        FaultCounters counters)
    {
        // How many of the bytes the device said it had taken are gone. Zero exactly when nothing
        // was withheld.
        int lost = CountDifferingBytes(unflushed.Span, readAfterLoss.Bytes.Span);
        int flushedAndMissing = CountDifferingBytes(flushed.Span, readAfterLoss.Bytes.Span);

        return new FaultProof(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: lost > 0 && flushedAndMissing == 0,
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            readAfterLoss.Path,
            lost,
            offset,
            unflushed.Length,
            ProofEvidence.Loss,
            DelayedOperations: 0,
            counters.UnflushedBytes,
            counters.FlushedBytes,
            counters.FlushRequests);
    }

    /// <summary>The proof of a fault whose evidence is TIME rather than an outcome.</summary>
    /// <remarks>
    /// 🔴 THE THIRD SHAPE OF PROOF, AND THE FIRST WHERE THE OPERATION SUCCEEDING IS PART
    /// OF THE EVIDENCE RATHER THAN ITS ABSENCE. write-error is proven by a write that
    /// came back refused, silent-corruption by a read that came back wrong. latency is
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
            ProofLength: 0,
            ProofEvidence.Delay,
            delayedOperations);

    /// <summary>The proof of a fault this tool's own writes and reads cannot show anything about.</summary>
    /// <remarks>
    /// 🔴 EVERY OTHER PROOF READS OR WRITES THE DEVICE RAW, AROUND THE FILE SYSTEM - ADR-65 point 8. A full
    /// volume exists only in the file system, so a raw write would land whatever the volume believes,
    /// and a device that was pulled out has nothing left to write to (ADR-76). What proves these two is
    /// the system's own account once the fault stands, read back.
    ///
    /// The route is NotNeeded: no content is compared, so no read of the medium is owed, and
    /// Missing would earn code 11 for a question nobody asked.
    /// </remarks>
    /// <param name="state">What the system said, asked back after the arming.</param>
    public static FaultProof FromState(string? faultName, FaultKind kind, FaultStateReading state) =>
        new(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: FaultBehaviour.TookEffect(kind, default, state),
            RefusedOperations: 0,
            DeliveredErrorCode: 0,
            ReadPath.NotNeeded,
            DifferingBytes: 0,
            ProofOffset: 0,
            ProofLength: 0,
            EvidenceFor(kind));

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
    public ExitCode Verdict => this switch
    {
        { AnyFaultRequested: false } => ExitCode.Ok,
        { ProofReadPath: ReadPath.Missing or ReadPath.SystemBuffered } => ExitCode.NotEvaluable,
        { Provoked: true } => ExitCode.Ok,
        _ => ExitCode.FaultNotInjected,
    };
}

/// <summary>What a fault that refuses writes leaves behind around the one write that proves it.</summary>
/// <param name="RefusedBefore">The target's refusal count just before the write.</param>
/// <param name="RefusedAfter">The same count just after it.</param>
/// <param name="State">What the system said, asked back, once the write had failed.</param>
public readonly record struct RefusalTrace(long RefusedBefore, long RefusedAfter, FaultStateReading State);

/// <summary>What a proof rests on, which decides the sentence a person reads.</summary>
/// <remarks>
/// 🔴 THREE SHAPES, NOT THREE FAULTS, AND THE DIFFERENCE MATTERS. Two faults can share
/// a shape - write-error and write-protect are both proven by an operation that comes
/// back refused - so this stays smaller than the fault set and does not have to grow
/// with it. What it must never do is collapse: a run whose evidence is a wait cannot be
/// described with the sentence written for a run whose evidence is a refusal, and that
/// is exactly what happened before this type existed.
/// </remarks>
public enum ProofEvidence
{
    /// <summary>Nothing was asked, or nothing got far enough to leave evidence.</summary>
    None = 0,

    /// <summary>An operation the device refused. The error code is the finding.</summary>
    Refusal = 1,

    /// <summary>Bytes that came back other than the ones written. The content is the finding.</summary>
    Content = 2,

    /// <summary>Operations the device held back. Every one of them succeeded, late.</summary>
    Delay = 3,

    /// <summary>
    /// Bytes the device acknowledged and the medium does not hold. The gap is the finding.
    /// </summary>
    /// <remarks>
    /// The fourth shape, and the first whose finding can be a rescue as well as a loss:
    /// bytes held back and then committed on request are this shape too, because the
    /// device withheld them until asked. The proof carries both numbers.
    /// </remarks>
    Loss = 4,

    /// <summary>
    /// The volume's free space, read back once the fault was armed. The state is the finding.
    /// </summary>
    /// <remarks>
    /// The fifth shape. Nothing is refused, altered, delayed or withheld on the device: a full
    /// volume turns writes away in the file system, so the evidence is what the system says
    /// about the volume - ADR-65.
    /// </remarks>
    Space = 5,

    /// <summary>The system no longer shows the device's disk. The state is the finding.</summary>
    /// <remarks>The sixth shape, and the only one with no device left to ask - ADR-76.</remarks>
    Absence = 6,
}
