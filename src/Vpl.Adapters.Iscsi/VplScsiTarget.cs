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

    private int _refusedOperations;

    /// <summary>How many operations the active fault has actually refused.</summary>
    /// <remarks>
    /// 🔴 THIS IS THE EVIDENCE, and arming is not. A run may only claim a fault was
    /// injected once the device has refused something - claiming it on the strength
    /// of having armed it would report an intention as a result, which inviolable
    /// rule 1 forbids.
    /// </remarks>
    public int RefusedOperations => Volatile.Read(ref _refusedOperations);

    /// <summary>How many operations this device actually served on the medium.</summary>
    /// <remarks>
    /// Counted by the disk rather than here, so that an operation this target REFUSED is
    /// not also counted as served - the refusal returns above without the disk ever
    /// being asked.
    /// </remarks>
    public int ServedOperations => _disk.ServedOperations;

    /// <summary>How many bytes an armed corruption actually changed on the way out.</summary>
    public long AlteredBytes => _disk.AlteredBytes;

    /// <summary>Makes this device start behaving as the given fault describes.</summary>
    /// <returns><c>false</c> when this device cannot carry the fault at all.</returns>
    /// <remarks>
    /// Returns a verdict rather than assuming success, because one of the two faults
    /// needs somewhere to bite. A device holding no whole sector has no range to corrupt,
    /// and arming silently on it would leave the run reporting an armed fault that could
    /// never fire - an intention dressed as a result.
    /// </remarks>
    public bool Arm(FaultKind fault)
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

        _activeFault = fault;
        return true;
    }

    public override SCSIStatusCodeName ExecuteCommand(
        byte[] commandBytes,
        LUNStructure lun,
        byte[] data,
        out byte[] response)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        byte operation = commandBytes[0];

        // FIRST, and the order is about cost rather than precedence. On a device with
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

            // MEDIUM ERROR / WRITE FAULT. Measured to reach the application as
            // ERROR_IO_DEVICE 1117 - the storage stack collapses sense data into one
            // code, which is why the scenario format no longer offers to choose it
            // (ADR-12). The tool reports the code that ARRIVED instead.
            response = SenseDataParameter.GetMediumErrorWriteFaultSenseData().GetBytes();
            return SCSIStatusCodeName.CheckCondition;
        }

        if (operation == ScsiAnswers.InquiryOpcode)
        {
            bool vitalProductData = (commandBytes[1] & 0x01) != 0;

            if (vitalProductData)
            {
                byte page = commandBytes[2];

                if (page == ScsiAnswers.SupportedPagesPage)
                {
                    response = _supportedPages;
                    return SCSIStatusCodeName.Good;
                }

                if (page == ScsiAnswers.UnitSerialNumberPage)
                {
                    response = _serialPage;
                    return SCSIStatusCodeName.Good;
                }
            }
        }
        else if (operation == ScsiAnswers.ReadCapacity10Opcode)
        {
            response = _capacity10;
            return SCSIStatusCodeName.Good;
        }
        else if (operation == ScsiAnswers.ServiceActionIn16Opcode
                 && (commandBytes[1] & 0x1F) == ScsiAnswers.ReadCapacity16ServiceAction)
        {
            response = _capacity16;
            return SCSIStatusCodeName.Good;
        }

        return _inner.ExecuteCommand(commandBytes, lun, data, out response);
    }
}
