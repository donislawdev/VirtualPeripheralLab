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
    private readonly byte[] _supportedPages;
    private readonly byte[] _serialPage;
    private readonly byte[] _capacity10;
    private readonly byte[] _capacity16;

    public VplScsiTarget(VirtualDisk disk, DeviceProperties properties, string serial)
    {
        ArgumentNullException.ThrowIfNull(disk);
        ArgumentNullException.ThrowIfNull(properties);

        _inner = new VirtualSCSITarget([disk]);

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

    public override SCSIStatusCodeName ExecuteCommand(
        byte[] commandBytes,
        LUNStructure lun,
        byte[] data,
        out byte[] response)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        byte operation = commandBytes[0];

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
