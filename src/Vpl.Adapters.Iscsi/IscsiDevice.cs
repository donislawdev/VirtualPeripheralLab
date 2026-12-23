using System.Net;
using System.Runtime.Versioning;
using System.Security.Principal;
using ISCSI.Server;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Adapters.Iscsi;

/// <summary>One device, from the first step of creating it to the last step of taking it down.</summary>
/// <remarks>
/// 🔴 ONE PER ATTEMPT, NEVER REUSED - OBS-83. The create screen keeps one executor for as many attempts as
/// a person makes, and what one attempt recorded about itself was once reported as the next one's. A new
/// attempt gets a new object, so there is nothing left over to clear.
///
/// 🔴 THIS TYPE LISTENS ON A SOCKET, which makes it input surface W7 in the threat
/// model and unlike every other surface in the product: the bytes arrive from any
/// process on the machine, at any privilege level, not only from our own initiator.
/// Binding is to 127.0.0.1 and NEVER to a routable address. That is a hard condition,
/// written down in two places, and it is not a default to be overridden.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class IscsiDevice : IDisposable
{
    private const string PortalAddress = "127.0.0.1";
    private const int PortalPort = 3260;

    /// <summary>What a person should know about this attempt, by key: what was found, what was left.</summary>
    private readonly List<string> _notes = [];

    private readonly DeviceArrival _arrival = new(PortalAddress, PortalPort);

    /// <summary>How this device leaves, and how that went. Set with the device, read after its teardown.</summary>
    private DeviceDeparture? _departure;

    private ISCSIServer? _server;
    private VirtualDisk? _disk;
    private int _driveNumber = -1;
    private TeardownProgress _teardown;

    public IscsiDevice()
    {
        Ballast = new VolumeBallast(() => Drive);
        Arming = new FaultArming(() => Drive, Ballast);
    }

    /// <summary>What answers the commands Windows sends, or null while there is no device.</summary>
    public VplScsiTarget? Target { get; private set; }

    /// <summary>The serial that tells this device from every other one, or null once it is gone.</summary>
    public string? Serial { get; private set; }

    /// <summary>This device's disk, for every operation that acts through its number.</summary>
    /// <remarks>
    /// Without a serial once the teardown cleared it, and no serial matches nothing
    /// (<see cref="DriveIdentity"/>), so an operation that arrives later refuses - W16.
    /// </remarks>
    public OurDrive Drive => new(_driveNumber, Serial ?? string.Empty);

    /// <summary>The path of the volume on this device right now, or null.</summary>
    public string? Volume =>
        Drive.Appeared ? WindowsVolume.FindPath(Drive) : null;

    /// <summary>The folder the device is mounted in, when the launch profile names one.</summary>
    public DeviceMountFolder Folder { get; } = new();

    /// <summary>The drive letter, and what the system answered about it.</summary>
    public DeviceDriveLetter Letter { get; } = new();

    /// <summary>What keeps the volume full while no-space is armed.</summary>
    public VolumeBallast Ballast { get; }

    /// <summary>What arms the faults.</summary>
    public FaultArming Arming { get; }

    /// <summary>What the initiator was asked and answered while the device was being created.</summary>
    public string Transcript => _arrival.Transcript;

    /// <summary>Highest sector the device was written to, or -1. For proving a write landed.</summary>
    public long HighestSectorWritten => _disk?.HighestSectorWritten ?? -1;

    /// <summary>Where the medium does not hold what it was sent: right now, or as it was when the device went away.</summary>
    public MediumDivergence? Divergence => _disk?.ReadDivergence() ?? _divergenceAtTheEnd;

    private MediumDivergence? _divergenceAtTheEnd;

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
    /// EVIDENCE beside the sentence, like the creation transcript. The key says what happened in
    /// this tool's words, and only the exception knows which call threw - for a failure
    /// nobody expected, that is the part a repair starts from. Kept as the exception rather
    /// than text so that each surface decides how much of it a person sees.
    /// </remarks>
    public Exception? CreationFailure { get; private set; }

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

    /// <summary>Whether this process holds administrator rights.</summary>
    /// <remarks>
    /// 🔴 Asked directly rather than inferred from a failure, and that is the whole
    /// point. Measured on the test machine: a process without these rights asking
    /// about the iSCSI service is told "Cannot find any service with service name
    /// 'MSiSCSI'" - the system claims the service DOES NOT EXIST. A tool that passed
    /// that message on would tell the user something false about their own computer.
    /// </remarks>
    public static bool HasCreationRights()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Creates the device, or answers why not with everything it had built taken down again.</summary>
    public CreateOutcome Create(DeviceProperties properties)
    {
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

    /// <summary>Everything creating does once the executor knows it holds nothing.</summary>
    /// <remarks>Each step answers with the failure that ends the attempt, or null when the next one may go on.</remarks>
    private CreateOutcome CreateOnAFreshAttempt(DeviceProperties properties) =>
        RefuseBeforeAnythingExists(properties)
        ?? BuildTheMedium(properties)
        ?? BringTheDeviceUp()
        ?? PutTheFileSystemOn(properties)
        ?? MakeItReachable(properties)
        ?? Finished(properties);

    /// <summary>Every refusal that can be given while the machine is still untouched.</summary>
    private CreateOutcome? RefuseBeforeAnythingExists(DeviceProperties properties)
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
            return CreateOutcome.Failed(DeviceRefusalKeys.PropertiesMissingForCreation, ExitCode.Data);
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
        if (properties.MountPath is { } wantedFolder && Folder.Settle(wantedFolder, _notes) is { } folderRefusal)
        {
            return CreateOutcome.Failed(folderRefusal, ExitCode.Data, [.. _notes]);
        }

        return null;
    }

    /// <summary>Makes the medium in memory, with its partition table, and the target that answers for it.</summary>
    private CreateOutcome? BuildTheMedium(DeviceProperties properties)
    {
        Serial = DeviceNaming.NewSerial();

        // 🔴 THE ONE FAILURE THE READER CANNOT PREDICT - ADR-35. A size beyond what any
        // machine could back is refused while the scenario is read, before a service is
        // started. This is the other half: a size that IS backable in principle and is
        // not backable HERE, because the device lives in memory and this machine has
        // less of it. Only the machine can answer that, and only at this moment.
        //
        // Caught rather than left to escape. An out of memory exception normally means
        // the process is finished, and this one does not: the allocation that failed is a
        // single known request whose size came out of somebody's file, no device has been
        // built yet, and the honest answer is a sentence naming the size. Letting it
        // through would print a stack trace at a person holding a scenario.
        //
        // Undone like every later failure: the mount folder this attempt may have created
        // is already on the person's disk (ADR-64), and nobody else would remove it.
        try
        {
            _disk = new VirtualDisk(properties.SizeBytes!.Value, properties.SectorSize!.Value.LogicalBytes());
        }
        catch (Exception failure) when (failure is OutOfMemoryException or OverflowException)
        {
            return FailedAndUndone(AdapterMessageKeys.DeviceTooLargeForThisMachine, ExitCode.Runtime);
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
            _disk.WriteSectors(0, PartitionTableBytes.Build(properties, DeviceNaming.DiskSignature(Serial)));
        }

        Target = new VplScsiTarget(_disk, properties, Serial);
        Target.AttachIdentity();
        return null;
    }

    /// <summary>Puts the target on our loopback server and logs the initiator in to it.</summary>
    private CreateOutcome? BringTheDeviceUp()
    {
        string serial = Serial!;
        string targetName = DeviceNaming.TargetName(serial);
        var pullable = new PullableTarget(Target!);
        _departure = new DeviceDeparture(pullable, targetName, serial);

        try
        {
            StartTheServer(targetName, pullable);
        }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or IOException)
        {
            // 🔴 TORN DOWN RATHER THAN ABANDONED. This was the one failure path that
            // cleaned up nothing at all: the server had already been assigned and may
            // have been partly started, and leaving it there is what turned a single
            // failed attempt into a port that stayed occupied for the life of the
            // process - and then explained itself as somebody else's interrupted run.
            return FailedAndUndone(AdapterMessageKeys.PortUnavailable, ExitCode.Runtime);
        }

        if (!_arrival.StartTheService())
        {
            return FailedAndUndone(AdapterMessageKeys.InitiatorServiceUnavailable, ExitCode.NotEvaluable);
        }

        _driveNumber = _arrival.LogIn(targetName, serial, _notes);

        // 🔴 THIS FAILURE COMES AFTER A SUCCESSFUL LOGIN AND THAT IS WHY IT MATTERS MOST.
        // The session is live by the time we get here. Stopping our own server and
        // walking away turned that live session into precisely the phantom disk this
        // same class detects and reports as somebody else's interrupted run.
        return Drive.Appeared
            ? null
            : FailedAndUndone(AdapterMessageKeys.DeviceNeverAppeared, ExitCode.Runtime);
    }

    /// <summary>Serves the target to one initiator on this machine, and to nobody else.</summary>
    private void StartTheServer(string targetName, PullableTarget pullable)
    {
        _server = new ISCSIServer();

        // ONE SESSION PER DEVICE (ADR-28). Not authentication - D30 settled that the
        // target authenticates nobody, because the library has no CHAP and adding it
        // would mean forking. This closes the likeliest case instead: the tool logs in
        // straight away, so for almost the whole life of the device a session already
        // exists, and a comer who learned the target name from discovery is turned
        // away. Discovery DOES hand out that name - measured 2026-08-29.
        var iscsiTarget = new ISCSITarget(targetName, pullable);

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

    /// <summary>Puts the file system on the volume that the scenario asked for, if it asked for one.</summary>
    /// <remarks>
    /// Silence means an unformatted device, not missing information - ADR-27 - and RAW is
    /// in the format's own vocabulary, so this is a state a scenario can ask for
    /// on purpose rather than a gap.
    /// </remarks>
    private CreateOutcome? PutTheFileSystemOn(DeviceProperties properties)
    {
        if (FileSystemNames.ToApiName(properties.FileSystem) is not { } apiName)
        {
            // 🔴 THE LETTER ARRIVES WITH THE VOLUME, NOT WITH THE DISK - measured for W18. On
            // `test` the disk was visible 440 ms before its volume, and the letter Windows gives
            // came in the same sample as the volume, every time. Formatting has already waited
            // for the volume. A device left unformatted had not, so its letter was asked about
            // while Windows was still on its way to giving one - and a none read there found
            // nothing to take away.
            //
            // ⚠️ THE COST LIES ON ONE PATH, AND IT IS NAMED: a partition the system never
            // mounts waits out the whole attach limit here before the run goes on.
            if (PartitionTableBytes.FitsAPartition(properties))
            {
                _ = AttachWait.ForOurVolume(Drive);
            }

            return null;
        }

        if (!FormatOurDrive(apiName, properties.VolumeLabel))
        {
            // The device exists and is not what the scenario asked for. Reported
            // as a failure rather than as a success with a note, because a run
            // that hands back a device with the wrong file system has produced
            // evidence about the wrong thing.
            //
            // The device exists and is visible to the system on this path, so the
            // teardown has the most to undo of any of them.
            return FailedAndUndone(AdapterMessageKeys.FileSystemNotCreated, ExitCode.Runtime);
        }

        // Succeeded, and possibly not with what was asked for. FAT12 and FAT16
        // share one API name and the width is chosen by volume size, so this is
        // the only place the difference can be noticed at all.
        CreatedFileSystem = Volume is { } created ? WindowsStorage.ReadFileSystemName(created) : null;

        if (!FileSystemNames.Matches(properties.FileSystem, CreatedFileSystem))
        {
            _notes.Add(AdapterMessageKeys.FileSystemDiffers);
        }

        return null;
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
        AttachWait.ForOurVolume(Drive) is { } volume && WindowsStorage.FormatVolume(volume, fileSystem, label);

    /// <summary>Gives the device its drive letter and mounts it in its folder, as the scenario and the profile asked.</summary>
    private CreateOutcome? MakeItReachable(DeviceProperties properties)
    {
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
        if (Letter.Settle(Drive, properties.DriveLetter ?? RequestedDriveLetter.None, _notes) is { } refusal)
        {
            // The device exists and cannot be reached the way the scenario asked. That
            // is a failure rather than a success with a note: an application pointed at
            // a letter that never appeared writes somewhere else entirely, and the run
            // would report evidence about the wrong medium.
            //
            // ⚠️ THE AUDIT THAT FOUND THE OTHER FOUR PATHS MISSED THIS ONE, because it
            // arrived with the drive letter slice after that reading. Counting the paths
            // is worth doing again whenever one is added, rather than trusting a list.
            return FailedAndUndone(refusal, ExitCode.Runtime);
        }

        // 🔴 THE FOLDER AFTER THE LETTER, for the reason the letter comes after the file system:
        // each step works through the volume as the one before left it. A mount that failed is a
        // failure rather than a note - an application pointed at that folder would write into the
        // folder itself, on the person's own disk, and the run would report evidence about a
        // medium the application never touched.
        return Folder.Mount(Drive)
            ? null
            : FailedAndUndone(AdapterMessageKeys.MountPathNotAdded, ExitCode.Runtime);
    }

    /// <summary>Reads back what Windows made of the device, and hands it over.</summary>
    private CreateOutcome Finished(DeviceProperties properties)
    {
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
        ObservedLayout = WindowsStorage.ReadObservedLayout(Drive);

        // Null means the system could not be asked, which accuses nobody.
        if (PartitionTableBytes.LayoutAdopted(properties, ObservedLayout) == false)
        {
            _notes.Add(AdapterMessageKeys.LayoutNotAdopted);
        }

        return CreateOutcome.Success(new DeviceId(Drive.Serial), [.. _notes]);
    }

    /// <summary>Takes down what this attempt built, and answers with the failure and with what is still there.</summary>
    private CreateOutcome FailedAndUndone(string messageKey, ExitCode exitCode)
    {
        UndoTheAttempt();
        return CreateOutcome.Failed(messageKey, exitCode, [.. _notes]);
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
                UndoTheAttempt();
            }
#pragma warning disable CA1031 // everything: this runs while a failure is already being handled
            catch (Exception)
#pragma warning restore CA1031
            {
                _notes.Add(AdapterMessageKeys.CreationCleanupIncomplete);
            }
        }
        else if (_teardown == TeardownProgress.Started)
        {
            _notes.Add(AdapterMessageKeys.CreationCleanupIncomplete);
        }

        return CreateOutcome.Failed(AdapterMessageKeys.CreationThrew, ExitCode.Runtime, [.. _notes]);
    }

    /// <summary>Takes the device off the machine and checks that it went.</summary>
    public ReleaseOutcome Release()
    {
        // 🔴 VERIFIED, NOT DECLARED. The previous version returned success without
        // asking anything, so the machine readable report said the device was released
        // while it was still attached - inviolable rule 1 broken by the very code
        // written to honour it. Read before the teardown, which clears it.
        string serial = Drive.Serial;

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
        bool diskIsStillThere = serial.Length > 0 && PhysicalDrive.FindBySerial(serial, wasDriveNumber) >= 0;

        // The cleanup that DID happen is still incomplete by nature, and saying so is
        // the same rule pointing the other way. Measured: the target entry survives
        // removing the portal, iscsicli refuses to remove the target itself, and the
        // entry only disappears when the service restarts. The owner's decision is to
        // name that rather than restart a service other people on the machine share.
        ReleaseOutcome answer = _departure?.Answer(diskIsStillThere, residue) ?? ReleaseOutcome.Success(residue);
        _departure = null;
        return answer;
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
            ServiceStarted: _arrival.ServiceStarted,
            PortalAdded: _arrival.PortalAdded,
            LoginAttempted: _arrival.LoginAttempted,
            DeviceAppeared: Drive.Appeared);

        var residue = new List<string>(3);

        LiftTheFaults(owed, residue);
        TakeTheDeviceOffTheMachine(owed);

        // After the dismount, when Windows has sent everything it still held for this volume, and before
        // the medium goes with the disk below.
        _divergenceAtTheEnd = _disk?.ReadDivergence();
        Dispose();

        // After the logout, so that whatever the partition did not give back is a dead mount point
        // by now and can be cleared.
        residue.AddRange(Folder.PutBack());
        Serial = null;

        // The attribute we could not take off is listed FIRST, ahead of the two leftovers
        // this tool has always been unable to clean. Those two are expected and bounded -
        // they go away when the initiator service restarts. This one does not go away at
        // all, and it breaks the next run rather than this one.
        residue.AddRange(owed.Residue);
        _teardown = TeardownProgress.Finished;
        return residue;
    }

    /// <summary>Makes the device ordinary again: no fault, no full volume, no read only attribute.</summary>
    /// <param name="owed">What this run has to undo.</param>
    /// <param name="residue">Where an attribute that would not come off is named.</param>
    private void LiftTheFaults(DeviceTeardown owed, List<string> residue)
    {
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
            Target?.Disarm();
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
        if (!Arming.WaitUntilStopped())
        {
            residue.Add(AdapterMessageKeys.MediumLeftProtected);
        }

        // 🔴 THE BALLAST GOES BEFORE ANYTHING TOUCHES THE VOLUME - ADR-65 point 4. A run's evidence
        // has normally given it back already. `device create` closes no evidence, and a run that
        // failed on the way does not reach that line. An open handle on the volume is what makes a
        // dismount and a release fail (OBS-107), and its deletion writes to the device, which has
        // to still be there to take it. After the deferred thread has stopped, so no ballast can be
        // laid behind this line - and one being laid when it was told to stop is refused here.
        Ballast.GiveBack();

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
        if (owed.ClearsTheReadOnlyAttribute && !WindowsStorage.SetDiskReadOnly(Drive, false))
        {
            residue.Add(AdapterMessageKeys.MediumLeftProtected);
        }
    }

    /// <summary>Takes every fault off a device that stays, so that Windows can write out what it still holds.</summary>
    /// <remarks>
    /// For the check after reconnecting. The schedule stopped with the evidence, and what is left is the
    /// read only state write-protect gave the disk, which the teardown would only take off later.
    /// </remarks>
    /// <returns>False when a fault may still be in force.</returns>
    public bool LetTheMediumTakeWrites()
    {
        Target?.Disarm();

        return Arming.WaitUntilStopped()
            && (!Arming.MediumMayBeProtected || WindowsStorage.SetDiskReadOnly(Drive, false));
    }

    /// <summary>Lets go of the volume, logs the session out and takes the portal away, in that order.</summary>
    /// <param name="owed">What this run has to undo.</param>
    private void TakeTheDeviceOffTheMachine(DeviceTeardown owed)
    {
        Folder.Unmount(Drive);

        if (owed.LooksForAVolume)
        {
            PutTheVolumeDown();
        }

        if (owed.LogsOut)
        {
            _departure?.LogOut(_driveNumber, owed.LooksForAVolume ? PutTheVolumeDown : () => { });
        }

        if (owed.RemovesThePortal)
        {
            _arrival.RemoveThePortal();
        }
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
        if (Volume is { } mounted)
        {
            _ = WindowsVolume.Flush(mounted, Drive.Serial);
            WindowsVolume.Dismount(mounted, Drive.Serial);
        }
    }

    /// <summary>Takes down what a failed creation built, and keeps what is worth telling about it.</summary>
    private void UndoTheAttempt()
    {
        _notes.AddRange(TearDown());

        if (_departure?.WorthSaying is { } said)
        {
            _notes.Add(said);
        }

        _departure = null;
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
        Ballast.GiveBack();

        _server?.Stop();
        _server = null;
        _disk = null;
        Target = null;
        _driveNumber = -1;
    }
}
