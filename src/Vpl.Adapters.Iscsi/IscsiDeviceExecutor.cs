using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using ISCSI.Server;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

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
/// WHAT IT BUILDS: a device with a partition table, a file system when the scenario
/// names one, and two injectable faults - write-error and silent-corruption. What it
/// does NOT build is content, and it cannot LIFT a fault once injected.
///
/// It also READS the device back, bypassing the system cache, because the second of
/// those faults succeeds at every operation and can only be proven by comparing what
/// comes back with what went in.
///
/// Writing to the device is not optional, for a reason that took a probe run to find:
/// a device nobody wrote to appears to Windows as a disk that already carries a
/// layout.
///
/// Windows only, declared on the type rather than the assembly. The pure half of
/// this adapter - the bytes a device answers with - is platform neutral and its
/// tests depend on staying that way.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class IscsiDeviceExecutor : IDeviceExecutor, IDeviceReadings, IDisposable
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
    private VplScsiTarget? _target;
    private string? _serial;
    private string? _targetName;
    private int _driveNumber = -1;

    /// <summary>This run's serial for confirming the disk an operation acts through.</summary>
    /// <remarks>
    /// Empty once the serial is gone, and empty matches nothing (<see cref="DriveIdentity"/>),
    /// so an operation that arrives after the teardown cleared it refuses rather than acting
    /// on whatever holds the number - W16.
    /// </remarks>
    private string Serial => _serial ?? string.Empty;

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
    private bool _serviceStarted;

    private bool _portalAdded;

    private bool _loginAttempted;

    /// <summary>Whether the last teardown gave up with this run's iSCSI session still listed.</summary>
    /// <remarks>Set by every teardown, read by <see cref="Release"/> right after it (OBS-107).</remarks>
    private bool _sessionLeftBehind;

    /// <summary>How long to wait for Windows to surface a freshly attached device.</summary>
    /// <remarks>
    /// A named limit rather than an unbounded wait. Exceeding it ends as an explicit
    /// "I do not know" - never as a silent skip, and never as a success.
    /// </remarks>
    private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long to wait between two looks for the attached drive and for its volume.</summary>
    /// <remarks>
    /// Each look is a handful of handle opens or one volume enumeration - no WMI - so a short step
    /// costs little and the device is used as soon as Windows has it. At 500 ms a run waited about
    /// 0.6 s here for a disk that had appeared long before the next look (measured 2026-12-15,
    /// ETW trace of a run, tools/sondy/czas-tworzenia).
    /// </remarks>
    private static readonly TimeSpan AttachPollStep = TimeSpan.FromMilliseconds(100);

    /// <summary>How long to wait for the initiator service to actually be running.</summary>
    private static readonly TimeSpan ServiceStartTimeout = TimeSpan.FromSeconds(20);

    /// <summary>How long a refused logout is asked again before the release reports the device attached - OBS-107.</summary>
    /// <remarks>
    /// Paid only when the first logout is refused. Measured 2026-12-08 on the test machine: a logout
    /// the volume vetoes came back after 4 to 10 seconds, so this allows three to five attempts, and
    /// the release waits at most one more attempt past it. A volume held open for the whole release
    /// ended the run in 58 s, with the sentence about it. A volume let go after about 20 s was
    /// released on the third try.
    /// </remarks>
    private static readonly TimeSpan LogoutPatience = TimeSpan.FromSeconds(30);

    /// <summary>The pause between two logouts of the same session.</summary>
    private static readonly TimeSpan LogoutRetryPause = TimeSpan.FromSeconds(1);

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

    /// <summary>
    /// The file system Windows reports on the created device, or null when there is
    /// none.
    /// </summary>
    /// <remarks>
    /// Read from the volume rather than copied from the request, so it can DIFFER
    /// from what the scenario asked for. That difference is the whole reason this
    /// property exists: it is evidence, not an echo.
    /// </remarks>
    public string? CreatedFileSystem { get; private set; }

    /// <summary>The exception that ended the last attempt to create, or null when none did.</summary>
    /// <remarks>
    /// EVIDENCE beside the sentence, like InitiatorTranscript. The key says what happened in
    /// this tool's words, and only the exception knows which call threw - for a failure
    /// nobody expected, that is the part a repair starts from. Kept as the exception rather
    /// than text so that each surface decides how much of it a person sees.
    /// </remarks>
    public Exception? CreationFailure { get; private set; }

    private TeardownProgress _teardown;

    /// <summary>The folder this attempt mounts the device in, full and without a trailing separator, or null - ADR-64.</summary>
    private string? _mountFolder;

    /// <summary>Whether this attempt created the folder, which is the only reason it may remove it.</summary>
    private bool _mountFolderCreated;

    /// <summary>Whether this attempt mounted the device in the folder, which is the only reason it unmounts.</summary>
    private bool _mountPathAdded;

    /// <summary>The storage provider's status for mounting in the folder, or null when nothing was asked.</summary>
    public uint? LastMountPathStatus { get; private set; }

    /// <inheritdoc/>
    /// <remarks>Read back from the partition, never echoed from the profile: the mount can have failed.</remarks>
    public string? MountPath =>
        _mountFolder is { } folder && _driveNumber >= 0 && WindowsStorage.CarriesMountPath(_driveNumber, Serial, folder)
            ? folder
            : null;

    private static string Condense(string output) =>
        string.Join(' ', output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public CreateOutcome Create(DeviceProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        // 🔴 ASKED FIRST OF ALL, BECAUSE THE ANSWER DECIDES WHETHER ANY OF THE REST MAY
        // RUN AT ALL. Without it a second call overwrote the server, the disk and the
        // target of the first one, leaving the earlier server running with nothing
        // holding a reference to it - a device attached that nothing could release.
        //
        // ⚠️ IT IS REACHABLE AND WAS NOT THEORETICAL. The create screen keeps one
        // executor and reuses it, so a failed attempt followed by a second press of the
        // button went straight down this path. The second attempt then failed with "the
        // port is already in use", which was true and maximally misleading: the port was
        // held by the first attempt of the same window.
        if (_target is not null)
        {
            return CreateOutcome.Failed(AdapterMessageKeys.ExecutorAlreadyHolds, ExitCode.Runtime);
        }

        BeginAttempt();

        // 🔴 NOTHING THIS ATTEMPT BUILT MAY OUTLIVE AN EXCEPTION FROM IT - W12, OBS-83. Every
        // failure this method REPORTS tears down what it did. One it did not expect escaped
        // instead, and both surfaces then had nothing to release with: the command line
        // stopped the server in its `using` and left the session, and the create screen
        // never learned the device's name. The catch is everything for the reason LastResort
        // gives for its own, and it is not a habit to copy: here an escaping exception is
        // what turns a live session into a disk nobody will take down.
        try
        {
            return CreateOnAFreshAttempt(properties);
        }
#pragma warning disable CA1031 // everything: a throw that escapes leaves a device attached that nobody will release
        catch (Exception failure)
#pragma warning restore CA1031
        {
            return AfterAThrow(failure);
        }
    }

    /// <summary>Whether this process holds the rights creating a device needs.</summary>
    /// <remarks>
    /// The very question creating asks first, public so that a screen can say so before anybody
    /// presses Run - from the same check that would refuse the creation, never from a second one
    /// that could disagree with it.
    /// </remarks>
    public static bool HasCreationRights() => WindowsStorage.IsAdministrator();

    /// <summary>Everything creating does once the executor knows it holds nothing.</summary>
    private CreateOutcome CreateOnAFreshAttempt(DeviceProperties properties)
    {
        // Asked before anything is attempted. Measured: below this bar the system
        // reports that its own iSCSI service DOES NOT EXIST, so a tool that discovered
        // the barrier by failing would repeat a false statement to the user.
        if (!HasCreationRights())
        {
            return CreateOutcome.Failed(AdapterMessageKeys.AdministratorRequired, ExitCode.NotEvaluable);
        }

        if (properties.MissingForCreation.Count > 0)
        {
            // Well formed and not carriable out, which is a different failure from a
            // malformed scenario and carries a different code.
            return CreateOutcome.Failed(Vpl.Core.Scenarios.DeviceRefusalKeys.PropertiesMissingForCreation, ExitCode.Data);
        }

        // 🔴 THE NAMED LETTER IS CHECKED BEFORE ANYTHING EXISTS, and this is the cheapest
        // refusal in the whole method. A scenario naming a letter that somebody else's
        // disk holds would otherwise start a service, log in a session, write a partition
        // table and format a volume, only to be told at the end that the letter is taken -
        // leaving a person with a status code and a device to clean up after.
        //
        // ⚠️ It lives here rather than in a surface so that every caller gets it. Two
        // copies of this check, in the two commands that create devices, would drift the
        // first time a third one arrives.
        //
        // It is a check and never a guarantee: the letter can be taken in the moment
        // between this answer and the assignment, which is why the assignment still
        // handles "already in use" of its own.
        if (properties.DriveLetter is { Kind: DriveLetterKind.Specific } named
            && !WindowsStorage.IsDriveLetterFree(named.Letter))
        {
            return CreateOutcome.Failed(AdapterMessageKeys.DriveLetterAlreadyInUse, ExitCode.Data);
        }

        // 🔴 THE FOLDER IS SETTLED BEFORE ANYTHING EXISTS - ADR-64, for the reason the letter is
        // checked above. A folder that holds files, belongs to somebody's mounted volume or is a
        // link refuses here, before a service starts or a session logs in. A missing folder is
        // created here and is the one thing this attempt makes on the person's disk before the
        // device, which is why every later failure path goes through TearDown and removes it.
        if (properties.MountPath is { } wantedFolder && SettleTheMountFolder(wantedFolder) is { } folderRefusal)
        {
            return CreateOutcome.Failed(folderRefusal, ExitCode.Data, [.. _leftovers]);
        }

        NoteLeftoversFromEarlierRuns();

        _serial = SerialPrefix + Guid.NewGuid().ToString("N")[..13].ToUpperInvariant();
        _targetName = $"iqn.2026-08.dev.vpl:{_serial.ToLowerInvariant()}";

        SectorSizeKind sectorSize = properties.SectorSize!.Value;

        // 🔴 THE ONE FAILURE THE READER CANNOT PREDICT - ADR-35. A size beyond what any
        // machine could back is refused while the scenario is read, before a service is
        // started. This is the other half: a size that IS backable in principle and is
        // not backable HERE, because the device lives in memory and this machine has
        // less of it. Only the machine can answer that, and only at this moment.
        //
        // Caught rather than left to escape. An out of memory exception normally means
        // the process is finished, and this one does not: the allocation that failed is a
        // single known request whose size came out of somebody's file, nothing else has
        // been built yet, and the honest answer is a sentence naming the size. Letting it
        // through would print a stack trace at a person holding a scenario.
        try
        {
            _disk = new VirtualDisk(properties.SizeBytes!.Value, sectorSize.LogicalBytes());
        }
        catch (Exception failure) when (failure is OutOfMemoryException or OverflowException)
        {
            return CreateOutcome.Failed(
                AdapterMessageKeys.DeviceTooLargeForThisMachine, ExitCode.Runtime);
        }

        // THE PARTITION TABLE IS WRITTEN BEFORE THE DEVICE IS VISIBLE, and the order
        // is the point rather than tidiness. Windows reads sector zero when the
        // initiator logs in and decides then whether the disk carries a layout. A
        // record written afterwards would need a rescan to be noticed, and the run
        // that measured this project's first device already learned that neither
        // Update-HostStorageCache nor a diskpart rescan reliably re-reads it.
        //
        // Written into our own buffer, so nothing touches the machine's storage. That
        // is why the backing store is an array rather than a file - inviolable rule 17
        // is easier to keep than to enforce.
        if (PartitionTableBytes.FitsAPartition(properties))
        {
            _disk.WriteSectors(0, PartitionTableBytes.Build(properties, DiskSignature(_serial)));
        }

        var target = new VplScsiTarget(_disk, properties, _serial);
        target.AttachIdentity();
        _target = target;

        try
        {
            _server = new ISCSIServer();

            // ONE SESSION PER DEVICE (ADR-28). Not authentication - D30 settled that the
            // target authenticates nobody, because the library has no CHAP and adding it
            // would mean forking. This closes the likeliest case instead: the tool logs in
            // straight away, so for almost the whole life of the device a session already
            // exists, and a comer who learned the target name from discovery is turned
            // away. Discovery DOES hand out that name - measured 2026-08-29.
            var iscsiTarget = new ISCSITarget(_targetName, target);

            // 🔴 THE HANDLERS HOLD THE ADMISSION ITSELF, NEVER A FIELD. A field would be
            // read AT THE MOMENT THE EVENT ARRIVES, and putting the device down would have
            // set it to null by then. Logging a session out is a deliberate step of the
            // teardown, so a session termination event is not merely possible in that
            // window - it is provoked there. The null it would find ends the process,
            // because the event runs on one of the library's threads.
            var admission = new DeviceAdmission();
            iscsiTarget.OnAuthorizationRequest += (_, e) => e.Accept = admission.Admit(e.ISID);
            iscsiTarget.OnSessionTermination += (_, e) => admission.Release(e.ISID);
            _server.AddTarget(iscsiTarget);

            // 🔴 Loopback only. A routable address here would publish a writable block
            // device to the network, which is the one thing this surface may never do.
            _server.Start(new IPEndPoint(IPAddress.Loopback, PortalPort));
        }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or IOException)
        {
            // 🔴 TORN DOWN RATHER THAN ABANDONED. This was the one failure path that
            // cleaned up nothing at all: the server had already been assigned and may
            // have been partly started, and leaving it there is what turned a single
            // failed attempt into a port that stayed occupied for the life of the
            // process - and then explained itself as somebody else's interrupted run.
            _leftovers.AddRange(TearDown());
            return CreateOutcome.Failed(
                AdapterMessageKeys.PortUnavailable, ExitCode.Runtime, [.. _leftovers]);
        }

        InitiatorServiceStart service = WindowsStorage.StartInitiatorService(ServiceStartTimeout);
        if (service == InitiatorServiceStart.NotRunning)
        {
            _leftovers.AddRange(TearDown());
            return CreateOutcome.Failed(
                AdapterMessageKeys.InitiatorServiceUnavailable, ExitCode.NotEvaluable, [.. _leftovers]);
        }

        // 🔴 OWNED ONLY WHEN THIS RUN STARTED IT. The teardown tells the person the
        // service was started for this run and left running - on a machine where it was
        // running before, that sentence was false (OBS-125).
        _serviceStarted = service == InitiatorServiceStart.StartedByThisRun;

        // Kept so that a failure can show WHAT WAS TRIED rather than only that it did
        // not work. The first live run reported "no disk appeared" and nothing else,
        // which is true and useless - the initiator had refused two commands and their
        // words went nowhere.
        _portalAdded = true;
        (int portalCode, string portalOutput) =
            WindowsStorage.Run("iscsicli.exe", "QAddTargetPortal", PortalAddress);

        _loginAttempted = true;
        (int loginCode, string loginOutput) =
            WindowsStorage.Run("iscsicli.exe", "QLoginTarget", _targetName);

        InitiatorTranscript =
            $"QAddTargetPortal -> {portalCode}: {Condense(portalOutput)}"
            + $" | QLoginTarget -> {loginCode}: {Condense(loginOutput)}";

        _driveNumber = WaitForOurDrive(_serial);
        if (_driveNumber < 0)
        {
            // 🔴 THIS PATH RUNS AFTER A SUCCESSFUL LOGIN AND THAT IS WHY IT MATTERS MOST.
            // The session is live by the time we get here. Stopping our own server and
            // walking away turned that live session into precisely the phantom disk this
            // same class detects and reports as somebody else's interrupted run.
            _leftovers.AddRange(TearDown());
            return CreateOutcome.Failed(
                AdapterMessageKeys.DeviceNeverAppeared, ExitCode.Runtime, [.. _leftovers]);
        }

        // The file system is created only when the scenario asked for one. Silence
        // means an unformatted device, not missing information - ADR-27 - and RAW is
        // in the format's own vocabulary, so this is a state a scenario can ask for
        // on purpose rather than a gap.
        string? apiName = FileSystemNames.ToApiName(properties.FileSystem);
        if (apiName is not null)
        {
            if (!FormatOurDrive(apiName, properties.VolumeLabel))
            {
                // The device exists and is not what the scenario asked for. Reported
                // as a failure rather than as a success with a note, because a run
                // that hands back a device with the wrong file system has produced
                // evidence about the wrong thing.
                //
                // The device exists and is visible to the system on this path, so the
                // teardown has the most to undo of any of them.
                _leftovers.AddRange(TearDown());
                return CreateOutcome.Failed(
                    AdapterMessageKeys.FileSystemNotCreated, ExitCode.Runtime, [.. _leftovers]);
            }

            // Succeeded, and possibly not with what was asked for. FAT12 and FAT16
            // share one API name and the width is chosen by volume size, so this is
            // the only place the difference can be noticed at all.
            CreatedFileSystem = _driveNumber >= 0
                && WindowsStorage.FindVolumePath(_driveNumber, Serial) is { } created
                ? WindowsStorage.ReadFileSystemName(created)
                : null;

            if (!FileSystemNames.Matches(properties.FileSystem, CreatedFileSystem))
            {
                _leftovers.Add(AdapterMessageKeys.FileSystemDiffers);
            }
        }

        // 🔴 THE LETTER ARRIVES WITH THE VOLUME, NOT WITH THE DISK - measured for W18. On
        // `test` the disk was visible 440 ms before its volume, and the letter Windows gives
        // came in the same sample as the volume, every time. Formatting has already waited
        // for the volume. A device left unformatted had not, so its letter was asked about
        // while Windows was still on its way to giving one - and a none read there found
        // nothing to take away.
        //
        // ⚠️ THE COST LIES ON ONE PATH, AND IT IS NAMED: a partition the system never
        // mounts waits out the whole attach limit here before the run goes on.
        if (apiName is null && PartitionTableBytes.FitsAPartition(properties))
        {
            _ = WaitForOurVolume();
        }

        // 🔴 AFTER THE FILE SYSTEM AND NEVER BEFORE, so that formatting, which works through
        // the volume path, is done with the volume before its access paths change.
        // ⚠️ The reason given here until W18 - that the volume exists only once something
        // has been formatted onto it - was wrong: the W18 probe measured an unformatted
        // volume, letter and all, the moment the disk came up.
        //
        // 🔴 EVERY REQUEST GOES THROUGH HERE, NONE INCLUDED - W18, B07. Until then only a
        // request for a letter was acted on, and Windows had already given the volume one
        // of its own, so a scenario saying none - or saying nothing, which means the same
        // (ADR-34) - came up with a letter.
        if (SettleTheDriveLetter(properties.DriveLetter ?? RequestedDriveLetter.None) is { } refusal)
        {
            // The device exists and cannot be reached the way the scenario asked. That
            // is a failure rather than a success with a note: an application pointed at
            // a letter that never appeared writes somewhere else entirely, and the run
            // would report evidence about the wrong medium.
            //
            // ⚠️ THE AUDIT THAT FOUND THE OTHER FOUR PATHS MISSED THIS ONE, because it
            // arrived with the drive letter slice after that reading. Counting the paths
            // is worth doing again whenever one is added, rather than trusting a list.
            _leftovers.AddRange(TearDown());
            return CreateOutcome.Failed(refusal, ExitCode.Runtime, [.. _leftovers]);
        }

        // 🔴 THE FOLDER AFTER THE LETTER, for the reason the letter comes after the file system:
        // each step works through the volume as the one before left it. A mount that failed is a
        // failure rather than a note - an application pointed at that folder would write into the
        // folder itself, on the person's own disk, and the run would report evidence about a
        // medium the application never touched.
        if (_mountFolder is { } mountFolder)
        {
            uint? mounted = WindowsStorage.AddMountPath(_driveNumber, Serial, mountFolder);
            LastMountPathStatus = mounted;

            if (mounted != 0)
            {
                _leftovers.AddRange(TearDown());
                return CreateOutcome.Failed(AdapterMessageKeys.MountPathNotAdded, ExitCode.Runtime, [.. _leftovers]);
            }

            _mountPathAdded = true;
        }

        // 🔴 SAID OUT LOUD RATHER THAN ASSUMED. Everything above can succeed while the
        // system quietly declines to read the partition table that was written, and for a
        // fortnight that is exactly what happened on every 4Kn device. Inviolable rule 1
        // is the reason this is here: a run that produced a device other than the one it
        // described has to say so.
        //
        // A NOTE RATHER THAN A FAILURE, deliberately. The device is usable and the fault
        // evidence stays valid, because faults are injected at sector level and do not go
        // through the partition table at all. Turning this into a failure would throw away
        // sound evidence over a layout the run may not have needed. The report carries the
        // measured layout either way, so nothing is hidden by the softer treatment.
        //
        // 🔴 STORED RATHER THAN RE-READ, unlike its two siblings, and the difference is
        // deliberate. The note below and the field in the report have to be two views of
        // ONE measurement. Asking the system twice would let a run print "the layout was
        // not adopted" next to a layout that matches, and a reader could not tell which
        // half to believe.
        ObservedLayout = _driveNumber >= 0
            ? WindowsStorage.ReadObservedLayout(_driveNumber, Serial)
            : ObservedLayout.Unknown;

        // Null means the system could not be asked, which accuses nobody.
        if (PartitionTableBytes.LayoutAdopted(properties, ObservedLayout) == false)
        {
            _leftovers.Add(AdapterMessageKeys.LayoutNotAdopted);
        }

        return CreateOutcome.Success(new DeviceId(_serial), [.. _leftovers]);
    }

    /// <summary>Clears what an earlier attempt on this executor left in its evidence.</summary>
    /// <remarks>
    /// 🔴 THE LIST WAS NEVER CLEARED AND EVERY OUTCOME HELD THE LIST ITSELF - OBS-83. The
    /// create screen reuses one executor, so a second attempt after a failed one reported
    /// the first attempt's leftovers as its own. Each outcome now gets a copy and each
    /// attempt starts empty, along with the rest of what one attempt records about itself.
    /// </remarks>
    private void BeginAttempt()
    {
        _leftovers.Clear();
        _teardown = TeardownProgress.NotStarted;
        CreationFailure = null;
        InitiatorTranscript = string.Empty;
        CreatedFileSystem = null;
        ObservedLayout = ObservedLayout.Unknown;
        DriveLetterBeforeAssignment = null;
        LastDriveLetterStatus = null;
        LastDriveLetterRemovalStatus = null;
        LastMountPathStatus = null;
        _mountFolder = null;
        _mountFolderCreated = false;
        _mountPathAdded = false;

        // A new device has no ballast and no free space read yet. The previous attempt's
        // teardown gave its ballast back, so only the record is left to clear.
        lock (_ballastGate)
        {
            _ballast = null;
            _ballastVolume = null;
            _ballastReleased = false;
            _faultFreeBytes = null;
        }
    }

    /// <summary>Makes the named folder ready for the device, or says why it cannot be - ADR-64.</summary>
    /// <remarks>
    /// The owner's decisions of 2026-11-30, one per state. A missing folder is created (its parent
    /// must exist, so a typo cannot grow a tree) and removed afterwards. A dead mount point - what a
    /// run that never released leaves, which Windows would otherwise fill with the next device of the
    /// same identity - is cleared and said. Everything else that is not an empty plain folder is
    /// refused, because each of them belongs to something this run did not make.
    /// </remarks>
    /// <returns>A refusal key, or null when the folder is ready.</returns>
    private string? SettleTheMountFolder(string wanted)
    {
        string folder;

        try
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(wanted));
        }
        catch (Exception unreadable) when (unreadable is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive;
        }

        switch (MountFolders.Inspect(folder))
        {
            case MountFolderState.EmptyFolder:
                break;

            case MountFolderState.Missing:
                try
                {
                    Directory.CreateDirectory(folder);
                    _mountFolderCreated = true;
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    return AdapterMessageKeys.MountFolderNotCreated;
                }

                break;

            case MountFolderState.DeadMountPoint:
                if (!MountFolders.ClearDeadMountPoint(folder) || MountFolders.Inspect(folder) != MountFolderState.EmptyFolder)
                {
                    return AdapterMessageKeys.MountFolderLeftoverNotCleared;
                }

                _leftovers.Add(AdapterMessageKeys.MountFolderLeftoverCleared);
                break;

            case MountFolderState.FolderWithContent:
                return AdapterMessageKeys.MountFolderNotEmpty;

            case MountFolderState.LiveMountPoint:
                return AdapterMessageKeys.MountFolderInUse;

            case MountFolderState.ParentMissing:
                return AdapterMessageKeys.MountFolderParentMissing;

            case MountFolderState.NotAPlainFolder:
                return AdapterMessageKeys.MountFolderNotAPlainFolder;

            case MountFolderState.NotOnALocalNtfsDrive:
            default:
                return AdapterMessageKeys.MountFolderNotOnALocalNtfsDrive;
        }

        _mountFolder = folder;
        return null;
    }

    /// <summary>Leaves the folder as the run found it, or says what is still there - ADR-64.</summary>
    /// <remarks>
    /// Runs after the session is logged out, so a mount the partition could not take back has become
    /// a dead mount point by now and is cleared the way a leftover from an earlier run is. The folder
    /// is removed only when this run created it and it is empty and plain again. Anything written
    /// into it in the meantime stays where it is, and that is said rather than deleted.
    /// </remarks>
    private List<string> PutTheFolderBack(string folder)
    {
        var residue = new List<string>(1);

        MountFolderState state = MountFolders.Inspect(folder);

        if (state == MountFolderState.DeadMountPoint && !MountFolders.ClearDeadMountPoint(folder))
        {
            residue.Add(AdapterMessageKeys.MountPointLeftInFolder);
            return residue;
        }

        if (state == MountFolderState.LiveMountPoint)
        {
            residue.Add(AdapterMessageKeys.MountPointLeftInFolder);
            return residue;
        }

        if (_mountFolderCreated)
        {
            if (MountFolders.Inspect(folder) == MountFolderState.EmptyFolder)
            {
                try
                {
                    Directory.Delete(folder);
                }
                catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
                {
                    residue.Add(AdapterMessageKeys.MountFolderNotRemoved);
                }
            }
            else if (MountFolders.Inspect(folder) != MountFolderState.Missing)
            {
                residue.Add(AdapterMessageKeys.MountFolderNotRemoved);
            }
        }

        return residue;
    }

    /// <summary>Takes down what a creation that threw had built, and says so.</summary>
    /// <remarks>
    /// A teardown that had already started is not started again. If it finished, what it
    /// left is already listed. If it stopped halfway, the device may still be attached and
    /// the residue says exactly that. The second catch is everything for the same reason
    /// as the first: it runs while a failure is already being handled.
    /// </remarks>
    private CreateOutcome AfterAThrow(Exception failure)
    {
        CreationFailure = failure;

        if (_teardown == TeardownProgress.NotStarted)
        {
            try
            {
                _leftovers.AddRange(TearDown());
            }
#pragma warning disable CA1031 // everything: this runs while a failure is already being handled
            catch (Exception)
#pragma warning restore CA1031
            {
                _leftovers.Add(AdapterMessageKeys.CreationCleanupIncomplete);
            }
        }
        else if (_teardown == TeardownProgress.Started)
        {
            _leftovers.Add(AdapterMessageKeys.CreationCleanupIncomplete);
        }

        return CreateOutcome.Failed(AdapterMessageKeys.CreationThrew, ExitCode.Runtime, [.. _leftovers]);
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
            WindowsStorage.WriteRaw(_driveNumber, target.Value, offset, data.ToArray());
            return WriteOutcome.Success();
        }
        catch (NotOurDriveException)
        {
            // The number no longer holds our device, so this is the refusal above arriving
            // late rather than a write our device turned down - W16.
            return WriteOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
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

    /// <summary>How many operations the injected fault has actually refused.</summary>
    /// <remarks>
    /// Zero until a fault is armed AND something asks the device to do the thing it
    /// refuses. That gap is the point: a run may only report a fault as injected on
    /// the strength of this number, never on the strength of having armed one.
    /// </remarks>
    public long RefusedOperations => _target?.RefusedOperations ?? 0;

    /// <inheritdoc/>
    /// <remarks>
    /// 🔴 READ IT BEFORE RELEASING, like every other number this executor carries. The
    /// release tears the target down and this then answers zero, which is the same
    /// answer as "the application never touched the device" - the one reading a report
    /// must never confuse with the other.
    /// </remarks>
    public long ServedOperations => _target?.ServedOperations ?? 0;

    /// <inheritdoc/>
    public long AlteredBytes => _target?.AlteredBytes ?? 0;

    /// <inheritdoc />
    public long DelayedOperations => _target?.DelayedOperations ?? 0;

    public long FrequencyCandidates => _target?.FrequencyCandidates ?? 0;

    public long FrequencyStrikes => _target?.FrequencyStrikes ?? 0;

    /// <inheritdoc />
    public long UnflushedBytes => _target?.UnflushedBytes ?? 0;

    /// <inheritdoc />
    public long FlushedBytes => _target?.FlushedBytes ?? 0;

    /// <inheritdoc />
    public long FlushRequests => _target?.FlushRequests ?? 0;

    /// <summary>The drive letter this device really got, or null when it has none.</summary>
    /// <remarks>
    /// Read from the partition after the assignment rather than remembered from the
    /// request. With "auto" nobody knows the answer in advance, and with a named letter
    /// the assignment can have failed - so echoing the request would put the wrong value
    /// in the one field an application is going to be pointed at.
    ///
    /// 🔴 READ IT BEFORE RELEASING, like every other fact this executor carries. The
    /// release tears the partition down and this then answers null, which is the same
    /// answer as "no letter was ever assigned".
    /// </remarks>
    public char? AssignedDriveLetter =>
        _driveNumber >= 0 ? WindowsStorage.ReadDriveLetter(_driveNumber, Serial) : null;

    /// <inheritdoc/>
    /// <remarks>Found the way every other reading of the volume is, by disk number and this run's serial (W16).</remarks>
    public string? VolumeDeviceName =>
        _driveNumber >= 0 && WindowsStorage.FindVolumePath(_driveNumber, Serial) is { } volume
            ? WindowsStorage.DeviceNameOf(volume)
            : null;

    /// <summary>What the system reports about this device's layout, read rather than assumed.</summary>
    /// <remarks>
    /// 🔴 THE THIRD FACT READ BACK INSTEAD OF ECHOED, and the last of the three to arrive.
    /// The file system and the drive letter have been read from the system since they
    /// existed. The layout was not read at all, so a device whose partition table Windows
    /// would not accept produced a report that looked perfect. Measured 2026-09-03, and
    /// true of every 4Kn device this tool had ever made.
    ///
    /// 🔴 READ IT BEFORE RELEASING, like its two siblings. Afterwards there is no disk
    /// left to ask and the answer would be "could not be read" on every successful run.
    /// </remarks>
    public ObservedLayout ObservedLayout { get; private set; } = ObservedLayout.Unknown;

    /// <inheritdoc />
    /// <remarks>
    /// Asked of the partition table code, which is the one place that knows what this tool
    /// declared - the reading port only carries the question to it.
    /// </remarks>
    public bool? LayoutAdopted(DeviceProperties planned) =>
        PartitionTableBytes.LayoutAdopted(planned, ObservedLayout);

    /// <inheritdoc />
    /// <remarks>Named after the technology here and after the role on the port.</remarks>
    string IDeviceReadings.CreationTranscript => InitiatorTranscript;

    /// <summary>
    /// Leaves the device with the letter the scenario asked for, or with none when it asked
    /// for none, or names why it could not.
    /// </summary>
    /// <remarks>
    /// The status codes come from the storage provider and each one is a different
    /// repair for whoever reads the report: the letter is taken, the letter is not a
    /// letter, this process may not assign one. Collapsing them into "it failed" would
    /// hand a person a dead end.
    ///
    /// ⚠️ The letter being free was already checked before any of this was created, and
    /// this is still here: between that answer and this call, any process on the machine
    /// can take it. The early check buys a cheap refusal and a good message, this one
    /// buys correctness, and neither replaces the other.
    ///
    /// 🔴 A LETTER THAT WILL NOT COME OFF A NONE DEVICE IS A NOTE, NOT A FAILURE - owner's
    /// decision for W18. Nothing is pointed at that letter, so the application under test
    /// and the fault evidence are untouched, and the report names the letter the device
    /// really carries. A named letter that cannot be given stays a failure, because an
    /// application pointed at it would write somewhere else entirely.
    ///
    /// ⚠️ WHAT TAKING IT AWAY LEAVES ON THE MACHINE, measured for W18: a removable device of
    /// ours comes back as the same volume every run, and Windows remembers that it was left
    /// without a letter - the next run of ANY version then gets none from Windows. A fixed
    /// device comes back as a new volume every run and is given a letter again each time.
    /// Neither touches anything but our own device, and a request for a letter is still
    /// answered, because it asks for one rather than waiting to be given one.
    /// </remarks>
    /// <returns>A message key when it failed, or null when the device carries what was asked for.</returns>
    private string? SettleTheDriveLetter(RequestedDriveLetter wanted)
    {
        char? named = wanted.Kind == DriveLetterKind.Specific ? wanted.Letter : null;

        // 🔴 WINDOWS MAY HAVE GOT THERE FIRST, and this whole branch exists because of a
        // measurement rather than a design. A device asking for a named letter failed
        // with status 42012, "cannot assign multiple drive letters to a partition": the
        // system had already given the fresh volume a letter of its own choosing before
        // the tool asked for one. A version that only ever ADDS an access path can
        // therefore never honour a scenario that names a letter - nor one that names none.
        char? already = WindowsStorage.ReadDriveLetter(_driveNumber, Serial);
        DriveLetterBeforeAssignment = already;

        // "auto" with any letter, a named letter that is already there, none with nothing
        // there. Taking a letter away to put an identical request in its place would be
        // work with no observable difference and one more way to fail.
        if (wanted.IsSatisfiedBy(already))
        {
            return null;
        }

        if (already is { } existing)
        {
            // What is there has to go: none asked for nothing, and a named letter that
            // differs has to REPLACE it. The scenario named it, and a device answering on a
            // different letter is a device the application under test will not find.
            uint? removed = WindowsStorage.RemoveDriveLetter(_driveNumber, Serial, existing);
            LastDriveLetterRemovalStatus = removed;

            if (removed != 0)
            {
                if (!wanted.WantsOne)
                {
                    _leftovers.Add(AdapterMessageKeys.DriveLetterNotRemoved);
                    return null;
                }

                return AdapterMessageKeys.DriveLetterNotAssigned;
            }
        }

        if (!wanted.WantsOne)
        {
            return null;
        }

        uint? code = WindowsStorage.AssignDriveLetter(_driveNumber, Serial, named);

        // 🔴 KEPT WHATEVER IT WAS, and this line exists because of a real measurement.
        // The first version reported "the storage layer did not say why" for a code the
        // storage layer HAD given - the sentence was about our own switch not naming it,
        // and it sent the reader looking for a fault in the wrong place. A number that
        // can be looked up in the documentation is evidence, and the sentence that says
        // "no reason given" has to be reserved for when there really is none.
        LastDriveLetterStatus = code;

        return code switch
        {
            0 => null,
            null => AdapterMessageKeys.DriveLetterPartitionMissing,
            DriveLetterAlreadyInUse => AdapterMessageKeys.DriveLetterAlreadyInUse,
            DriveLetterNotValid => AdapterMessageKeys.DriveLetterNotValid,
            AccessDenied => AdapterMessageKeys.DriveLetterAccessDenied,
            InvalidParameter => AdapterMessageKeys.DriveLetterNotValid,
            _ => AdapterMessageKeys.DriveLetterNotAssigned,
        };
    }

    /// <summary>
    /// The status the storage provider last gave for ADDING a drive letter, or null when
    /// it was never asked.
    /// </summary>
    /// <remarks>
    /// Raw evidence, in the same spirit as the initiator transcript: our sentence says
    /// what happened in words a person can act on, and this says exactly what the system
    /// answered so that the words can be checked against the documentation.
    ///
    /// 🔴 ONLY THE ADDING, SINCE W18. A failed removal used to land here too, and the
    /// sentence printed beside it sends the reader to the AddAccessPath table - the wrong
    /// table for that number. The removal has its own property below.
    /// </remarks>
    public uint? LastDriveLetterStatus { get; private set; }

    /// <summary>
    /// The status the storage provider last gave for TAKING a drive letter away, or null
    /// when nothing was taken away.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="LastDriveLetterStatus"/> because the two calls answer from
    /// two different tables, and a number is only evidence beside the right one.
    /// </remarks>
    public uint? LastDriveLetterRemovalStatus { get; private set; }

    /// <summary>
    /// The letter Windows had already given the volume before we asked, or null.
    /// </summary>
    /// <remarks>
    /// Evidence for the one thing this slice measured and did not expect: the system
    /// assigns a letter to a freshly formatted removable volume on its own, and it does
    /// it before the tool gets a chance to. A report that only showed the final letter
    /// would hide whether the tool chose it or merely accepted it.
    ///
    /// Read for every request since W18, none included, so on a none device this is the
    /// letter that was taken away.
    /// </remarks>
    public char? DriveLetterBeforeAssignment { get; private set; }

    /// <summary>Status codes MSFT_Partition.AddAccessPath answers with.</summary>
    /// <remarks>
    /// Named rather than written as numbers at the comparison, because a bare 42002 in a
    /// switch is a number nobody can check against the documentation without leaving the
    /// file. Values from the AddAccessPath reference.
    /// </remarks>
    private const uint InvalidParameter = 5;

    private const uint AccessDenied = 40001;

    private const uint DriveLetterAlreadyInUse = 42002;

    private const uint DriveLetterNotValid = 42007;

    /// <inheritdoc />
    public long MediumBytesWritten => _target?.MediumBytesWritten ?? 0;

    /// <inheritdoc />
    public IReadOnlyList<long> FaultFiredAtBytes => _target?.FiredAtBytes ?? [];

    /// <inheritdoc />
    /// <remarks>
    /// The schedule's record and the counters come from one lock in the switchboard. The two
    /// facts kept here - whether the system holds the medium read only, and what stopped a
    /// deferred switch - are read right after it, once.
    ///
    /// ⚠️ A SYSTEM CALL STILL IN FLIGHT WHEN THE EVIDENCE CLOSES IS NOT WAITED FOR. It may come
    /// back later and set either fact, but its switch can no longer complete - the schedule is
    /// stopped - so the record says that step reached its threshold and did not switch, which is
    /// what happened before the evidence closed. Waiting instead would make the moment the
    /// evidence closes depend on how long that call takes - the machine's speed again (D24).
    /// </remarks>
    public ClosedEvidence CloseEvidence()
    {
        if (_target is not { } target)
        {
            return ClosedEvidence.Nothing;
        }

        SwitchboardRecord record = target.CloseSchedule();

        var evidence = new ClosedEvidence(
            record.Counters,
            record.MediumBytesWritten,
            record.FiredAtBytes,
            record.CountersAtSwitch,
            _mediumReportedProtected,
            _deferredArmingProblem,
            FaultFreeBytes)
        {
            FiredAt = [.. record.FiredAtTicks.Select(ticks => ticks < 0 ? (RunInstant?)null : new RunInstant(ticks))],
        };

        // 🔴 THE BALLAST GOES WITH THE EVIDENCE - ADR-65 point 4. The period of no-space ends where
        // every fault's period ends (ADR-59), and the space goes back now, while the volume is
        // still mounted and well before it is dismounted - an open handle on it at that moment is
        // how a volume refuses to let its device go (OBS-107). Its deletion writes to the device,
        // after the record above was taken, so none of it reaches the report.
        ReleaseTheBallast();

        return evidence;
    }

    public InjectOutcome ArmSchedule(DeviceId target, FaultSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        if (_target is null)
        {
            // Nothing to arm. Reported rather than treated as a harmless no-op, because
            // a run that silently skipped the injection would go on to say no fault was
            // injected without ever saying it never tried.
            return InjectOutcome.NotSupported(AdapterMessageKeys.NoDeviceToFault);
        }

        if (schedule.IsEmpty)
        {
            // A device with nothing scheduled is a legitimate request - the walking
            // skeleton has relied on it since E4 - and saying so beats arming None and
            // calling it success.
            return InjectOutcome.Success();
        }

        // 🔴 REFUSING WHAT WE CANNOT DELIVER IS THE POINT OF THIS BRANCH. The catalogue
        // names 27 faults and this executor carries out four. A fault silently ignored
        // would leave the run reporting "no fault injected" while looking exactly like
        // a run where the application simply never wrote anything - two very different
        // findings collapsed into one sentence.
        //
        // ⚠️ EVERY ENTRY, NOT THE FIRST. A schedule half checked would arm cleanly and
        // then meet an impossible entry mid-run, on the hot path, with the application
        // already writing and nobody left to tell.
        bool needsWriteBackCache = false;

        foreach (FaultScheduleEntry entry in schedule.Entries)
        {
            if (entry.Kind is not (FaultKind.WriteError or FaultKind.SilentCorruption
                or FaultKind.WriteProtect or FaultKind.Latency or FaultKind.UnflushedWriteCache
                or FaultKind.NoSpace))
            {
                return InjectOutcome.NotSupported(AdapterMessageKeys.FaultNotSupported);
            }

            needsWriteBackCache |= FaultBehaviour.WithholdsDurability(entry.Kind);
        }

        // 🔴 THE CACHE IS ALLOCATED HERE, BEFORE THE DEVICE IS HANDED TO ANYBODY. It is a
        // shadow the size of the medium, and a device near the memory ceiling can fail
        // to get one - which has to be a sentence now, not a fault on a library thread
        // at the first threshold with the application already writing.
        if (needsWriteBackCache && !_target.TryPrepareWriteBackCache())
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.WriteBackCacheNotAllocatable);
        }

        // 🔴 COUNTED FROM THE SCHEDULE, BEFORE ANYTHING CAN MOVE - R01b, ADR-58. This used to
        // ask the live target "is a switch due" and then "is one still ahead", and a write
        // landing between the two answers made both false: no thread was started and
        // write-protect waited for nobody, with nothing in the report. The schedule's own
        // count cannot change under us.
        int deferredOwed = FaultSwitchboard.DeferredSwitchesIn(schedule);

        // Arming reports back rather than being assumed to work. silent-corruption acts
        // on a range, and a device with no whole sector has none - arming it silently
        // would leave the run claiming a fault that could never fire.
        if (!_target.LoadSchedule(schedule))
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.FaultHasNowhereToBite);
        }

        // 🔴 A SWITCH ALREADY DUE IS FINISHED HERE, ON THIS THREAD, so that the caller
        // still gets a verdict before anybody is handed the device. That is why the
        // synchronous path survives P6c-2 rather than everything moving to the thread
        // below: a fault that could not be armed at all has to be reportable now.
        //
        // ⚠️ "DUE AT LOAD" IS NOT ONLY THE start: true CASE, and assuming it was would be
        // the defect. This run has already partitioned and formatted the medium, and that
        // writing moves the very counter a threshold is measured against - 54 784 bytes
        // before the application wrote anything, measured 2026-09-07 (catalogue 3h.5). A
        // low threshold is therefore satisfied the moment the schedule is loaded.
        int deferredFinished = 0;

        if (_target.DeferredArmingIsDue)
        {
            InjectOutcome first = FinishDeferredArming(_target);

            if (!first.Armed)
            {
                return first;
            }

            deferredFinished = 1;
        }

        // 🔴 THE THREAD EXISTS ONLY WHERE SOMETHING STILL OWES A SYSTEM CALL. A run whose
        // faults all arm on the target's own path starts nothing and waits on nothing. A
        // switch that comes due after the question above finds the thread already started
        // and its signal standing, so nothing that crosses a threshold now can be missed.
        if (deferredOwed > deferredFinished)
        {
            StartDeferredArming(_target);
        }

        return InjectOutcome.Success();
    }

    /// <summary>How long teardown waits for a system call still in flight, in ms.</summary>
    /// <remarks>
    /// Named rather than written as a number at the join, and generous rather than tight.
    /// The only measurement there is says the read only attribute landed 4612 ms into a
    /// write on the test machine (catalogue 3h.3), which is when it happened rather than
    /// how long the call took - so the honest budget is one that a slow storage service
    /// cannot exhaust. Expiring here prints a sentence about a broken machine.
    /// </remarks>
    private const int DeferredArmingShutdownMs = 30_000;

    /// <summary>The thread that makes the system calls a hot path may not make.</summary>
    /// <remarks>
    /// A thread of its own rather than the pool: it spends its whole life blocked on one
    /// wait, which is exactly what a pool thread must not be used for. Background, so that
    /// a call wedged in the storage service can never keep the process alive after the run
    /// has said everything it has to say.
    /// </remarks>
    private Thread? _deferredArming;

    /// <summary>What went wrong finishing a deferred switch, or null when nothing did.</summary>
    /// <remarks>
    /// 🔴 REPORTED AFTERWARDS BECAUSE IT HAPPENS AFTER THE ANSWER WAS GIVEN. ArmSchedule
    /// returns while the application is still to be launched. A switch keyed to a
    /// threshold fails, if it fails, in the middle of somebody else's run with nobody
    /// left to return a value to. Inviolable rule 1 does not stop applying because the
    /// moment is inconvenient, so the failure is kept and read back with the counters.
    ///
    /// Volatile: written on the thread above, read on the run's own.
    /// </remarks>
    private volatile string? _deferredArmingProblem;

    /// <inheritdoc />
    public string? DeferredArmingProblem => _deferredArmingProblem;

    private void StartDeferredArming(VplScsiTarget target)
    {
        _deferredArming = new Thread(() => RunDeferredArming(target))
        {
            IsBackground = true,
            Name = "vpl-deferred-arming",
        };

        _deferredArming.Start();
    }

    /// <summary>Waits for switches that owe a system call, and makes it for them.</summary>
    /// <remarks>
    /// The target is passed in rather than read from the field, which teardown clears.
    /// Reading it per iteration would race the very shutdown this loop is meant to obey,
    /// and the loop already has a proper way to be told to stop.
    ///
    /// The loop itself lives in DeferredArmingLoop since W11, so that its thread boundary -
    /// nothing may escape this thread - has a test that needs no device.
    /// </remarks>
    private void RunDeferredArming(VplScsiTarget target) =>
        DeferredArmingLoop.Serve(target, FinishDeferredArming, problem => _deferredArmingProblem = problem);

    /// <summary>Makes the system call one waiting switch owes, and tells the target.</summary>
    /// <remarks>
    /// 🔴 THE KIND IS CHECKED RATHER THAN TAKEN FOR GRANTED. Two faults defer since ADR-65
    /// and FaultBehaviour.NeedsDeferredArming is the single place that says which - a third
    /// one added there without a branch here would silently have write-protect's system
    /// call made on its behalf, and the run would report a fault it never armed. Refusing
    /// by name costs three lines and removes a defect with a delayed fuse.
    /// </remarks>
    private InjectOutcome FinishDeferredArming(VplScsiTarget target)
    {
        if (target.PendingDeferredEntry is { Kind: FaultKind.NoSpace } noSpace)
        {
            // The ballast first and the switch second, the order write-protect keeps below: the
            // step counts as fired only once the volume is as full as asked (ADR-51, ADR-65).
            InjectOutcome filled = FillTheVolume(noSpace.Parameters.FreeBytes);
            target.CompleteDeferredArming(filled.Armed);
            return filled;
        }

        if (target.PendingDeferredFault != FaultKind.WriteProtect)
        {
            target.CompleteDeferredArming(armed: false);
            return InjectOutcome.NotSupported(AdapterMessageKeys.FaultNotSupported);
        }

        // 🔴 THE SECOND HALF OF write-protect, AND WITHOUT IT THE FAULT IS A LABEL. The
        // target answers MODE SENSE with the write protect bit, which makes the medium say
        // it is protected and makes any volume mounted afterwards come up read only. It
        // refuses nothing to a volume ALREADY mounted - measured on 2026-09-06, twenty
        // nine writes reached the medium across two runs with that bit set, surviving a
        // UNIT ATTENTION, a rescan, an offline and online cycle, and a drive letter
        // removed and re added. Catalogue section 3f.
        //
        // 🔴 THE CALL COMES FIRST AND THE TARGET STATE SECOND - ADR-49, and the order is
        // measured rather than careful. Both halves lit at once would deliver whichever
        // gate the write happened to meet: 21 ERROR_NOT_READY from the Windows attribute
        // or 1117 ERROR_IO_DEVICE from the target. This way the application sees 21,
        // because the attribute stands above the target, and the same scenario reports the
        // same code on every machine - which is what D24 asks for. Catalogue 3h.3.
        InjectOutcome outcome = ProtectTheMedium();
        target.CompleteDeferredArming(outcome.Armed);
        return outcome;
    }

    /// <summary>
    /// Makes the system hold this run's medium as read only, and checks that it did.
    /// </summary>
    /// <remarks>
    /// 🔴 SET, THEN ASK BACK. The call answering zero says the request was accepted, and
    /// a report resting on that would be describing the tool's own intention - the shape
    /// of defect this project already paid for on hardware, where a release said it had
    /// succeeded without checking and left a disk attached.
    ///
    /// A refusal here leaves the fault UNARMED as far as the caller is concerned, even
    /// though the target is already answering MODE SENSE with the bit set. That is the
    /// honest direction: the half that bites did not happen, so nothing may claim the
    /// medium is protected. The bit costs nothing while the device is held and goes away
    /// with it.
    /// </remarks>
    private InjectOutcome ProtectTheMedium()
    {
        if (_driveNumber < 0)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
        }

        if (!WindowsStorage.SetDiskReadOnly(_driveNumber, Serial, true))
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
        }

        // Null means the question could not be asked at all, which is not the same as an
        // answer of no - and neither one earns a claim that the medium is protected.
        _mediumReportedProtected = WindowsStorage.ReadDiskIsReadOnly(_driveNumber, Serial) == true;

        return _mediumReportedProtected
            ? InjectOutcome.Success()
            : InjectOutcome.NotSupported(AdapterMessageKeys.MediumCouldNotBeProtected);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Read back from the system at arming time rather than asked for again here, and
    /// the reason is the same one that puts the other three counters behind properties:
    /// this is consulted after the device has been released, when there is nothing left
    /// to ask and every question answers as though the run had done nothing.
    /// </remarks>
    public bool MediumReportedProtected => _mediumReportedProtected;

    /// <remarks>
    /// Volatile since P6c-2: a switch armed by a threshold sets this on the deferred
    /// arming thread, and the run reads it on its own before releasing the device.
    /// </remarks>
    private volatile bool _mediumReportedProtected;

    /// <summary>
    /// Takes the volume's free space down to what the scenario asked for, and reads it back.
    /// </summary>
    /// <remarks>
    /// 🔴 ON THIS RUN'S VOLUME AND NO OTHER - inviolable rule 17. The volume is found by this run's
    /// disk number AND its serial, asked of the volume's own handle (W16), never by a letter: a
    /// letter can belong to another disk by now, and a ballast on somebody else's volume would
    /// fill their disk.
    ///
    /// Made on the deferred arming thread, or on the run's thread before the device is handed
    /// over when the step is due at load - never on the hot path, because laying the ballast
    /// writes to this very device (ADR-65 point 3).
    ///
    /// ⚠️ THE EVIDENCE MAY HAVE CLOSED WHILE THE BALLAST WAS BEING LAID. Then nothing is kept: the
    /// ballast is closed at once and no free space is recorded, and the switch that would have
    /// completed finds the schedule stopped - the step reached its threshold and did not switch,
    /// which is what happened before the evidence closed (ADR-59).
    /// </remarks>
    private InjectOutcome FillTheVolume(long wantedFreeBytes)
    {
        if (_driveNumber < 0 || WindowsStorage.FindVolumePath(_driveNumber, Serial) is not { } volume)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.VolumeToFillNotFound);
        }

        BallastLaying laid = NoSpaceBallast.Lay(volume, wantedFreeBytes);

        if (!laid.Succeeded)
        {
            return InjectOutcome.NotSupported(AdapterMessageKeys.VolumeCouldNotBeFilled);
        }

        lock (_ballastGate)
        {
            if (!_ballastReleased)
            {
                _ballast = laid.Ballast;
                _ballastVolume = volume;
                _faultFreeBytes = laid.FreeBytes;
                return InjectOutcome.Success();
            }
        }

        if (laid.Ballast is { } late)
        {
            // Given straight back, and flushed for the reason ReleaseTheBallast gives.
            late.Dispose();
            _ = WindowsStorage.FlushVolume(volume, Serial);
        }

        return InjectOutcome.Success();
    }

    /// <summary>Gives the volume's space back, once, and refuses any ballast laid after it.</summary>
    /// <remarks>
    /// Called when the evidence closes and again in the teardown before the volume is dismounted,
    /// where the second call finds nothing. Closing the handle deletes the ballast (delete on close), so
    /// there is no separate delete to forget.
    /// </remarks>
    private void ReleaseTheBallast()
    {
        NoSpaceBallast? ballast;
        string? volume;

        lock (_ballastGate)
        {
            _ballastReleased = true;
            ballast = _ballast;
            volume = _ballastVolume;
            _ballast = null;
            _ballastVolume = null;
        }

        if (ballast is null)
        {
            return;
        }

        ballast.Dispose();

        // 🔴 THE DELETION'S METADATA GOES TO THE DEVICE NOW, NOT WHEN THE LAZY WRITER GETS TO IT -
        // measured 2026-12-01 on NTFS. Left to the cache, it kept the volume busy for the System
        // process through the dismount, the volume vetoed the device's removal and the release failed
        // in two runs out of three (WindowsStorage.FlushVolume). A failed flush is not a sentence of
        // its own: the release that follows verifies whether the device went away, and that check
        // tells the truth either way.
        if (volume is not null)
        {
            _ = WindowsStorage.FlushVolume(volume, Serial);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Kept after the ballast is released, for the reason MediumReportedProtected is kept: it is
    /// read after the evidence closed, and by `device create` after the teardown began.
    /// </remarks>
    public long? FaultFreeBytes
    {
        get
        {
            lock (_ballastGate)
            {
                return _faultFreeBytes;
            }
        }
    }

    /// <summary>Guards the ballast and the free space read with it - two threads touch them.</summary>
    private readonly Lock _ballastGate = new();

    /// <summary>The ballast held while no-space is armed, or null.</summary>
    private NoSpaceBallast? _ballast;

    /// <summary>Set once the ballast was given back, so that one laid afterwards is not kept.</summary>
    private bool _ballastReleased;

    /// <summary>The volume the ballast sits on, so that its deletion can be flushed there.</summary>
    private string? _ballastVolume;

    /// <summary>The free space read back once no-space was armed, or null when it never was.</summary>
    private long? _faultFreeBytes;

    /// <summary>Reads bytes back from the device, bypassing the system cache.</summary>
    /// <remarks>
    /// 🔴 THE ROUTE IS STATED WHERE THE FLAG IS SET, never assumed by the caller. This
    /// method can claim DeviceDirect because the handle underneath it carries
    /// FILE_FLAG_NO_BUFFERING - if that ever changes, the claim has to change in the
    /// same edit, which is the only reason it is safe to make at all.
    /// </remarks>
    public ReadOutcome Read(DeviceId target, long offset, int length)
    {
        if (_driveNumber < 0 || !string.Equals(target.Value, _serial, StringComparison.Ordinal))
        {
            // Not ours. The guard above should already have refused, and this says so
            // again rather than reading somewhere on a guess.
            return ReadOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        try
        {
            return ReadOutcome.Success(
                WindowsStorage.ReadRaw(_driveNumber, target.Value, offset, length), ReadPath.DeviceDirect);
        }
        catch (NotOurDriveException)
        {
            return ReadOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }
        catch (IOException exception)
        {
            return ReadOutcome.Failed(
                exception.HResult & 0xFFFF, AdapterMessageKeys.ReadFailed, ExitCode.Io);
        }
        catch (UnauthorizedAccessException)
        {
            return ReadOutcome.Failed(5, AdapterMessageKeys.ReadFailed, ExitCode.Io);
        }
    }

    /// <summary>Sends a flush request to the device the same way an application's Flush does.</summary>
    /// <remarks>
    /// A fresh handle rather than the one the write used, because the write's handle is
    /// gone by the time a proof asks for this - and measured 2026-09-22, a
    /// FlushFileBuffers on a freshly opened handle to the physical drive reached the
    /// device as SYNCHRONIZE CACHE just as the writing handle's did, 4214 ms into the
    /// arm. It does so only on a device that advertises a write cache, which is why the
    /// plan carries that bit.
    /// </remarks>
    public FlushOutcome Flush(DeviceId target)
    {
        if (_driveNumber < 0 || !string.Equals(target.Value, _serial, StringComparison.Ordinal))
        {
            return FlushOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        try
        {
            WindowsStorage.FlushRaw(_driveNumber, target.Value);
            return FlushOutcome.Success();
        }
        catch (NotOurDriveException)
        {
            return FlushOutcome.Failed(0, AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }
        catch (IOException exception)
        {
            return FlushOutcome.Failed(
                exception.HResult & 0xFFFF, AdapterMessageKeys.FlushFailed, ExitCode.Io);
        }
        catch (UnauthorizedAccessException)
        {
            return FlushOutcome.Failed(5, AdapterMessageKeys.FlushFailed, ExitCode.Io);
        }
    }

    public ReleaseOutcome Release(DeviceId target)
    {
        if (!string.Equals(target.Value, _serial, StringComparison.Ordinal))
        {
            return ReleaseOutcome.Failed(AdapterMessageKeys.DeviceNotHeld, ExitCode.UnsafeTarget);
        }

        // 🔴 VERIFIED, NOT DECLARED. The previous version returned success without
        // asking anything, so the machine readable report said the device was released
        // while it was still attached - inviolable rule 1 broken by the very code
        // written to honour it. Read before the teardown, which clears it.
        string serial = _serial ?? string.Empty;

        // Read before the teardown clears it, and used only as a hint below: the check
        // that follows decides whether the run reports the device as still attached, so
        // it falls back to the full search rather than trusting a number.
        int wasDriveNumber = _driveNumber;

        // 🔴 THE SAME FOUR STEPS EVERY FAILED CREATION NOW TAKES. Until 2026-09-03 this
        // body lived here alone and the failure paths made do with Dispose, which stops
        // our server and undoes nothing on the machine. Two ways of putting a device
        // down, and only one of them worked.
        List<string> residue = TearDown();

        // 🔴 THE SESSION COUNTS AS WELL AS THE DISK, because the disk alone answered "gone" while
        // it was not - OBS-107, measured 2026-12-08 on the test machine. Once our server has
        // stopped, a disk whose removal a busy volume vetoed is half way out: opening it to read its
        // serial failed, the run reported the device released with code 11, and the disk and the
        // session were both still there. The session does not go away by itself - only logging it
        // out by its id removed it - so it is the steadier witness, and the disk is asked only
        // when no session was left.
        //
        // 🔴 THE SESSION IS THE ONE THE LOGOUT SAW, NOT ASKED AGAIN HERE. Measured the same day: the
        // session list read after our server stopped took 82 s and 95 s to answer, because the
        // initiator holds it while it tries to win the lost connection back, until Windows gives
        // up on the disk. The logout reads the list while our server still answers.
        bool stays = _sessionLeftBehind
            || (serial.Length > 0
                && WindowsStorage.FindDriveBySerial(serial, wasDriveNumber) >= 0);

        if (stays)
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

    /// <summary>
    /// Undoes everything this run actually did to the machine, in the measured order.
    /// </summary>
    /// <remarks>
    /// 🔴 ONE BODY FOR RELEASING AND FOR EVERY FAILED CREATION, and having two was the
    /// defect. Release knew that putting a device down takes four steps in a fixed
    /// order. The five failure paths inside creation called Dispose, which stops our own
    /// server and touches nothing else. On the paths that run after a successful login
    /// that difference is the whole problem: stopping the server without logging out
    /// converts a live session into a phantom disk.
    ///
    /// 🔴 DISMOUNTING COMES BEFORE LOGGING OUT, and this order was learned by getting it
    /// wrong. The first run that created a file system successfully then reported
    /// "released": false - Windows had mounted the new volume and held the device.
    /// Creating a file system is what makes the device harder to release, so the two
    /// steps belong in the same place.
    ///
    /// 🔴 LOGGING OUT COMES FIRST OF THE INITIATOR STEPS, and that order was learned by
    /// getting it wrong too. The first live run removed the portal, stopped the target
    /// and reported the device released - and left the disk and the session exactly
    /// where they were. Removing a portal logs nothing out.
    ///
    /// Every step is guarded by whether this run did the thing it undoes, never by
    /// whether the thing is there. The portal address and port are constants, so a
    /// teardown that removed a portal on sight would clear away leftovers this run did
    /// not create - which is inviolable rule 2, not tidiness.
    /// </remarks>
    /// <returns>
    /// What could not be cleaned up and is still on the machine. Empty when this run
    /// got far enough to leave nothing, which is not the same as having done nothing.
    /// </returns>
    private List<string> TearDown()
    {
        _teardown = TeardownProgress.Started;

        // 🔴 WHAT IS OWED IS DECIDED BY A TYPE THE TESTS CAN REACH, and only the doing
        // of it happens here. The decision is the half that was wrong, and it was wrong
        // in a place no test could see.
        var owed = new DeviceTeardown(
            ServiceStarted: _serviceStarted,
            PortalAdded: _portalAdded,
            LoginAttempted: _loginAttempted,
            DeviceAppeared: _driveNumber >= 0);

        var residue = new List<string>(3);

        // 🔴 DISARMING COMES FIRST, and it is not tidiness. A device on its way out must
        // stop claiming a fault: while write-protect is armed the target still sets the
        // write protect bit in its MODE SENSE answer, so the medium keeps telling Windows
        // it is protected no matter what this run does to the disk's own attribute.
        // Arm(None) is the port's own contract - a second fault replaces the first - used
        // for its identity rather than for a new mechanism. It clears the delay too, so
        // nothing below this line waits.
        //
        // 🔴 UNCONDITIONAL, AND IT USED TO SIT INSIDE THE BRANCH BELOW. That branch is
        // named for the read only attribute and fires only when a disk appeared, which
        // happened to cover disarming as well while write-protect was the only fault
        // needing it. latency is the case that breaks the coincidence: a run whose disk
        // never appeared still has a target answering on a socket, and leaving it holding
        // every operation back means logging out through a device that was told to be
        // slow. This project has already named the pattern - a condition asking about one
        // member of a set that is going to grow is a defect with a delayed fuse - and
        // this is the same shape one level down.
        //
        // Asked of the teardown record rather than written as an unconditional call, so
        // that the decision has somewhere a test can reach it without a device attached.
        if (owed.DisarmsTheFault)
        {
            _target?.Disarm();
        }

        // 🔴 THE DEFERRED ARMING THREAD GOES DOWN BEFORE THE ATTRIBUTE IS CLEARED, and
        // this line is the whole reason ADR-51 had to say something about teardown. A
        // system call still in flight sets the disk read only AFTER the branch below took
        // it off - which is precisely how OBS-49 poisoned the measurement machine for
        // every later run, keyed on constants no new run can change. Disarm above has
        // already told the thread to stop. This waits for it to have stopped.
        //
        // ⚠️ THE WAIT IS GENEROUS ON PURPOSE. The residue sentence it can produce tells
        // somebody their machine is broken for every future run, and the same message got
        // that wrong once already by measuring the wrong thing. A storage service taking
        // its time must not be able to print it.
        if (_deferredArming is { } arming)
        {
            _deferredArming = null;

            if (!arming.Join(DeferredArmingShutdownMs))
            {
                residue.Add(AdapterMessageKeys.MediumLeftProtected);
            }
        }

        // 🔴 THE BALLAST GOES BEFORE ANYTHING TOUCHES THE VOLUME - ADR-65 point 4. A run's evidence
        // has normally given it back already. `device create` closes no evidence, and a run that
        // failed on the way does not reach that line. An open handle on the volume is what makes a
        // dismount and a release fail (OBS-107), and its deletion writes to the device, which has
        // to still be there to take it. After the deferred thread has stopped, so no ballast can be
        // laid behind this line - and one being laid when it was told to stop is refused here.
        ReleaseTheBallast();

        // 🔴 FIRST OF WHAT TOUCHES THE DISK, because it needs the disk in the state it is
        // in and because leaving it undone is the one failure here that outlives the
        // machine's next reboot. Windows remembers this attribute against a registry key
        // built from the vendor and product strings, which are constants, so a disk left
        // read only hands that state to EVERY device this product creates afterwards.
        // Measured as the cause of OBS-49.
        //
        // 🔴 THE RESIDUE IS KEYED ON THE CLEARING CALL, NOT ON READING THE DISK BACK, and
        // that is the opposite of what the arming path does. The reason is measured, on
        // 2026-09-06, and the first version of this code got it wrong. Get-Disk's
        // IsReadOnly answers "is this disk read only", which is the attribute OR the
        // medium's own claim - two different things the glossary already separates. Two
        // arms of the same build: a write-protect run reported THREE residues while the
        // registry attribute had in fact gone back to zero, and a write-error run on the
        // same code reported two. The read back was measuring the medium and blaming the
        // attribute, so the tool sent a person to edit their registry for nothing.
        //
        // A false alarm here is not a harmless surplus. This sentence tells somebody
        // their machine is broken for every future run.
        //
        // 🔴 ON THIS RUN'S DISK AND NO OTHER - W16, and this is the line that did otherwise.
        // Measured 2026-10-28: our device's session was logged out while the application ran,
        // a disk attached afterwards took the same number, and this call took the read only
        // attribute off THAT disk. The teardown runs after the application, which is the
        // longest window this product leaves for a number to change hands.
        if (owed.ClearsTheReadOnlyAttribute)
        {
            if (!WindowsStorage.SetDiskReadOnly(_driveNumber, Serial, false))
            {
                residue.Add(AdapterMessageKeys.MediumLeftProtected);
            }
        }

        // 🔴 THE FOLDER MOUNT GOES WHILE THE PARTITION IS STILL THERE TO ASK - ADR-64. Measured in
        // tools/sondy/m1-mountpath: a volume that leaves with its mount point in place leaves a dead
        // mount point in the folder, and Windows mounts the same volume there again when it returns -
        // which for our removable device, whose identity Windows remembers (ADR-44), is the next run.
        // A removal that fails here is caught again after the logout, in PutTheFolderBack.
        if (_mountPathAdded && _mountFolder is { } mountedIn && _driveNumber >= 0)
        {
            WindowsStorage.RemoveMountPath(_driveNumber, Serial, mountedIn);
            _mountPathAdded = false;
        }

        if (owed.LooksForAVolume)
        {
            PutTheVolumeDown();
        }

        _sessionLeftBehind = owed.LogsOut
            && _targetName is { } name
            && LogOut(name, owed.LooksForAVolume);

        if (owed.RemovesThePortal)
        {
            WindowsStorage.Run(
                "iscsicli.exe",
                "RemoveTargetPortal",
                PortalAddress,
                PortalPort.ToString(null as IFormatProvider));
        }

        Dispose();

        // After the logout, so that whatever the partition did not give back is a dead mount point
        // by now and can be cleared. Guarded by this attempt having settled a folder at all.
        if (_mountFolder is { } folder)
        {
            residue.AddRange(PutTheFolderBack(folder));
            _mountFolder = null;
            _mountFolderCreated = false;
        }

        _serial = null;
        _targetName = null;
        _serviceStarted = false;
        _portalAdded = false;
        _loginAttempted = false;

        // The attribute we could not take off is listed FIRST, ahead of the two leftovers
        // this tool has always been unable to clean. Those two are expected and bounded -
        // they go away when the initiator service restarts. This one does not go away at
        // all, and it breaks the next run rather than this one.
        residue.AddRange(owed.Residue);
        _teardown = TeardownProgress.Finished;
        return residue;
    }

    /// <summary>Writes out what the volume holds in memory, then dismounts it.</summary>
    /// <remarks>
    /// 🔴 THE FLUSH COMES FIRST - OBS-107. A dismount with the file system's metadata still dirty in
    /// the cache left the volume busy for the System process, the volume vetoed the device's removal
    /// (MSiSCSI 116, Kernel-PnP 225) and the release failed - measured 2026-12-01 after the no-space
    /// ballast, where a flush turned two failures in three into four clean releases out of four. The
    /// same cause fits the failures without a ballast: Windows writes to a fresh volume by itself in
    /// its first minute (OBS-117), and the failures cluster on runs whose application ended seconds
    /// after the volume was mounted.
    /// </remarks>
    private void PutTheVolumeDown()
    {
        if (WindowsStorage.FindVolumePath(_driveNumber, Serial) is { } mounted)
        {
            _ = WindowsStorage.FlushVolume(mounted, Serial);
            WindowsStorage.DismountVolume(mounted, Serial);
        }
    }

    /// <summary>Logs this run's session out, and asks again while it is still there.</summary>
    /// <remarks>
    /// 🔴 ASKED AGAIN, BECAUSE A REFUSED LOGOUT IS TEMPORARY AND WHAT COMES AFTER IT IS NOT - OBS-107.
    /// A volume busy at the moment of the logout vetoes the device's removal and the logout fails. Our
    /// server stops right after this, the session loses its connection, and the initiator then keeps
    /// it for good: measured, neither the disk nor a restart of the iSCSI service took it away, only
    /// logging it out by its id did. So while the session is listed, the volume is put down again
    /// (whatever opened it in the meantime mounted it again) and the logout asked again, until
    /// <see cref="LogoutPatience"/> runs out.
    ///
    /// Only this run's session: the target name carries this run's serial.
    /// </remarks>
    /// <returns>
    /// Whether the session was still listed when this gave up, read while our server still answers -
    /// <see cref="Release"/> reports the device as still attached on it.
    /// </returns>
    private bool LogOut(string targetName, bool looksForAVolume)
    {
        long deadline = Environment.TickCount64 + (long)LogoutPatience.TotalMilliseconds;
        string? session = WindowsStorage.FindSessionId(targetName);

        while (session is not null)
        {
            WindowsStorage.Run("iscsicli.exe", "LogoutTarget", session);
            session = WindowsStorage.FindSessionId(targetName);

            if (session is null)
            {
                return false;
            }

            if (Environment.TickCount64 >= deadline)
            {
                return true;
            }

            Thread.Sleep(LogoutRetryPause);

            if (looksForAVolume)
            {
                PutTheVolumeDown();
            }
        }

        return false;
    }

    /// <summary>How far the teardown of the current attempt got.</summary>
    /// <remarks>
    /// Read only by the guard around creating. A teardown that started and did not finish
    /// is never started again - the same rule SingleRelease keeps for releasing, because
    /// a second attempt cannot know which steps the first one completed.
    /// </remarks>
    private enum TeardownProgress
    {
        NotStarted,
        Started,
        Finished,
    }

    public void Dispose()
    {
        // While the server still answers: the deletion writes to the device. Every ordinary path
        // gave the ballast back in the teardown already, and this finds nothing then.
        ReleaseTheBallast();

        _server?.Stop();
        _server = null;
        _disk = null;
        _target = null;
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

    /// <summary>
    /// A disk signature derived from the run's own serial number.
    /// </summary>
    /// <remarks>
    /// Derived rather than random, because determinism is a product promise - D24 -
    /// and a signature drawn from a random source would make two runs of the same
    /// scenario differ in a byte the user can see. The serial is already unique per
    /// run, so this inherits that without inventing a second source of uniqueness.
    ///
    /// Zero is avoided: Windows treats a disk signature of zero as uninitialised and
    /// offers to write one, which is a dialog appearing during somebody's test run.
    /// </remarks>
    private static uint DiskSignature(string serial)
    {
        uint value = 2166136261;
        foreach (char character in serial)
        {
            value = (value ^ character) * 16777619;
        }

        return value == 0 ? 1u : value;
    }

    /// <summary>
    /// Formats the drive this run created, once Windows has given it a volume.
    /// </summary>
    /// <remarks>
    /// The volume is looked up by DRIVE NUMBER, which this run knows because it found
    /// its own device by a serial only it knows - and at no point is a drive chosen because
    /// of how it looks.
    ///
    /// 🔴 THE NUMBER ALONE USED TO BE CALLED THE CHAIN THAT KEPT THE FORMAT ON OUR DEVICE,
    /// and it held only at the moment the device was found (OBS-81). Since W16 the volume is
    /// ours only when its own handle reports this run's serial, and the format then addresses
    /// it by its volume path. That path does not follow the number: measured 2026-10-28 it was
    /// the same across two runs of our device, which ties it to the device rather than to the
    /// number, and every other volume on the machine had a path of its own.
    ///
    /// The wait exists because a volume does not appear at the same moment the disk
    /// does. This project has already measured one service call that returns before
    /// its work is visible, and treated the same shape as a certainty then.
    /// </remarks>
    private bool FormatOurDrive(string fileSystem, string? label) =>
        WaitForOurVolume() is { } volume && WindowsStorage.FormatVolume(volume, fileSystem, label);

    /// <summary>The volume path of this run's device once it appears, or null.</summary>
    /// <remarks>
    /// One wait for the two steps that need the volume: formatting it, and settling the
    /// letter of a device left unformatted (W18). Null when the attach limit ran out or
    /// volumes cannot be listed at all.
    /// </remarks>
    private string? WaitForOurVolume()
    {
        // 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK. Time of day jumps - a machine
        // syncing at boot is the ordinary case and QA machines reboot often - and a
        // jump backwards stretches this wait far past its limit while a jump forwards
        // ends it early. Neither failure looks like a clock problem: one reads as a
        // hang, the other as a device that never appeared.
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < AttachTimeout)
        {
            if (WindowsStorage.FindVolumePath(_driveNumber, Serial, out bool cannotList) is { } volume)
            {
                return volume;
            }

            // Waiting makes sense while volumes can be listed at all. Once they cannot,
            // the remaining seconds are pure delay in front of the same answer.
            if (cannotList)
            {
                return null;
            }

            Thread.Sleep(AttachPollStep);
        }

        return null;
    }

    private static int WaitForOurDrive(string serial)
    {
        // 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK. Time of day jumps - a machine
        // syncing at boot is the ordinary case and QA machines reboot often - and a
        // jump backwards stretches this wait far past its limit while a jump forwards
        // ends it early. Neither failure looks like a clock problem: one reads as a
        // hang, the other as a device that never appeared.
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < AttachTimeout)
        {
            int number = WindowsStorage.FindDriveBySerial(serial);
            if (number >= 0)
            {
                return number;
            }

            Thread.Sleep(AttachPollStep);
        }

        return -1;
    }
}

/// <summary>Translation keys this adapter emits. Never sentences.</summary>
public static class AdapterMessageKeys
{
    /// <summary>Asked to create a second device on an executor already holding one.</summary>
    /// <remarks>
    /// Its own key rather than a general failure, because the repair is different from
    /// every other one here: nothing is wrong with the scenario or with the machine, and
    /// the caller has to release what it holds before asking again.
    /// </remarks>
    public const string ExecutorAlreadyHolds = "error.device.executorAlreadyHolds";

    public const string AdministratorRequired = "error.device.administratorRequired";

    // PropertiesMissingForCreation moved to DeviceRefusalKeys in the core in A4a, with the same
    // value: the decision it names is the core's, and the use case that refuses before
    // creating anything has no reference to this adapter.
    public const string InitiatorServiceUnavailable = "error.device.initiatorServiceUnavailable";
    public const string PortUnavailable = "error.device.portUnavailable";
    public const string DeviceNeverAppeared = "error.device.neverAppeared";
    public const string DeviceNotHeld = "error.device.notHeldByThisRun";
    public const string DeviceStillAttached = "error.device.stillAttachedAfterRelease";
    public const string WriteFailed = "error.device.writeFailed";
    public const string ReadFailed = "error.device.readFailed";
    public const string FileSystemNotCreated = "error.device.fileSystemNotCreated";

    /// <summary>The letter the scenario named is held by something else.</summary>
    public const string DriveLetterAlreadyInUse = "error.device.driveLetterAlreadyInUse";

    /// <summary>The storage layer does not accept that as a letter at all.</summary>
    public const string DriveLetterNotValid = "error.device.driveLetterNotValid";

    /// <summary>This process may not assign access paths.</summary>
    public const string DriveLetterAccessDenied = "error.device.driveLetterAccessDenied";

    /// <summary>The partition to attach a letter to could not be found.</summary>
    public const string DriveLetterPartitionMissing = "error.device.driveLetterPartitionMissing";

    /// <summary>The assignment failed for a reason the provider did not name.</summary>
    public const string DriveLetterNotAssigned = "error.device.driveLetterNotAssigned";

    /// <summary>W18: Windows gave a none device a letter, and it would not come off.</summary>
    /// <remarks>A note rather than a failure - SettleTheDriveLetter says why.</remarks>
    public const string DriveLetterNotRemoved = "device.driveLetterNotRemoved";
    public const string FileSystemDiffers = "device.fileSystemDiffers";
    /// <summary>The system did not adopt the partition layout that was written.</summary>
    public const string LayoutNotAdopted = "device.layoutNotAdopted";

    /// <summary>ADR-35: backable in principle, not backable on this machine.</summary>
    public const string DeviceTooLargeForThisMachine = "error.device.tooLargeForThisMachine";

    /// <summary>Creating ended with an exception rather than an answer, and was taken down.</summary>
    /// <remarks>
    /// Not the interface's "gui.create.threw", which is the screen's own sentence for an
    /// exception that escaped this method. This one says the method caught it and undid
    /// what the attempt had built, so the person learns that the machine was looked after.
    /// </remarks>
    public const string CreationThrew = "error.device.creationThrew";

    /// <summary>The teardown after a creation that threw did not finish.</summary>
    /// <remarks>
    /// A residue rather than a failure key, because it travels beside CreationThrew and
    /// names what may still be on the machine. Nobody can say which steps of a teardown
    /// stopped halfway had happened, so it says "may" and nothing more confident.
    /// </remarks>
    public const string CreationCleanupIncomplete = "device.creationCleanupIncomplete";

    // ----- the folder the device is mounted in, ADR-64 ---------------------------------------------

    /// <summary>The folder is not on a local fixed NTFS drive, the only kind Windows mounts a volume in a folder of.</summary>
    public const string MountFolderNotOnALocalNtfsDrive = "error.device.mountFolderNotLocalNtfs";

    /// <summary>The folder holds files, and mounting would hide them.</summary>
    public const string MountFolderNotEmpty = "error.device.mountFolderNotEmpty";

    /// <summary>Another volume is mounted in the folder right now.</summary>
    public const string MountFolderInUse = "error.device.mountFolderInUse";

    /// <summary>Neither the folder nor its parent exists, and only the last level is ever created.</summary>
    public const string MountFolderParentMissing = "error.device.mountFolderParentMissing";

    /// <summary>The name is a junction, a link or a file rather than a plain folder.</summary>
    public const string MountFolderNotAPlainFolder = "error.device.mountFolderNotAPlainFolder";

    /// <summary>The missing folder could not be created.</summary>
    public const string MountFolderNotCreated = "error.device.mountFolderNotCreated";

    /// <summary>A dead mount point was in the folder and could not be cleared.</summary>
    public const string MountFolderLeftoverNotCleared = "error.device.mountFolderLeftoverNotCleared";

    /// <summary>A dead mount point left by an earlier run was cleared before mounting. A note, not a failure.</summary>
    public const string MountFolderLeftoverCleared = "device.mountFolderLeftoverCleared";

    /// <summary>The system would not mount the device in the folder.</summary>
    public const string MountPathNotAdded = "error.device.mountPathNotAdded";

    /// <summary>After the release a mount point is still in the folder.</summary>
    public const string MountPointLeftInFolder = "device.mountPointLeftInFolder";

    /// <summary>The folder this run created was not removed, because something is in it or it would not go.</summary>
    public const string MountFolderNotRemoved = "device.mountFolderNotRemoved";

    public const string LeftoverDeviceFound = "device.leftoverFound";
    public const string TargetEntryRemains = "device.targetEntryRemains";
    public const string InitiatorServiceLeftRunning = "device.initiatorServiceLeftRunning";

    /// <summary>The disk stayed read only, which breaks every device created afterwards.</summary>
    /// <remarks>
    /// 🔴 THE ONLY RESIDUE HERE THAT OUTLIVES THE MACHINE'S NEXT REBOOT. The other two
    /// go away when the initiator service restarts. This one is remembered by Windows
    /// against a registry key built from the vendor and product strings, which are
    /// constants, so it is handed to every device this product creates from then on.
    /// Measured as the cause of OBS-49.
    /// </remarks>
    public const string MediumLeftProtected = "device.mediumLeftProtected";

    /// <summary>The scenario asked for a fault this version cannot inject.</summary>
    /// <remarks>
    /// Its own key rather than a general failure, because the two read differently to
    /// the person holding the report: this one says the tool is not there yet, and
    /// saying it plainly is the difference between an honest gap and a broken run.
    /// </remarks>
    public const string FaultNotSupported = "error.device.faultNotSupported";

    /// <summary>Asked to inject a fault before any device existed.</summary>
    public const string NoDeviceToFault = "error.device.noDeviceToFault";

    /// <summary>The fault is one this version injects, and this device gives it nowhere to act.</summary>
    /// <remarks>
    /// Separate from FaultNotSupported, because the two send the reader somewhere
    /// different: that one says the tool cannot do it at all, this one says the tool
    /// can and this particular device is too small to hold the range it would touch.
    /// One message for both would be true and useless.
    /// </remarks>
    public const string FaultHasNowhereToBite = "error.device.faultHasNowhereToBite";

    /// <summary>The write back cache the schedule needs could not be allocated.</summary>
    /// <remarks>
    /// A third reason beside the two above, and again a different repair: the tool can
    /// inject the fault and the device is not too small - the MACHINE is, because the
    /// cache is a shadow the size of the medium. Reported before anybody is handed the
    /// device, which is the whole reason it is allocated when the schedule arrives.
    /// </remarks>
    public const string WriteBackCacheNotAllocatable = "error.device.writeBackCacheNotAllocatable";

    /// <summary>The flush request the proof sent could not be delivered.</summary>
    public const string FlushFailed = "error.device.flushFailed";

    /// <summary>The system would not hold the medium as read only, so the fault is not armed.</summary>
    /// <remarks>
    /// 🔴 REPORTED RATHER THAN ASSUMED, and the whole point of the key is that arming
    /// write-protect is the one injection with a step that can fail on its own. Setting
    /// the disk attribute talks to the storage service, which can refuse or be
    /// unreachable - and a run that went on to say the fault was armed would be
    /// describing the request rather than the result.
    ///
    /// Its own key rather than reusing the one about having nowhere to bite: that one
    /// says the device is too small for the fault, this one says the system declined.
    /// They send a reader to opposite places.
    /// </remarks>
    public const string MediumCouldNotBeProtected = "error.device.mediumCouldNotBeProtected";

    /// <summary>no-space found no volume on this run's device to fill, so it is not armed.</summary>
    /// <remarks>
    /// The timeline refuses no-space on a device without a file system, so reaching this means
    /// the volume went away or could not be found by this run's serial - a different repair
    /// from the one below, which is why it is its own sentence.
    /// </remarks>
    public const string VolumeToFillNotFound = "error.device.volumeToFillNotFound";

    /// <summary>The ballast could not be laid or the volume would not stay full, so no-space is not armed.</summary>
    /// <remarks>
    /// ADR-65: the free space could not be read, the ballast file could not be created (one of
    /// that name was already there), the allocation was refused for a reason other than the
    /// volume filling up, or the volume kept changing faster than the allocation could follow.
    /// </remarks>
    public const string VolumeCouldNotBeFilled = "error.device.volumeCouldNotBeFilled";

    /// <summary>The sentence for a deferred switch whose system call threw, by the fault it owed.</summary>
    /// <remarks>
    /// Asked by the fault rather than fixed, because the loop that catches the throw serves two
    /// faults since ADR-65 and a write-protect sentence about a volume that would not fill sends
    /// the reader to the wrong place.
    /// </remarks>
    public static string DeferredArmingFailed(FaultKind owed) =>
        owed == FaultKind.NoSpace ? VolumeCouldNotBeFilled : MediumCouldNotBeProtected;
}
