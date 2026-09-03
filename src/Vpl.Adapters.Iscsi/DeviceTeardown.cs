namespace Vpl.Adapters.Iscsi;

/// <summary>
/// What putting a device down has to undo, given how far the run that made it got.
/// </summary>
/// <remarks>
/// 🔴 A TYPE RATHER THAN FOUR CONDITIONS INSIDE THE TEARDOWN, AND THE REASON IS A
/// DEFECT THIS PROJECT HAS ALREADY PAID FOR ONCE. The question "is any fault active"
/// lived in the adapter, was reachable only with a device attached, and so nothing could
/// redden when it became wrong. It was moved into a type the tests can reach and became
/// FaultBehaviour. This is the same move for the same reason: the decision about which
/// cleanup steps a half finished creation owes is the part that was wrong for months,
/// and it was wrong where no test could see it.
///
/// 🔴 EVERY QUESTION HERE IS ABOUT WHAT THIS RUN DID, NEVER ABOUT WHAT IS ON THE
/// MACHINE. The portal address and the port are constants, so a teardown that removed a
/// portal because one was there would be clearing away leftovers this run did not
/// create - inviolable rule 2, not tidiness. Asking the machine is the executor's job
/// and it happens after this type has said the step is owed at all.
///
/// The flags arrive set on the ATTEMPT rather than on success, which is why LogsOut can
/// be true for a login that reported a failure. A login that failed can still have left
/// a session, and looking for one that is not there costs a single command.
/// </remarks>
/// <param name="ServiceStarted">Whether this run started the initiator service.</param>
/// <param name="PortalAdded">Whether this run asked the initiator to add its portal.</param>
/// <param name="LoginAttempted">Whether this run asked the initiator to log in.</param>
/// <param name="DeviceAppeared">Whether Windows surfaced the device to this run.</param>
public readonly record struct DeviceTeardown(
    bool ServiceStarted,
    bool PortalAdded,
    bool LoginAttempted,
    bool DeviceAppeared)
{
    /// <summary>Nothing was started, so nothing is owed.</summary>
    /// <remarks>
    /// Named rather than expressed as four falses at every call site, because the
    /// interesting property of this value is that it exists: a creation that failed
    /// before touching the machine still goes through the same teardown, and gets one
    /// that does nothing rather than a branch that skips it.
    /// </remarks>
    public static DeviceTeardown Nothing => default;

    /// <summary>
    /// Whether to look for a mounted volume to unmount before anything else.
    /// </summary>
    /// <remarks>
    /// 🔴 DISMOUNTING COMES FIRST AND THAT ORDER WAS LEARNED BY GETTING IT WRONG. The
    /// first run that created a file system successfully then reported "released": false
    /// - Windows had mounted the new volume and was holding the device. Creating a file
    /// system is what makes a device harder to release.
    ///
    /// Owed as soon as the device appeared, whether or not it was formatted: the run
    /// cannot know from its own state whether Windows mounted something.
    /// </remarks>
    public bool LooksForAVolume => DeviceAppeared;

    /// <summary>Whether the initiator has to be told to log the session out.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE ONE THE FAILURE PATHS USED TO SKIP, AND SKIPPING IT IS WHAT LEFT
    /// DEVICES ATTACHED. Creation can fail after a successful login - the disk not
    /// appearing, the file system not being created, the drive letter being refused -
    /// and every one of those paths used to stop our own server and walk away. Removing
    /// a portal logs nothing out, and stopping the server on a live session turns it
    /// into the phantom disk an interrupted run leaves behind.
    /// </remarks>
    public bool LogsOut => LoginAttempted;

    /// <summary>Whether the portal this run added has to be removed.</summary>
    public bool RemovesThePortal => PortalAdded;

    /// <summary>
    /// What is still on the machine afterwards, as message keys, never as sentences.
    /// </summary>
    /// <remarks>
    /// 🔴 CLEANING UP IS INCOMPLETE BY NATURE HERE AND SAYING SO IS INVIOLABLE RULE 1.
    /// Measured: removing the portal leaves the TARGET ENTRY behind, iscsicli refuses to
    /// remove the target itself, and the entry only disappears when the initiator
    /// service restarts. The service is left running on purpose - on a QA machine
    /// somebody else's storage may be attached through it by the time this run ends.
    ///
    /// Each line is claimed only when this run caused the thing it names. A teardown
    /// that always reported both would tell a user who never got as far as the initiator
    /// that a target entry of theirs is lying around.
    /// </remarks>
    public IReadOnlyList<string> Residue
    {
        get
        {
            var residue = new List<string>(2);

            if (PortalAdded)
            {
                residue.Add(AdapterMessageKeys.TargetEntryRemains);
            }

            if (ServiceStarted)
            {
                residue.Add(AdapterMessageKeys.InitiatorServiceLeftRunning);
            }

            return residue;
        }
    }
}
