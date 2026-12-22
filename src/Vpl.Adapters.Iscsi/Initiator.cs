using System.Globalization;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>What this adapter asks of the iSCSI initiator Windows ships, through its own command line tool.</summary>
/// <remarks>
/// Nothing here decides anything. What the printed answers mean is in <see cref="InitiatorSessionList"/>
/// and <see cref="InitiatorService"/>, where a test reaches it without a machine.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class Initiator
{
    /// <summary>
    /// Starts the iSCSI initiator service when it is not running, and WAITS for it to run.
    /// </summary>
    /// <remarks>
    /// What is decided - ask first, start only when needed, who owns the service
    /// afterwards - is in <see cref="InitiatorService"/>, where a test reaches it. Only
    /// the two sc.exe calls are here.
    ///
    /// Polled rather than waited on properly because doing it properly needs a package
    /// this adapter does not otherwise want. The cost of polling is a few hundred
    /// milliseconds once per run, and only on a machine where the service was stopped.
    /// </remarks>
    public static InitiatorServiceStart StartTheService(TimeSpan timeout) =>
        InitiatorService.Start(
            query: () => SystemTool.Run("sc.exe", "query", "MSiSCSI"),
            start: () => SystemTool.Run("sc.exe", "start", "MSiSCSI"),
            timeout,
            pause: Thread.Sleep);

    /// <summary>Tells the initiator where our server listens.</summary>
    public static (int ExitCode, string Output) AddPortal(string address) => Ask("QAddTargetPortal", address);

    /// <summary>Logs in to one target, which is what makes its disk appear.</summary>
    public static (int ExitCode, string Output) LogIn(string targetName) => Ask("QLoginTarget", targetName);

    /// <summary>Logs one session out, by its id.</summary>
    public static (int ExitCode, string Output) LogOut(string session) => Ask("LogoutTarget", session);

    /// <summary>Takes our portal off the initiator's list. Logs nothing out.</summary>
    public static (int ExitCode, string Output) RemovePortal(string address, int port) =>
        Ask("RemoveTargetPortal", address, port.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The initiator's session id for one target name, or null when there is none.
    /// </summary>
    /// <remarks>
    /// 🔴 NEEDED BECAUSE REMOVING A PORTAL DOES NOT LOG ANYTHING OUT, measured on the
    /// first live run: the portal went away, the tool reported the device released,
    /// and the disk and the session were both still there. Logging out takes a session
    /// id and there is no way to ask for one by target name, so the list is read and
    /// matched.
    ///
    /// Parsed from a tool's printed output, which is fragile and is the honest cost of
    /// staying on one tool rather than adding a dependency. A list that could not be read is
    /// an answer of its own and never "there is no session" - OBS-130.
    ///
    /// 🔴 THE PARSE ITSELF LIVES IN <see cref="InitiatorSessionList"/> AND THAT MOVE HAS
    /// A REASON. Until 2026-09-03 it matched the printed LABELS, which are translated,
    /// so it found nothing on any machine whose interface language is not English and
    /// released devices without ever logging them out. A defect reachable only by running
    /// the tool in another language is a defect nothing guards, so the part that can be
    /// wrong now sits where a test can reach it without a machine at all.
    /// </remarks>
    public static SessionLookup FindSession(string targetName)
    {
        ArgumentNullException.ThrowIfNull(targetName);

        (int code, string output) = ListSessions();
        return code == 0
            ? new SessionLookup(Answered: true, InitiatorSessionList.SessionIdFor(output, targetName))
            : SessionLookup.NotAnswered;
    }

    /// <summary>The ids of the sessions whose target name begins with this prefix, or null when the list could not be read.</summary>
    public static IReadOnlyList<string>? FindSessionsUnder(string targetNamePrefix)
    {
        (int code, string output) = ListSessions();
        return code == 0 ? InitiatorSessionList.SessionIdsUnder(output, targetNamePrefix) : null;
    }

    private static (int ExitCode, string Output) ListSessions() => Ask("SessionList");

    private static (int ExitCode, string Output) Ask(params string[] request) => SystemTool.Run("iscsicli.exe", request);
}
