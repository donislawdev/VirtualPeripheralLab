using ISCSI.Server;
using SCSI;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The SCSI target that answers for one virtual device.
/// </summary>
/// <remarks>
/// Intercepts exactly the commands whose answers carry device identity and geometry,
/// and delegates everything else to the library. Intercepting more would mean
/// reimplementing a SCSI stack that already works, intercepting less would mean the
/// device is whatever the library decided rather than what the scenario asked for.
///
/// 🔴 A TRAP INHERITED FROM THE PROBES, kept written down because it cost a
/// measurement run: the STANDARD inquiry is not handled here. It is handled inside
/// the library's own target, and the only way to change its fields is the event this
/// class subscribes to. A hook attached to the wrong object produces a symptom
/// indistinguishable from the mechanism not existing - the device attaches, the
/// fields are the library's defaults, and nothing anywhere says so.
///
/// THIS IS THE HOT PATH. Handling one command runs once per operation the
/// application performs, which is tens of thousands of times when copying a large
/// file. No logging, no allocation beyond the answer itself, no locks.
/// </remarks>
internal sealed class VplScsiTarget : SCSITarget
{
    private readonly VirtualSCSITarget _inner;
    private readonly VirtualDisk _disk;
    private bool _identityAttached;
    private readonly (long Offset, long Length)? _corruptionRange;
    private readonly byte[] _supportedPages;
    private readonly byte[] _serialPage;
    private readonly byte[] _capacity10;
    private readonly byte[] _capacity16;

    public VplScsiTarget(VirtualDisk disk, DeviceProperties properties, string serial)
    {
        ArgumentNullException.ThrowIfNull(disk);
        ArgumentNullException.ThrowIfNull(properties);

        _inner = new VirtualSCSITarget([disk]);
        _disk = disk;

        SectorSizeKind sectorSize = properties.SectorSize
            ?? throw new ArgumentException("Sector size is required to create a device.", nameof(properties));
        long reportedSizeBytes = properties.ReportedSizeBytes
            ?? throw new ArgumentException("A capacity is required to create a device.", nameof(properties));

        int logicalBytes = sectorSize.LogicalBytes();
        long reportedSectors = ScsiAnswers.ReportedSectors(reportedSizeBytes, logicalBytes);
        int exponent = ScsiAnswers.LogicalBlocksPerPhysicalExponent(sectorSize);

        // Built once in the constructor rather than per command. The hot path may not
        // allocate, and these answers never change for the life of a device.
        _supportedPages = ScsiAnswers.SupportedVpdPages();
        _serialPage = ScsiAnswers.UnitSerialNumber(serial);
        _capacity10 = ScsiAnswers.ReadCapacity10(reportedSectors, logicalBytes);
        _capacity16 = ScsiAnswers.ReadCapacity16(reportedSectors, logicalBytes, exponent);

        // 🔴 FROM THE CORE, and the executor does not get a vote. Architecture 2c: the
        // executor carries out and never decides, because an executor choosing its own
        // fault parameters makes the seed worthless and the run unrepeatable. What the
        // range IS, and why it is this one rather than the whole device, is ADR-29.
        //
        // Counted from the REAL size, never the reported one. A device that lies about
        // its capacity would otherwise corrupt bytes past its own end, which the write
        // path silently drops - the fault would be armed on nothing.
        _corruptionRange = DeviceLayout.SilentCorruptionRange(
            properties.SizeBytes
                ?? throw new ArgumentException("A size is required to create a device.", nameof(properties)),
            logicalBytes);

        Removable = properties.Removable
            ?? throw new ArgumentException("Removability is required to create a device.", nameof(properties));
        Vendor = properties.Vendor;
        Product = properties.Product;
        Revision = properties.Revision;
    }

    private bool Removable { get; }

    private string Vendor { get; }

    private string Product { get; }

    private string Revision { get; }

