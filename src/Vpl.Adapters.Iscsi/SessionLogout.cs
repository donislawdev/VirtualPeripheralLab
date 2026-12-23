namespace Vpl.Adapters.Iscsi;

/// <summary>One answer of the initiator about the session for one target.</summary>
/// <param name="Answered">Whether the list could be read at all.</param>
/// <param name="Id">The session's id, or null when the list was read and does not name it.</param>
/// <remarks>
/// 🔴 THREE ANSWERS, AND TWO OF THEM USED TO BE ONE - OBS-130. A list that could not be read came back
/// as null, exactly like a list without our session, so a release that knew nothing reported the
/// device as gone.
/// </remarks>
internal readonly record struct SessionLookup(bool Answered, string? Id)
{
    /// <summary>The list could not be read, which says nothing about the session.</summary>
    public static SessionLookup NotAnswered => new(Answered: false, Id: null);

    /// <summary>Whether the initiator said, in so many words, that there is no such session.</summary>
    public bool SaysItIsGone => Answered && Id is null;
}

/// <summary>How a session stood when the logout stopped trying.</summary>
internal enum SessionEnd
{
    /// <summary>The initiator does not list it any more.</summary>
    Gone,

    /// <summary>It is still listed.</summary>
    StillThere,

    /// <summary>The initiator could not be asked, so nobody knows.</summary>
    Unknown,
}

/// <summary>What the logout came to.</summary>
/// <param name="End">How the session stood at the end.</param>
/// <param name="TookTheDeviceOut">Whether the device had to be pulled out on the way.</param>
internal readonly record struct SessionLogoutResult(SessionEnd End, bool TookTheDeviceOut);

/// <summary>
/// Logs one session out: politely first, and by pulling the device out when Windows refuses.
/// </summary>
/// <remarks>
/// 🔴 A LOGOUT IS REFUSED WHILE ANY PROGRAM HOLDS THE DISK OR ITS VOLUME OPEN - OBS-107, OBS-129. Some
/// let go within a second, and an open Task Manager does not let go at all, so waiting alone left
/// the session behind on every run of a machine where it was open. Windows itself knows the way
/// out: a drive pulled from its port goes away without asking anybody. ADR-68 has the measurements.
///
/// THE ORDER IS THE POLITE WAY TWICE, THEN THE PULL. A clean dismount leaves no entry about lost
/// writes in the system's log and no error for the program that held on, so it gets its chance.
///
/// The machine is behind the delegates, so every path here is tested without a device.
/// </remarks>
/// <param name="find">Asks the initiator for the session.</param>
/// <param name="logOut">Asks for one session, by its id, to be logged out.</param>
/// <param name="putTheVolumeDown">Writes the volume out and dismounts it.</param>
/// <param name="takeTheDeviceOut">Makes the device disappear and waits until Windows has noticed.</param>
/// <param name="pause">Waits.</param>
/// <param name="clock">Measures the patience. A clock a test can move, so no path here depends on a busy machine.</param>
internal sealed class SessionLogout(
    Func<SessionLookup> find,
    Action<string> logOut,
    Action putTheVolumeDown,
    Action takeTheDeviceOut,
    Action<TimeSpan> pause,
    TimeProvider clock)
{
    /// <summary>How long to wait before asking again after a refusal.</summary>
    internal static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(1);

    /// <summary>How many refusals the polite way gets.</summary>
    private const int PoliteAttempts = 2;

    /// <summary>Logs the session out, for as long as the patience lasts.</summary>
    /// <remarks>
    /// The volume is already down when this is called, so the first request goes out at once. After
    /// the pull there is no volume any more, and only the request itself is repeated.
    /// </remarks>
    public SessionLogoutResult Run(TimeSpan patience)
    {
        // 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK, for the reason InitiatorService gives.
        long started = clock.GetTimestamp();
        int refusals = 0;
        bool takenOut = false;
        SessionLookup session = find();

        while (!session.SaysItIsGone)
        {
            if (session.Id is { } id)
            {
                logOut(id);
                session = find();

                if (session.SaysItIsGone)
                {
                    break;
                }

                refusals++;
            }

            if (clock.GetElapsedTime(started) >= patience)
            {
                return new SessionLogoutResult(session.Answered ? SessionEnd.StillThere : SessionEnd.Unknown, takenOut);
            }

            takenOut = MakeWay(refusals, takenOut);
            session = session.Answered ? session : find();
        }

        return new SessionLogoutResult(SessionEnd.Gone, takenOut);
    }

    /// <summary>Gives the next request a better chance than the refused one had.</summary>
    /// <returns>Whether the device has been pulled out by now.</returns>
    private bool MakeWay(int refusals, bool takenOut)
    {
        if (!takenOut && refusals >= PoliteAttempts)
        {
            takeTheDeviceOut();
            return true;
        }

        pause(RetryPause);

        if (!takenOut)
        {
            putTheVolumeDown();
        }

        return takenOut;
    }
}
