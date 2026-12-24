using System.Runtime.Versioning;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Iscsi;

/// <summary>How one device leaves the machine, and what the run may say about it afterwards.</summary>
/// <remarks>
/// One per device, made together with it. The order of the steps and when to give up are
/// <see cref="SessionLogout"/>'s. Here is what each step does to this machine, and what follows from
/// how it went.
/// </remarks>
/// <param name="presence">Whether the device is there, for the last resort of taking it away.</param>
/// <param name="targetName">The iSCSI name of this run's device, which carries this run's serial.</param>
/// <param name="serial">This run's serial, which is how its disk is told from every other one.</param>
internal sealed class DeviceDeparture(DevicePresence presence, string targetName, string serial)
{
    /// <summary>How long the logout goes on before the release reports the device attached - OBS-107.</summary>
    /// <remarks>
    /// Paid only when the first logout is refused. Measured 2026-12-22 on the test machine: a refusal
    /// comes back after 0.1 s when the disk is held and after 5.6 to 5.9 s when the volume is, so two
    /// refusals, the pull and the logout after it fit with room to spare.
    /// </remarks>
    private static readonly TimeSpan LogoutPatience = TimeSpan.FromSeconds(30);

    private string? _heldBy;

    /// <summary>Whether the scenario had taken the device away before the release began - ADR-76.</summary>
    internal bool WasGoneAlready { get; set; }

    /// <summary>Whether the connection to Windows was lost on the way and made again - <see cref="DeviceServer"/>.</summary>
    internal bool ConnectionWasRebuilt { get; set; }

    /// <summary>How the logout went. A device that never logged in has no session to leave behind.</summary>
    internal SessionLogoutResult Logout { get; set; }

    /// <summary>Logs this run's session out, and pulls the device out when Windows refuses - ADR-68.</summary>
    /// <remarks>
    /// 🔴 WHAT COMES AFTER A REFUSED LOGOUT IS NOT TEMPORARY - OBS-107. Our server stops right after this,
    /// the session loses its connection, and the initiator then keeps it for good: measured, neither
    /// the disk nor a restart of the iSCSI service took it away, only logging it out by its id did.
    /// </remarks>
    /// <param name="driveNumber">Where the disk was last seen, as a hint for finding it.</param>
    /// <param name="putTheVolumeDown">Writes the volume out and dismounts it, when there is one.</param>
    [SupportedOSPlatform("windows")]
    public void LogOut(int driveNumber, Action putTheVolumeDown)
    {
        WasGoneAlready = presence.IsGone;
        Logout = new SessionLogout(
            find: () => Initiator.FindSession(targetName),
            logOut: session => Initiator.LogOut(session),
            putTheVolumeDown,
            takeTheDeviceOut: () => PullOut(driveNumber),
            pause: Thread.Sleep,
            clock: TimeProvider.System).Run(LogoutPatience);
    }

    /// <summary>What a failed creation has to add about the device it put down again, or null.</summary>
    /// <remarks>
    /// A failed creation answers with a list of keys, so the program that held the device is not
    /// named there. That it had to be pulled out, or did not go, is.
    /// </remarks>
    public string? WorthSaying => Logout switch
    {
        { End: SessionEnd.StillThere } => AdapterMessageKeys.DeviceStillAttached,
        { End: SessionEnd.Unknown } => AdapterMessageKeys.ReleaseNotConfirmed,
        { TookTheDeviceOut: true } => RunMessageKeys.SurpriseRemovalHolderUnknown,
        _ => null,
    };

    /// <summary>The answer to a release.</summary>
    /// <remarks>
    /// 🔴 NOT KNOWING IS NOT RELEASED - OBS-130. A session nobody logged out makes the next run wait
    /// about a minute, so a list that could not be read ends as a failure with its own sentence.
    /// </remarks>
    /// <param name="diskIsStillThere">Whether this run's disk can still be found.</param>
    /// <param name="residue">What the teardown could not clean up.</param>
    public ReleaseOutcome Answer(bool diskIsStillThere, IReadOnlyList<string> residue) =>
        HowItEnded(diskIsStillThere, residue) with { ConnectionWasRebuilt = ConnectionWasRebuilt };

    private ReleaseOutcome HowItEnded(bool diskIsStillThere, IReadOnlyList<string> residue)
    {
        if (diskIsStillThere || Logout.End == SessionEnd.StillThere)
        {
            return ReleaseOutcome.Failed(
                AdapterMessageKeys.DeviceStillAttached, ExitCode.Runtime, [.. residue, AdapterMessageKeys.DeviceStillAttached]);
        }

        if (Logout.End == SessionEnd.Unknown)
        {
            return ReleaseOutcome.Failed(
                AdapterMessageKeys.ReleaseNotConfirmed, ExitCode.Runtime, [.. residue, AdapterMessageKeys.ReleaseNotConfirmed]);
        }

        return ReleaseOutcome.Success(residue) with
        {
            SurpriseRemoval = Logout.TookTheDeviceOut && !WasGoneAlready ? new SurpriseRemoval(_heldBy) : null,
        };
    }

    /// <summary>Makes the device disappear, and waits until Windows has taken the disk away.</summary>
    /// <remarks>
    /// Who held it is asked first, while the refusals are the newest thing in the system's log.
    /// The wait ends without an answer when the disk stays: the logout that follows says how it went.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    private void PullOut(int driveNumber)
    {
        _heldBy = RemovalBlocker.Ask();
        presence.Leave();
        _ = DiskRemoval.Confirm(serial, driveNumber);
    }
}
