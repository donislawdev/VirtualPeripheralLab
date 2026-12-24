using Vpl.Core.Devices;

namespace Vpl.Core.Runs;

/// <summary>
/// Which sentence a person is owed about a fault, given what the run proved.
/// </summary>
/// <remarks>
/// 🔴 IN THE CORE BECAUSE THE CHOICE WAS ONLY REACHABLE WITH A REAL DEVICE, and that is
/// the same reason FaultBehaviour and DeviceTeardown live where they live. The choice
/// used to be two inline conditions beside the command. On 2026-09-07 a run on the
/// measurement machine printed, about a proven latency, that "the same write that
/// succeeded before the injection was refused after it, with error code 0". Nothing was
/// refused - the write succeeded, late, which is the entire fault. Every test was green,
/// because the sentence is only produced after a device has been created.
///
/// ⚠️ THE OLD CONDITION WAS NOT WRONG, IT WAS EXHAUSTED, and that is the failure mode
/// worth carrying away. It asked whether the proof rested on reading the medium back - a
/// question that separated the two faults that existed. A third arrived and the question
/// kept answering, with the wrong half. **A two way split reads like a decision for
/// exactly as long as there are two cases.**
///
/// THE KEYS LIVE HERE RATHER THAN BESIDE THE CATALOGUE OF SENTENCES, the same way the
/// timeline's refusal keys do. The core emits keys and data. Only the command line and
/// the interface turn them into prose, so both surfaces can say the same finding in
/// their own words without either owning the vocabulary.
/// </remarks>
public static class ProofNarrationKeys
{
    /// <summary>Armed, and the device refused an operation as asked.</summary>
    public const string ProvenByRefusal = "device.faultProven";

    /// <summary>Armed, and the device returned bytes other than the stored ones.</summary>
    public const string ProvenByContent = "device.faultProvenByContent";

    /// <summary>Armed, and the device held operations back before serving them.</summary>
    public const string ProvenByDelay = "device.faultProvenByDelay";

    /// <summary>Armed, and the device took the write anyway.</summary>
    public const string ArmedButNotProvoked = "device.faultArmedButNotProvoked";

    /// <summary>Armed, and the device returned exactly what was written.</summary>
    public const string ArmedButContentUnchanged = "device.faultArmedButContentUnchanged";

    /// <summary>Armed, and the device served everything without waiting.</summary>
    public const string ArmedButNothingWasDelayed = "device.faultArmedButNothingWasDelayed";

    /// <summary>Armed, the device withheld bytes from the medium and committed them on request.</summary>
    public const string ProvenByLoss = "device.faultProvenByLoss";

    /// <summary>Armed, and every acknowledged write reached the medium anyway.</summary>
    public const string ArmedButNothingWithheld = "device.faultArmedButNothingWithheld";

    /// <summary>
    /// Armed, the device withheld bytes, and the ones it was asked to flush were lost as well.
    /// </summary>
    /// <remarks>
    /// 🔴 A THIRD SENTENCE FOR ONE SHAPE, WHERE EVERY OTHER SHAPE HAS TWO, and the reason
    /// is that this proof has two halves that fail differently. "Nothing withheld" sends
    /// a reader to the arming. "Withheld and never committed" describes a device that
    /// swallows data whatever the application does - the probe of 2026-08-17, not the
    /// catalogue's fault - and sends them to the flush path. Borrowing the first sentence
    /// for the second failure is the exact mistake this type was created to stop.
    /// </remarks>
    public const string ArmedButFlushDidNotCommit = "device.faultArmedButFlushDidNotCommit";

    /// <summary>Armed, and the system reported the volume as full as the scenario asked.</summary>
    /// <remarks>Takes the free space read back as argument 9 - see ArgumentsFor.</remarks>
    public const string ProvenBySpace = "device.faultProvenBySpace";

    /// <summary>Armed, and the free space could not be confirmed afterwards.</summary>
    public const string ArmedButSpaceNotConfirmed = "device.faultArmedButSpaceNotConfirmed";

    /// <summary>Armed, and the system no longer shows the device's disk.</summary>
    public const string ProvenByAbsence = "device.faultProvenByAbsence";

    /// <summary>Armed, and the system went on showing the device's disk.</summary>
    public const string ArmedButStillThere = "device.faultArmedButStillThere";

