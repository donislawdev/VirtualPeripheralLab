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
}