    /// <summary>
    /// Attaches the standard inquiry hook to the object that actually serves it.
    /// </summary>
    /// <remarks>
    /// Separate from the constructor because the wiring is the part that goes wrong.
    /// The removable bit rides on this event and nothing else - the interception below
    /// never sees a non-VPD inquiry.
    /// </remarks>
    public void AttachIdentity()
    {
        // Called once today, and this refuses the second call rather than trusting that
        // it stays that way. Every call used to add ANOTHER handler with nothing taking
        // one off, so the answers would be written twice - harmless while they agree,
        // and impossible to reason about the moment they do not. The method is public
        // and its own remarks call it the part that goes wrong.
        if (_identityAttached)
        {
            throw new InvalidOperationException(
                "The identity is already attached to this target. Attaching it twice adds "
                + "a second handler and nothing removes the first.");
        }

        _identityAttached = true;

        _inner.OnStandardInquiry += (_, e) =>
        {
            e.Data.RMB = Removable;
            e.Data.VendorIdentification = Vendor;
            e.Data.ProductIdentification = Product;
            e.Data.ProductRevisionLevel = Revision;
        };
    }

    /// <summary>The fault this device is currently behaving as, if any.</summary>
    /// <remarks>
    /// Volatile because it is written by the run's own thread and read on the
    /// library's, once per operation. A lock here would sit on the hot path and buy
    /// nothing - a single enum write is already atomic, and there is no invariant
    /// spanning two fields to protect.
    /// </remarks>
    private volatile FaultKind _activeFault = FaultKind.None;

    /// <summary>How long the active fault holds each data operation back, in milliseconds.</summary>
    /// <remarks>
    /// 🔴 A SECOND FIELD BESIDE THE FAULT, AND THE PAIR IS NOT ATOMIC. Arming writes the
    /// delay FIRST and the kind SECOND, so the hot path can never read Latency beside a
    /// delay belonging to nothing - the worst it can read is the old fault beside a new
    /// delay, and no fault but this one looks at the number. Disarming reverses it: the
    /// kind goes to None first, so a delay left behind is never applied.
    ///
    /// A lock would make the pair atomic and would sit on a path that runs tens of
    /// thousands of times per copied file (architecture 15b), to protect an ordering
    /// that costs two lines to get right.
    /// </remarks>
    private volatile int _delayMs;

    private long _refusedOperations;

    private long _delayedOperations;

    /// <summary>How many operations the active fault has actually refused.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE EVIDENCE, and arming is not. A run may only claim a fault was
    /// injected once the device has refused something - claiming it on the strength
    /// of having armed it would report an intention as a result, which inviolable
    /// rule 1 forbids.
    /// </remarks>
    public long RefusedOperations => Volatile.Read(ref _refusedOperations);

    /// <summary>How many operations this device actually served on the medium.</summary>
    /// <remarks>
    /// Counted by the disk rather than here, so that an operation this target REFUSED is
    /// not also counted as served - the refusal returns above without the disk ever
    /// being asked.
    /// </remarks>
    public long ServedOperations => _disk.ServedOperations;

    /// <summary>How many bytes an armed corruption actually changed on the way out.</summary>
    public long AlteredBytes => _disk.AlteredBytes;

    /// <summary>How many data operations an armed delay actually held back.</summary>
    /// <remarks>
    /// Counted AFTER the wait rather than before it, so an operation still sleeping is
    /// not yet reported as delayed. Measured on the test machine 2026-09-07: a fault
    /// lifted while an operation is in flight does not cancel that operation, which
    /// finishes its wait and only then is counted - the count and the elapsed time stay
    /// consistent with each other rather than one running ahead.
    /// </remarks>
    public long DelayedOperations => Volatile.Read(ref _delayedOperations);

