using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>How one device gets to the machine: the initiator logs in to our server, and Windows shows a disk.</summary>
/// <remarks>
/// One per attempt to create a device, and the other end of <see cref="DeviceDeparture"/>. It remembers
/// what THIS attempt asked of the machine, because the teardown undoes that and nothing else.
/// </remarks>
/// <param name="portalAddress">Where our server listens.</param>
/// <param name="portalPort">The port it listens on.</param>
[SupportedOSPlatform("windows")]
internal sealed class DeviceArrival(string portalAddress, int portalPort)
{
    /// <summary>How long to wait for the initiator service to actually be running.</summary>
    private static readonly TimeSpan ServiceStartTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Whether this run got as far as starting the initiator service.</summary>
    /// <remarks>
    /// 🔴 THESE THREE FLAGS EXIST SO THAT CLEANING UP UNDOES WHAT THIS RUN DID AND
    /// NOTHING ELSE. Inviolable rule 2 says a destructive operation touches only what it
    /// declared, and tearing down from a half finished creation is exactly where that is
    /// easy to break: the portal address and port are constants, so removing a portal
    /// this run never added would be reaching for somebody else's leftovers on the
    /// strength of them looking like ours.
    ///
    /// Set on the ATTEMPT rather than on success, and that direction is deliberate. A
    /// login that reported a failure can still have left a session behind, so a flag
    /// that only recorded successes would skip the cleanup exactly when it is needed.
    /// Looking for a session that is not there costs one command and finds nothing.
    /// </remarks>
    public bool ServiceStarted { get; private set; }

    /// <summary>Whether this run asked the initiator to add its portal.</summary>
    public bool PortalAdded { get; private set; }

    /// <summary>Whether this run asked the initiator to log in.</summary>
    public bool LoginAttempted { get; private set; }

    /// <summary>
    /// What the initiator was asked to do and what it answered, for a failed run.
    /// </summary>
    /// <remarks>
    /// EVIDENCE, never an explanation. It is printed alongside the tool's own sentence
    /// rather than instead of it, because the system's wording is measured to be
    /// misleading about permissions - but a run that says only "it did not work"
    /// cannot be debugged by the person it happened to.
    /// </remarks>
    public string Transcript { get; private set; } = string.Empty;

    /// <summary>Starts the initiator's service, unless it is running already.</summary>
    /// <returns>False when it could not be brought up.</returns>
    public bool StartTheService()
    {
        InitiatorServiceStart service = Initiator.StartTheService(ServiceStartTimeout);

        // 🔴 OWNED ONLY WHEN THIS RUN STARTED IT. The teardown tells the person the
        // service was started for this run and left running - on a machine where it was
        // running before, that sentence was false (OBS-125).
        ServiceStarted = service == InitiatorServiceStart.StartedByThisRun;
        return service != InitiatorServiceStart.NotRunning;
    }

    /// <summary>Logs the initiator in to our server and waits for the disk.</summary>
    /// <param name="targetName">The iSCSI name of this run's device.</param>
    /// <param name="serial">This run's serial, which is how its disk is told from every other one.</param>
    /// <param name="notes">Where what an earlier run left is named.</param>
    /// <returns>The number of our disk, or -1 when none appeared in time.</returns>
    public int LogIn(string targetName, string serial, List<string> notes)
    {
        if (RemoveWhatAnEarlierRunLeft() is { } note)
        {
            notes.Add(note);
        }

        // Kept so that a failure can show WHAT WAS TRIED rather than only that it did
        // not work. The first live run reported "no disk appeared" and nothing else,
        // which is true and useless - the initiator had refused two commands and their
        // words went nowhere.
        PortalAdded = true;
        (int portalCode, string portalOutput) = Initiator.AddPortal(portalAddress);

        LoginAttempted = true;
        (int loginCode, string loginOutput) = Initiator.LogIn(targetName);

        Transcript =
            $"QAddTargetPortal -> {portalCode}: {Condense(portalOutput)}"
            + $" | QLoginTarget -> {loginCode}: {Condense(loginOutput)}";

        return AttachWait.ForOurDrive(serial);
    }

    /// <summary>Takes our portal off the initiator's list, once the session is logged out.</summary>
    public void RemoveThePortal() => Initiator.RemovePortal(portalAddress, portalPort);

    /// <summary>Takes away what an interrupted run left with the initiator, and says so - ADR-69.</summary>
    /// <remarks>
    /// Measured: an interrupted run leaves a phantom disk reporting no media and a
    /// live session. A run that identified its own device as "the disk that appeared
    /// after I logged in" would adopt that debris. This tool does not do that - it
    /// finds its device by a serial only it knows - but the debris is still REPORTED,
    /// because it means an earlier run did not finish and the next person should know.
    ///
    /// 🔴 AFTER OUR SERVER IS LISTENING, NEVER BEFORE. While nobody listens on the portal the
    /// initiator is busy reaching for the session it lost, and it answers no question about its
    /// sessions for more than a minute (measured on 2026-12-22).
    /// </remarks>
    private static string? RemoveWhatAnEarlierRunLeft()
    {
        AbandonedDeviceResult left = new AbandonedDevice(
            sessions: () => Initiator.FindSessionsUnder(DeviceNaming.TargetPrefix),
            logOut: session => Initiator.LogOut(session),
            diskIsThere: () => Enumerable.Range(0, 64).Any(number =>
                PhysicalDrive.TryReadSerial(number)?.StartsWith(DeviceNaming.SerialPrefix, StringComparison.Ordinal) == true)).Remove();

        return left switch
        {
            AbandonedDeviceResult.NothingSeen => null,
            AbandonedDeviceResult.Removed => AdapterMessageKeys.EarlierDeviceRemoved,
            _ => AdapterMessageKeys.LeftoverDeviceFound,
        };
    }

    private static string Condense(string output) =>
        string.Join(' ', output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