    /// <summary>What every proof sentence is filled with, by position.</summary>
    /// <remarks>
    /// 🔴 ONE LIST FOR EVERY SENTENCE, AND IT LIVES BESIDE THE KEYS SO THAT A GUARD CAN USE IT.
    /// Rendering ignores the arguments a sentence does not name, so each shape of evidence reads
    /// its own positions out of the same list. Measured 2026-12-01: the no-space sentence asked
    /// for {10} while the list built at the call site held ten arguments, the format threw, and
    /// the command line printed the sentence with its braces in it. Nothing reddened, because the
    /// sentence is only reached with a real device. The list is here now, and
    /// MessageCatalogueTests renders every proof sentence with it.
    ///
    /// 0 fault name, 1 delivered error code, 2 differing bytes, 3 proof offset, 4 proof length,
    /// 5 delayed operations, 6 unflushed bytes, 7 flushed bytes, 8 flush requests,
    /// 9 free bytes left by no-space ("-" when none was read).
    /// </remarks>
    /// <param name="faultFreeBytes">
    /// The free space no-space left. From the report rather than the proof, which the verdict
    /// rules read and which therefore carries nothing only a sentence needs (CreationReport).
    /// </param>
    public static object[] ArgumentsFor(FaultProof proof, long? faultFreeBytes) =>
    [
        proof.FaultName ?? "-",
        proof.DeliveredErrorCode,
        proof.DifferingBytes,
        proof.ProofOffset,
        proof.ProofLength,
        proof.DelayedOperations,
        proof.UnflushedBytes,
        proof.FlushedBytes,
        proof.FlushRequests,
        faultFreeBytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-",
    ];

    /// <summary>The sentence this proof earns, or null when it earns none.</summary>
    /// <remarks>
    /// 🔴 NULL FOR A PROOF THAT WAS NEVER ARMED, and it is a real answer rather than a
    /// missing one. A run refused before arming has already been told why, by name, one
    /// message per reason - adding "the device accepted a write anyway" on top would
    /// describe an injection that never happened. The same goes for a proof whose read
    /// failed: nobody saw what the device did, and the failed read was said already.
    ///
    /// ⚠️ THE PAIRING IS THE POINT: every shape of evidence has BOTH a proven and an
    /// unproven sentence, and neither may borrow the other's. Saying "the device accepted
    /// a write anyway" about silent-corruption is true of every run of it, including the
    /// ones where the fault worked perfectly.
    /// </remarks>
    public static string? KeyFor(FaultProof proof)
    {
        if (!proof.Armed || proof.ProofReadPath == ReadPath.Missing)
        {
            return null;
        }

        return (proof.Evidence, proof.Provoked) switch
        {
            (ProofEvidence.Content, true) => ProvenByContent,
            (ProofEvidence.Content, false) => ArmedButContentUnchanged,
            (ProofEvidence.Delay, true) => ProvenByDelay,
            (ProofEvidence.Delay, false) => ArmedButNothingWasDelayed,
            (ProofEvidence.Loss, true) => ProvenByLoss,

            // 🔴 NOT A TWO WAY SPLIT DRESSED AS ONE. An unproven loss proof is unproven
            // for one of two reasons, and the record can tell them apart: bytes that are
            // gone mean the device withheld them and lost the flushed ones too, none gone
            // means it withheld nothing to begin with. Asking only "provoked" here would
            // answer the second failure with the first sentence - the shape of mistake
            // OBS-52 was, one shape later.
            (ProofEvidence.Loss, false) when proof.DifferingBytes > 0 => ArmedButFlushDidNotCommit,
            (ProofEvidence.Loss, false) => ArmedButNothingWithheld,
            (ProofEvidence.Space, true) => ProvenBySpace,
            (ProofEvidence.Space, false) => ArmedButSpaceNotConfirmed,
            (ProofEvidence.Absence, true) => ProvenByAbsence,
            (ProofEvidence.Absence, false) => ArmedButStillThere,

            // Refusal is the default arm, so a fault added to the enum without a shape
            // of its own gets the sentence that names an error code. That fails toward
            // the oldest and most literal wording rather than toward silence.
            (_, true) => ProvenByRefusal,
            (_, false) => ArmedButNotProvoked,
        };
    }
}