    /// <summary>Makes this device start behaving as the given fault describes.</summary>
    /// <returns><c>false</c> when this device cannot carry the fault at all.</returns>
    /// <remarks>
    /// Returns a verdict rather than assuming success, because one of the two faults
    /// needs somewhere to bite. A device holding no whole sector has no range to corrupt,
    /// and arming silently on it would leave the run reporting an armed fault that could
    /// never fire - an intention dressed as a result.
    /// </remarks>
    public bool Arm(FaultKind fault, FaultParameters parameters)
    {
        bool altersContent = FaultBehaviour.AltersContentOnRead(fault);

        if (altersContent && _corruptionRange is null)
        {
            return false;
        }

        // 🔴 SET ON EVERY ARMING, not only when a content fault arrives. The port
        // promises that a second fault REPLACES the first, and a branch that only
        // switched corruption ON would leave it running under write-error - a device
        // returning altered bytes while the run reports a fault that says nothing about
        // content. Unreachable today, because a run injects once; the contract is what
        // has to be true, not the current call pattern.
        _disk.SetCorruption(altersContent ? _corruptionRange : null);

        // 🔴 ORDER IS LOAD BEARING IN BOTH DIRECTIONS, and it is the whole reason these
        // two fields need no lock. Arming: the delay lands BEFORE the kind, so a reader
        // seeing Latency always sees the delay that belongs to it. Disarming: the kind
        // goes to None first and only then is the delay cleared, so a delay outliving
        // its fault by a few instructions is never applied to anything.
        //
        // A fault that takes no delay clears it rather than leaving the previous one -
        // same argument as the corruption line above, and the same failure if skipped: a
        // device still waiting under a fault whose report says nothing about waiting.
        if (FaultBehaviour.DelaysOperations(fault))
        {
            _delayMs = parameters.DelayMs;
            _activeFault = fault;
        }
        else
        {
            _activeFault = fault;
            _delayMs = 0;
        }

        return true;
    }

    public override SCSIStatusCodeName ExecuteCommand(
        byte[] commandBytes,
        LUNStructure lun,
        byte[] data,
        out byte[] response)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        // 🔴 THE BYTES ARRIVE FROM ANY PROCESS ON THE MACHINE, AT ANY PRIVILEGE LEVEL.
        // That sentence is already written above the executor that opens this socket,
        // and this was the one place in the product reading from that surface without
        // checking anything. An empty command block indexed the array below and threw
        // on one of the library's threads, where nothing catches - so a stranger could
        // end the run of somebody who was testing their own application.
        //
        // Answered with a check condition rather than ignored, because a command that
        // makes no sense is a command that failed, and silence would leave the caller
        // waiting for an answer that never comes.
        if (commandBytes.Length < 1)
        {
            response = [];
            return SCSIStatusCodeName.CheckCondition;
        }

        byte operation = commandBytes[0];

        // 🔴 BEFORE THE WORK, BECAUSE THAT IS WHAT A SLOW MEDIUM IS. The medium is not
        // slow at deciding what to do, it is slow at answering, and an operation held
        // back here is one the initiator is waiting on - which is the whole evidence
        // this fault has. Nothing else about the command changes: it is served
        // afterwards, correctly, with no error and no altered byte.
        //
        // The cost on a device with no fault is one comparison against a field already
        // in cache, the same as the branch below, and neither the delay nor the counter
        // is touched.
        //
        // ⚠️ THE WAIT IS NOT INTERRUPTIBLE AND THAT IS MEASURED, NOT ASSUMED. Lifting
        // the fault does not cancel an operation already sleeping here - measured on the
        // test machine 2026-09-07, where a control arm at zero delay took 19 seconds
        // because one operation from the previous arm was still inside this line. The
        // teardown disarms before releasing, so the longest a release can be held up is
        // one delay, and the range that delay may take is bounded for this reason among
        // others (FaultLimits).
        if (FaultBehaviour.DelaysOperations(_activeFault)
            && ScsiAnswers.IsDataOperation(operation))
        {
            int delayMs = _delayMs;
            if (delayMs > 0)
            {
                Thread.Sleep(delayMs);

                // Counted AFTER the wait, so an operation still sleeping is not yet
                // claimed as delayed. A run reading the counter while one is in flight
                // gets the number it can prove.
                Interlocked.Increment(ref _delayedOperations);
            }
        }

