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
/// <param name="DeviceHasGone">
/// Whether the scenario has taken the device away since - ADR-76. Nothing is asked of a disk that is
/// not there: the calls would fail, and the read only one would be reported as something left behind.
/// </param>
public readonly record struct DeviceTeardown(
    bool ServiceStarted,
    bool PortalAdded,
    bool LoginAttempted,
    bool DeviceAppeared,
    bool DeviceHasGone = false)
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
    public bool LooksForAVolume => DeviceAppeared && !DeviceHasGone;

    /// <summary>
    /// Whether the disk's read only attribute has to be taken back off before release.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS EXISTS BECAUSE ITS ABSENCE POISONED THE MEASUREMENT MACHINE FOR A WEEK,
    /// and the chain was measured end to end on 2026-09-06 as the cause of OBS-49.
    /// Arming write-protect sets this attribute through MSFT_Disk.SetAttributes, nothing
    /// ever took it off, and WINDOWS REMEMBERS IT - keyed by the device instance path,
    /// which is built from the vendor and product strings. Those are compile time
    /// constants, so every device this product will ever create lands on one registry
    /// key and inherits whatever the last one left there. Measured:
    /// Enum\SCSI\Disk&amp;Ven_VPL&amp;Prod_VirtualDevice\...\Partmgr carried Attributes=2
    /// while all seven other disk instances on that machine carried 0.
    ///
    /// The effect was a run that passed once and then made every later run fail, whatever
    /// its scenario and whatever the code version - because the state was on the machine
    /// rather than in the tree. Proven by intervention: clearing that one value turned a
    /// run that had failed five times into exit code 0 with the fault proven.
    ///
    /// 🔴 OWED WHENEVER THE DEVICE APPEARED, NOT ONLY WHEN THIS RUN ARMED THE FAULT, and
    /// that is a deliberate widening of this type's own doctrine. Two reasons, both
    /// measured rather than argued. The run cannot know from its own state whether its
    /// disk came up read only, because it may have INHERITED the attribute from the
    /// shared key - which is the same reason LooksForAVolume asks about a volume it did
    /// not necessarily create. And a poisoning that only the poisoner clears is
    /// self perpetuating: once the key is dirty, later runs never arm, so they would
    /// never clean, and the machine would stay broken forever.
    ///
    /// This does not reach past what the run owns. The disk is a device this run created
    /// and holds a claim on, so putting it back the way it was found is inside inviolable
    /// rule 2 rather than an exception to it.
    /// </remarks>
    public bool ClearsTheReadOnlyAttribute => DeviceAppeared && !DeviceHasGone;

    /// <summary>Whether the target has to be told to stop behaving as a fault.</summary>
    /// <remarks>
    /// 🔴 ALWAYS, AND IT IS HERE RATHER THAN INLINE SO THAT SOMETHING CAN GUARD IT. Until
    /// 2026-09-07 the disarm sat inside the branch above and inherited that branch's
    /// condition by accident: while write-protect was the only fault needing to be lifted,
    /// "a disk appeared" happened to cover every case. latency broke the coincidence - a
    /// run whose disk never appeared still has a target answering on a socket, and leaving
    /// it holding every operation back means logging out through a device told to be slow.
    ///
    /// ⚠️ THE REASON THIS IS A PROPERTY AND NOT A LINE OF CODE IS THE GUARD, NOT THE
    /// STYLE. The disarm itself is only reachable with a real device attached, so removing
    /// it would redden nothing - the failure mode ADR-43 named, where a field of the one
    /// report that carries evidence had no test anywhere in the tree. Asking the question
    /// here lets a test answer it without a device, which is the same move FaultBehaviour
    /// made when a hot path defect could only be found on hardware.
    ///
    /// Static, so that it cannot come to depend on what this run did or did not reach.
    /// The compiler refuses the one mistake this answer has already made.
    ///
    /// TRUE EVEN WHEN NOTHING WAS ARMED. Disarming an unarmed device is free, and a
    /// teardown that had to know whether this run armed anything would be carrying state
    /// it can get wrong - the same argument the read only attribute above settles the
    /// same way.
    /// </remarks>
    public static bool DisarmsTheFault => true;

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
