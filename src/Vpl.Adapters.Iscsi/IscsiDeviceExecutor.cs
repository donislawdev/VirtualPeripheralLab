using System.Net;
using System.Runtime.Versioning;
using ISCSI.Server;
using Vpl.Core;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Creates virtual devices as an iSCSI target in user mode, attached through the
/// initiator Windows already ships.
/// </summary>
/// <remarks>
/// The mechanism chosen by measurement rather than preference - ADR-9 variant 5 and
/// ADR-10. It is the only measured mechanism that delivers removable media, sector
/// level faults and a real file system, and it installs nothing and writes no driver.
///
/// 🔴 THIS TYPE LISTENS ON A SOCKET, which makes it input surface W7 in the threat
/// model and unlike every other surface in the product: the bytes arrive from any
/// process on the machine, at any privilege level, not only from our own initiator.
/// Binding is to 127.0.0.1 and NEVER to a routable address. That is a hard condition,
/// written down in two places, and it is not a default to be overridden.
///
/// WHAT THIS SLICE DOES NOT DO: no partition table, no file system, no fault
/// injection. A device it creates is empty of structure - but not of writes, see
/// below, because a device nobody wrote to is unusable for a reason that took a probe
/// run to find.
///
/// Windows only, declared on the type rather than the assembly. The pure half of
/// this adapter - the bytes a device answers with - is platform neutral and its
/// tests depend on staying that way.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class IscsiDeviceExecutor : IDeviceExecutor, IDisposable
{
    /// <summary>Prefix every serial this tool generates carries.</summary>
    /// <remarks>
    /// Not identity. Identity is the whole serial - a prefix is exactly the kind of
    /// thing a stranger can copy. This is only used to RECOGNISE OUR OWN DEBRIS from
    /// an interrupted run, where being approximately right is the honest best.
    /// </remarks>
    private const string SerialPrefix = "VPL";

    private const string PortalAddress = "127.0.0.1";
    private const int PortalPort = 3260;

    private readonly List<string> _leftovers = [];
    private ISCSIServer? _server;
    private VirtualDisk? _disk;
    private string? _serial;
    private string? _targetName;
    private int _driveNumber = -1;

    /// <summary>How long to wait for Windows to surface a freshly attached device.</summary>
    /// <remarks>
    /// A named limit rather than an unbounded wait. Exceeding it ends as an explicit
    /// "I do not know" - never as a silent skip, and never as a success.
    /// </remarks>
    private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long to wait for the initiator service to actually be running.</summary>
    private static readonly TimeSpan ServiceStartTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// What the initiator was asked to do and what it answered, for a failed run.
    /// </summary>
    /// <remarks>
    /// EVIDENCE, never an explanation. It is printed alongside the tool's own sentence
    /// rather than instead of it, because the system's wording is measured to be
    /// misleading about permissions - but a run that says only "it did not work"
    /// cannot be debugged by the person it happened to.
    /// </remarks>
    public string InitiatorTranscript { get; private set; } = string.Empty;

    private static string Condense(string output) =>
        string.Join(' ', output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public CreateOutcome Create(DeviceProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        // Asked before anything is attempted. Measured: below this bar the system
        // reports that its own iSCSI service DOES NOT EXIST, so a tool that discovered
        // the barrier by failing would repeat a false statement to the user.
        if (!WindowsStorage.IsAdministrator())
        {
            return CreateOutcome.Failed(AdapterMessageKeys.AdministratorRequired, ExitCode.NotEvaluable);
        }

        if (properties.MissingForCreation.Count > 0)
        {
            // Well formed and not carriable out, which is a different failure from a
            // malformed scenario and carries a different code.
            return CreateOutcome.Failed(AdapterMessageKeys.PropertiesMissingForCreation, ExitCode.Data);
        }

        NoteLeftoversFromEarlierRuns();

        _serial = SerialPrefix + Guid.NewGuid().ToString("N")[..13].ToUpperInvariant();
        _targetName = $"iqn.2026-08.dev.vpl:{_serial.ToLowerInvariant()}";

        SectorSizeKind sectorSize = properties.SectorSize!.Value;
        _disk = new VirtualDisk(properties.SizeBytes!.Value, sectorSize.LogicalBytes());

        var target = new VplScsiTarget(_disk, properties, _serial);
        target.AttachIdentity();

        try
        {
            _server = new ISCSIServer();
            _server.AddTarget(new ISCSITarget(_targetName, target));

            // 🔴 Loopback only. A routable address here would publish a writable block
            // device to the network, which is the one thing this surface may never do.
            _server.Start(new IPEndPoint(IPAddress.Loopback, PortalPort));
        }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or IOException)
        {
            return CreateOutcome.Failed(
                AdapterMessageKeys.PortUnavailable, ExitCode.Runtime, _leftovers);
        }

        if (!WindowsStorage.StartInitiatorService(ServiceStartTimeout))
        {
            Dispose();
            return CreateOutcome.Failed(
                AdapterMessageKeys.InitiatorServiceUnavailable, ExitCode.NotEvaluable, _leftovers);
        }

        // Kept so that a failure can show WHAT WAS TRIED rather than only that it did
        // not work. The first live run reported "no disk appeared" and nothing else,
        // which is true and useless - the initiator had refused two commands and their
        // words went nowhere.
        (int portalCode, string portalOutput) =
            WindowsStorage.Run("iscsicli.exe", "QAddTargetPortal", PortalAddress);
        (int loginCode, string loginOutput) =
            WindowsStorage.Run("iscsicli.exe", "QLoginTarget", _targetName);

        InitiatorTranscript =
            $"QAddTargetPortal -> {portalCode}: {Condense(portalOutput)}"
            + $" | QLoginTarget -> {loginCode}: {Condense(loginOutput)}";

        _driveNumber = WaitForOurDrive(_serial);
        if (_driveNumber < 0)
        {
            Dispose();
            return CreateOutcome.Failed(
                AdapterMessageKeys.DeviceNeverAppeared, ExitCode.Runtime, _leftovers);
        }

        return CreateOutcome.Success(new DeviceId(_serial), _leftovers);
    }

    public WriteOutcome Write(DeviceId target, long offset, ReadOnlyMemory<byte> data)
    {
        if (_driveNumber < 0 || !string.Equals(target.Value, _serial, StringComparison.Ordinal))
        {
            // Not ours. The guard above should already have refused, and this says so
            // again rather than writing somewhere on a guess.
            return WriteOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        try
        {
            WindowsStorage.WriteRaw(_driveNumber, offset, data.ToArray());
            return WriteOutcome.Success();
        }
        catch (IOException exception)
        {
            return WriteOutcome.Failed(
                exception.HResult & 0xFFFF, AdapterMessageKeys.WriteFailed, ExitCode.Io);
        }
        catch (UnauthorizedAccessException)
        {
            return WriteOutcome.Failed(5, AdapterMessageKeys.WriteFailed, ExitCode.Io);
        }
    }

    public ReleaseOutcome Release(DeviceId target)
    {
        if (!string.Equals(target.Value, _serial, StringComparison.Ordinal))
        {
            return ReleaseOutcome.Failed(AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        // 🔴 LOGGING OUT COMES FIRST, and the order was learned by getting it wrong.
        // The first live run removed the portal, stopped the target and reported the
        // device released - and left the disk and the session exactly where they were.
        // Removing a portal logs nothing out. Stopping our own server after that just
        // turns a live session into the phantom disk an interrupted run leaves behind.
        string? session = _targetName is null ? null : WindowsStorage.FindSessionId(_targetName);
        if (session is not null)
        {
            WindowsStorage.Run("iscsicli.exe", "LogoutTarget", session);
        }

        WindowsStorage.Run("iscsicli.exe", "RemoveTargetPortal", PortalAddress, PortalPort.ToString(null as IFormatProvider));
        Dispose();

        // 🔴 VERIFIED, NOT DECLARED. The previous version returned success without
        // asking anything, so the machine readable report said the device was released
        // while it was still attached - inviolable rule 1 broken by the very code
        // written to honour it.
        string serial = _serial ?? string.Empty;
        _serial = null;
        _targetName = null;

        // 🔴 THE INITIATOR SERVICE IS LEFT RUNNING, ON PURPOSE, AND NAMED FOR IT.
        // Creating a device starts it, and stopping it again would be the tidy thing
        // to do on a machine nobody else uses. On a QA machine somebody else's storage
        // may be attached through the same service by the time this run ends, and
        // stopping it would disconnect them - the same class of harm inviolable rule
        // 17 exists to prevent, one layer up. Left running and said out loud beats
        // tidy and destructive.
        var residue = new List<string>
        {
            AdapterMessageKeys.TargetEntryRemains,
            AdapterMessageKeys.InitiatorServiceLeftRunning,
        };

        if (serial.Length > 0 && WindowsStorage.FindDriveBySerial(serial) >= 0)
        {
            residue.Add(AdapterMessageKeys.DeviceStillAttached);
            return ReleaseOutcome.Failed(
                AdapterMessageKeys.DeviceStillAttached, ExitCode.Runtime, residue);
        }

        // The cleanup that DID happen is still incomplete by nature, and saying so is
        // the same rule pointing the other way. Measured: the target entry survives
        // removing the portal, iscsicli refuses to remove the target itself, and the
        // entry only disappears when the service restarts. The owner's decision is to
        // name that rather than restart a service other people on the machine share.
        return ReleaseOutcome.Success(residue);
    }

    public void Dispose()
    {
        _server?.Stop();
        _server = null;
        _disk = null;
        _driveNumber = -1;
    }

    /// <summary>Highest sector the device was written to, or -1. For proving a write landed.</summary>
    public long HighestSectorWritten => _disk?.HighestSectorWritten ?? -1;

    /// <summary>
    /// Records what an earlier interrupted run left behind, before this one starts.
    /// </summary>
    /// <remarks>
    /// Measured: an interrupted run leaves a phantom disk reporting no media and a
    /// live session. A run that identified its own device as "the disk that appeared
    /// after I logged in" would adopt that debris. This tool does not do that - it
    /// finds its device by a serial only it knows - but the debris is still REPORTED,
    /// because it means an earlier run did not finish and the next person should know.
    /// </remarks>
    private void NoteLeftoversFromEarlierRuns()
    {
        for (int number = 0; number <= 63; number++)
        {
            string? serial = WindowsStorage.TryReadSerial(number);

            if (serial is not null && serial.StartsWith(SerialPrefix, StringComparison.Ordinal))
            {
                _leftovers.Add(AdapterMessageKeys.LeftoverDeviceFound);
                return;
            }
        }
    }

    private static int WaitForOurDrive(string serial)
    {
        DateTime deadline = DateTime.UtcNow + AttachTimeout;

        while (DateTime.UtcNow < deadline)
        {
            int number = WindowsStorage.FindDriveBySerial(serial);
            if (number >= 0)
            {
                return number;
            }

            Thread.Sleep(500);
        }

        return -1;
    }
}

/// <summary>Translation keys this adapter emits. Never sentences.</summary>
public static class AdapterMessageKeys
{
    public const string AdministratorRequired = "error.device.administratorRequired";
    public const string PropertiesMissingForCreation = "error.device.propertiesMissingForCreation";
    public const string InitiatorServiceUnavailable = "error.device.initiatorServiceUnavailable";
    public const string PortUnavailable = "error.device.portUnavailable";
    public const string DeviceNeverAppeared = "error.device.neverAppeared";
    public const string DeviceNotHeld = "error.device.notHeldByThisRun";
    public const string DeviceStillAttached = "error.device.stillAttachedAfterRelease";
    public const string WriteFailed = "error.device.writeFailed";
    public const string LeftoverDeviceFound = "device.leftoverFound";
    public const string TargetEntryRemains = "device.targetEntryRemains";
    public const string InitiatorServiceLeftRunning = "device.initiatorServiceLeftRunning";
}