        // FIRST AMONG THE FAULTS THAT CHANGE THE ANSWER, and the order is about cost
        // rather than precedence. On a device with
        // no fault this is one comparison against a field already in cache, which is
        // what keeps the check affordable on a path that runs tens of thousands of
        // times while an application copies a single file.
        //
        // Reads, INQUIRY and READ CAPACITY still answer normally while write-error is
        // active. That is the fault as the catalogue describes it - the medium refuses
        // to ACCEPT bytes, it does not disappear - and a device that stopped answering
        // identity queries would be an abrupt-disconnect wearing the wrong name.
        //
        // 🔴 THE TEST NAMES THE FAULT AND MUST KEEP NAMING IT. This line asked "is any
        // fault active" while exactly one existed, which was correct and became wrong
        // the moment a second arrived: silent-corruption succeeds at every write by
        // definition, and a device refusing them would be write-error under the wrong
        // name - the failure that is worst here, because the run still looks right.
        if (FaultBehaviour.RefusesWrites(_activeFault) && ScsiAnswers.IsWrite(operation))
        {
            Interlocked.Increment(ref _refusedOperations);

            // 🔴 THE SENSE DATA NAMES THE FAULT, and until write-protect arrived there
            // was only one thing it could say. Both codes were measured to reach an
            // application through a file system as ERROR_IO_DEVICE 1117 - the storage
            // stack collapses sense data into one code, which is why the scenario format
            // no longer offers to choose it (ADR-12), and the tool reports the code that
            // ARRIVED instead. They are still told apart here, because the sense data is
            // what the device says about itself and a protected medium claiming a medium
            // error would be lying to anything that reads it.
            //
            // ⚠️ FOR write-protect THIS BRANCH IS THE BACKSTOP, NOT THE MECHANISM.
            // Windows turns a write to a read only disk away before it reaches us, so in
            // an ordinary run this never fires for it - measured, the counter did not
            // move under either write route. It fires for an initiator that ignores the
            // MODE SENSE answer, and the socket is open to any process on the machine,
            // so that is a real case rather than a hypothetical one.
            response = FaultBehaviour.ReportsMediumProtected(_activeFault)
                ? SenseDataParameter.GetDataProtectSenseData().GetBytes()
                : SenseDataParameter.GetMediumErrorWriteFaultSenseData().GetBytes();

            return SCSIStatusCodeName.CheckCondition;
        }

        // 🔴 THE MEDIUM ANSWERING FOR ITSELF, which is a different job from refusing
        // above. Measured on 2026-09-06: this bit alone stops nothing - twenty nine
        // writes reached the medium across two runs while it was set - but it is what
        // makes Get-Disk report the medium read only and what makes a volume mounted
        // afterwards come up read only. Without it the disk would say it is writable
        // while the tool claims a write protected medium, which is a device lying about
        // itself in the one product whose whole job is being honest about devices.
        //
        // The inner target composes the answer and one bit of it is overwritten, rather
        // than the whole answer being built here. It carries the block descriptor and
        // the mode pages Windows asked for, and rebuilding those to change a flag would
        // be copying somebody else's work in order to edit it.
        //
        // ⚠️ MODE SENSE(6) IS THE ONE WINDOWS SENDS. The ten byte form is handled too
        // because the command exists and an initiator may use it, not because it was
        // observed - measured, only 0x1A arrived. Its header is longer, so the flag sits
        // one byte further along.
        if (FaultBehaviour.ReportsMediumProtected(_activeFault)
            && ScsiAnswers.IsModeSense(operation))
        {
            SCSIStatusCodeName answered = _inner.ExecuteCommand(commandBytes, lun, data, out response);

            if (answered == SCSIStatusCodeName.Good)
            {
                ScsiAnswers.MarkWriteProtected(response, operation);
            }

            return answered;
        }

