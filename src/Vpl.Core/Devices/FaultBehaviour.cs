namespace Vpl.Core.Devices;

/// <summary>
/// What each injectable fault actually does to an operation on the device.
/// </summary>
/// <remarks>
/// 🔴 IN THE CORE BECAUSE IT WAS ONLY CHECKABLE ON HARDWARE, and that is the reason
/// this type exists rather than a preference for small classes. The executor asked
/// "is any fault active" before refusing a write, which was correct while exactly one
/// fault existed and became wrong the moment a second arrived: silent-corruption
/// accepts every write by definition, so that test would have turned it into
/// write-error under the wrong name. The run would still have looked right.
///
/// The predicate sits behind the SCSI command path, reachable only with a real device
/// attached, so nothing could have reddened for it. A defect only reachable on
/// hardware is a defect nothing guards - so the question moves here, where a test can
/// ask it without a device, and the executor is left carrying out the answer.
///
/// TWO QUESTIONS RATHER THAN ONE ENUM COMPARISON AT EACH SITE. A comparison written
/// out at the call site is a copy of this knowledge, and copies of knowledge drift -
/// the third fault would have to find every one of them.
/// </remarks>
public static class FaultBehaviour
{
    /// <summary>Whether this fault makes the medium refuse writes.</summary>
    /// <remarks>
    /// Reads, INQUIRY and READ CAPACITY keep answering normally while it is active.
    /// The catalogue describes write-error as the medium refusing to ACCEPT bytes, not
    /// as the device going away - one that stopped answering identity queries would be
    /// abrupt-disconnect wearing the wrong name.
    /// </remarks>
    public static bool RefusesWrites(FaultKind fault) => fault == FaultKind.WriteError;

    /// <summary>Whether this fault returns bytes other than the ones stored.</summary>
    /// <remarks>
    /// Its writes SUCCEED, which is the whole point of it and the reason it cannot
    /// share a branch with the one above. Every operation completes and reports no
    /// error, so the only observable difference is the content that comes back.
    /// </remarks>
    public static bool AltersContentOnRead(FaultKind fault) => fault == FaultKind.SilentCorruption;

    /// <summary>
    /// Whether an armed fault actually took effect on the traffic a device served.
    /// </summary>
    /// <remarks>
    /// 🔴 THE THIRD QUESTION, AND IT IS THE ONE THAT DECIDES WHAT A RUN MAY CLAIM. When
    /// the application under test drives the device instead of us, there is no probe to
    /// read back - the only evidence is what the fault did to somebody else's operations.
    /// And the evidence differs per fault by exactly the same split as the two questions
    /// above: write-error is proven by operations REFUSED, silent-corruption refuses
    /// nothing at all and is proven by bytes ALTERED.
    ///
    /// ⚠️ Asking only about refusals here would be the same defect this type was created
    /// to fix, one level up: correct for the fault that existed first, silently false for
    /// the one that arrived second. A run of silent-corruption would report "the fault
    /// was not injected" no matter how thoroughly it had corrupted the medium.
    ///
    /// A fault this version cannot carry answers false rather than throwing. It was never
    /// armed, so nothing about it took effect, and that is a true answer rather than a
    /// missing one.
    /// </remarks>
    /// <param name="fault">The fault that was armed.</param>
    /// <param name="refusedOperations">Operations the device refused because of it.</param>
    /// <param name="alteredBytes">Bytes it changed in what the device returned.</param>
    public static bool TookEffect(FaultKind fault, long refusedOperations, long alteredBytes)
    {
        if (RefusesWrites(fault))
        {
            return refusedOperations > 0;
        }

        if (AltersContentOnRead(fault))
        {
            return alteredBytes > 0;
        }

        return false;
    }
}
