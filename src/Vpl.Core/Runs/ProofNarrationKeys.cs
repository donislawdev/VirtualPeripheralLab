namespace Vpl.Core.Runs;

/// <summary>
/// Which sentence a person is owed about a fault, given what the run proved.
/// </summary>
/// <remarks>
/// 🔴 IN THE CORE BECAUSE THE CHOICE WAS ONLY REACHABLE WITH A REAL DEVICE, and that is
/// the same reason FaultBehaviour and DeviceTeardown live where they live. The choice
/// used to be two inline conditions beside the command; on 2026-09-07 a run on the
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
/// timeline's refusal keys do. The core emits keys and data; only the command line and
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

    /// <summary>The sentence this proof earns, or null when it earns none.</summary>
    /// <remarks>
    /// 🔴 NULL FOR A PROOF THAT WAS NEVER ARMED, and it is a real answer rather than a
    /// missing one. A run refused before arming has already been told why, by name, one
    /// message per reason - adding "the device accepted a write anyway" on top would
    /// describe an injection that never happened.
    ///
    /// ⚠️ THE PAIRING IS THE POINT: every shape of evidence has BOTH a proven and an
    /// unproven sentence, and neither may borrow the other's. Saying "the device accepted
    /// a write anyway" about silent-corruption is true of every run of it, including the
    /// ones where the fault worked perfectly.
    /// </remarks>
    public static string? KeyFor(FaultProof proof)
    {
        if (!proof.Armed)
        {
            return null;
        }

        return (proof.Evidence, proof.Provoked) switch
        {
            (ProofEvidence.Content, true) => ProvenByContent,
            (ProofEvidence.Content, false) => ArmedButContentUnchanged,
            (ProofEvidence.Delay, true) => ProvenByDelay,
            (ProofEvidence.Delay, false) => ArmedButNothingWasDelayed,

            // Refusal is the default arm, so a fault added to the enum without a shape
            // of its own gets the sentence that names an error code. That fails toward
            // the oldest and most literal wording rather than toward silence.
            (_, true) => ProvenByRefusal,
            (_, false) => ArmedButNotProvoked,
        };
    }
}