        // Each branch below states the length IT needs rather than one check up front
        // covering the longest of them. A single check would refuse a short command that
        // the inner target handles perfectly well, which trades one wrong answer for
        // another.
        // 🔴 A COPY RATHER THAN THE CACHED ARRAY ITSELF. These four answers are built
        // once because the hot path may not allocate - and identity queries are not the
        // hot path. Handing out the array means trusting the library never to trim it to
        // an allocation length or pad it in place, and the failure that would cause is
        // the worst kind this product has: the device keeps working and reports the
        // wrong identity, permanently, for every query after the first.
        //
        // ⚠️ Copying is cheaper to be sure of than reading somebody else's code, and it
        // costs one small allocation on commands Windows sends a handful of times per
        // session. WRITE and READ do not come through here.
        if (operation == ScsiAnswers.InquiryOpcode && commandBytes.Length >= 3)
        {
            bool vitalProductData = (commandBytes[1] & 0x01) != 0;

            if (vitalProductData)
            {
                byte page = commandBytes[2];

                if (page == ScsiAnswers.SupportedPagesPage)
                {
                    response = [.. _supportedPages];
                    return SCSIStatusCodeName.Good;
                }

                if (page == ScsiAnswers.UnitSerialNumberPage)
                {
                    response = [.. _serialPage];
                    return SCSIStatusCodeName.Good;
                }
            }
        }
        else if (operation == ScsiAnswers.ReadCapacity10Opcode)
        {
            response = [.. _capacity10];
            return SCSIStatusCodeName.Good;
        }
        else if (operation == ScsiAnswers.ServiceActionIn16Opcode
                 && commandBytes.Length >= 2
                 && (commandBytes[1] & 0x1F) == ScsiAnswers.ReadCapacity16ServiceAction)
        {
            response = [.. _capacity16];
            return SCSIStatusCodeName.Good;
        }

        // 🔴 THE LIBRARY DOES NOT CHECK THE LENGTH EITHER, AND THAT IS MEASURED RATHER
        // THAN FEARED. On 2026-09-03 a command block carrying only the INQUIRY opcode
        // reached SCSI.InquiryCommand's constructor and came back as an
        // IndexOutOfRangeException. Guarding only the bytes THIS class reads would have
        // left the process exactly as easy to end - the refusal would simply have moved
        // one frame deeper.
        //
        // ⚠️ CATCHING BROADLY HERE IS DELIBERATE AND IS NOT A HABIT TO COPY. This method
        // runs on the library's own threads, where an escaping exception ends the process
        // instead of the request, and the bytes reaching it come from any process on the
        // machine. A refusal is an answer; a dead process is somebody's test run lost.
        // Everywhere else in this product a narrow catch is the rule.
        try
        {
            return _inner.ExecuteCommand(commandBytes, lun, data, out response);
        }
        catch (Exception failure) when (WorthRefusingRatherThanDyingOn(failure))
        {
            response = [];
            return SCSIStatusCodeName.CheckCondition;
        }
    }

    /// <summary>Whether a failure from the inner target should become a refusal.</summary>
    /// <remarks>
    /// Named rather than written inline so that the decision has somewhere to be read,
    /// and so that a mutation can express turning it off - a filter written into the
    /// catch clause could only be mutated into something the compiler rejects.
    ///
    /// The two left out are the ones where continuing is not a choice anybody has: the
    /// process is already past saving, and answering a SCSI command on the way down
    /// would be pretending otherwise.
    /// </remarks>
    private static bool WorthRefusingRatherThanDyingOn(Exception failure) =>
        failure is not OutOfMemoryException and not StackOverflowException;
}
