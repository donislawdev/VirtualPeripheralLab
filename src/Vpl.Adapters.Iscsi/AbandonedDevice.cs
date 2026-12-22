namespace Vpl.Adapters.Iscsi;

/// <summary>What came of the device an earlier run of this tool had left on the machine.</summary>
internal enum AbandonedDeviceResult
{
    /// <summary>Nothing was seen. A session list that did not answer counts as this, and stops nothing.</summary>
    NothingSeen,

    /// <summary>There was one, and it is gone.</summary>
    Removed,

    /// <summary>There was one, and nobody can say that it is gone.</summary>
    StillThere,
}

/// <summary>Takes away the device an interrupted run left behind - ADR-69, OBS-131.</summary>
/// <remarks>
/// A run that is killed, or a machine that loses its power, leaves the initiator a session with nobody
/// at the other end, and a disk that answers nothing. Windows keeps trying to reach it.
///
/// 🔴 ONLY OUR OWN, AND ONLY WHILE NO OTHER RUN IS UNDER WAY. The target name begins with this
/// project's prefix, which no other product uses, and the run lock is held by the time a device is
/// created (ADR-67), so a session found here belongs to a run that has ended.
///
/// 🔴 THE SESSION AND THE DISK ARE NOT SEEN TOGETHER, measured on 2026-12-22: asked right after the
/// earlier run was killed, the list once held no session of ours while its disk was still there. So a
/// disk without a session gets a second look, and only what is there after it is reported as left.
///
/// The machine is behind the delegates, so every path is tested without one.
/// </remarks>
/// <param name="sessions">The ids of our sessions, or null when the initiator did not answer.</param>
/// <param name="logOut">Asks for one session, by its id, to be logged out.</param>
/// <param name="diskIsThere">Whether any disk carries a serial of ours.</param>
internal sealed class AbandonedDevice(
    Func<IReadOnlyList<string>?> sessions,
    Action<string> logOut,
    Func<bool> diskIsThere)
{
    /// <summary>Looks, logs out what is there, and looks again. Never waits and never asks a third time.</summary>
    public AbandonedDeviceResult Remove()
    {
        bool hadASession = LogOutWhatIsListed();
        bool hasADisk = diskIsThere();
        if (!hadASession && !hasADisk)
        {
            return AbandonedDeviceResult.NothingSeen;
        }

        if (hasADisk)
        {
            LogOutWhatIsListed();
            hasADisk = diskIsThere();
        }

        // A list that does not answer now is not a list without them.
        return !hasADisk && sessions() is { Count: 0 } ? AbandonedDeviceResult.Removed : AbandonedDeviceResult.StillThere;
    }

    private bool LogOutWhatIsListed()
    {
        IReadOnlyList<string> found = sessions() ?? [];
        foreach (string session in found)
        {
            logOut(session);
        }

        return found.Count > 0;
    }
}
