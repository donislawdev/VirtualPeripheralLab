using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Everything that only a 512e device is able to tell apart.
/// </summary>
/// <remarks>
/// 🔴 THIS CLASS EXISTS BECAUSE THREE SEPARATE MUTATIONS SURVIVED THE WHOLE SUITE.
/// Measured 2026-09-03: replacing LogicalBytes with PhysicalBytes in the record
/// builder's buffer length, in the declared partition geometry, and in the capacity
/// the target reports on the wire left all 127 tests in this project green, one at a
/// time. None of the three is a defect today - the code asks for the logical size in
/// all three places. What was missing is anything that would notice if it stopped.
///
/// 🔴 WHY THE SUITE COULD NOT NOTICE, and it is the same shape as the boot signature
/// defect W7 found rather than a coincidence. The vocabulary has three sector kinds
/// and only one of them separates the two sizes:
///
///   512   - logical 512,  physical 512   - the two coincide
///   4Kn   - logical 4096, physical 4096  - the two coincide
///   512e  - logical 512,  physical 4096  - the ONLY one that disagrees
///
/// A test written on 512 or on 4Kn passes whichever size the code reaches for. Before
/// this file, 512e appeared in exactly two assertions in the whole suite - the boot
/// signature offset and the exponent - and neither of them reads a size. So the
/// distinguishing shape existed in the vocabulary and was absent from the evidence.
///
/// ⚠️ THE BYTE FORMS ARE NO USE HERE AND THAT IS WORTH KNOWING BEFORE EDITING THIS.
/// A partition of n sectors of s bytes is n*s bytes whichever s the arithmetic used,
/// so DeclaredPartition's OffsetBytes and SizeBytes come out IDENTICAL under the
/// mutation. Only the SECTOR forms move, and the record on the medium carries the
/// sector forms. Assertions here are on sectors and on bytes read out of the record.
/// </remarks>
public sealed class EmulatedSectorGeometryTests
{
    private const long DeviceBytes = 64 * 1024 * 1024;
    private const string Serial = "VPLTESTSERIAL01";

    private static DeviceProperties Device(SectorSizeKind kind) =>
        new() { SizeBytes = DeviceBytes, SectorSize = kind, Removable = true };

    /// <summary>
    /// 🔴 THE FLOOR. This class is only worth anything if 512e really does separate the
    /// two sizes, so that is asserted rather than assumed.
    /// </summary>
    /// <remarks>
    /// Without this every test below could be satisfied by a vocabulary in which all
    /// three kinds coincide - which is exactly the state the rest of the suite was
    /// unknowingly testing. The other two kinds are asserted to coincide for the same
    /// reason: they are named here as the shapes that CANNOT carry this evidence.
    /// </remarks>
    [Fact]
    public void OnlyTheEmulatedShapeSeparatesTheLogicalSizeFromThePhysicalOne()
    {
        Assert.Equal(512, SectorSizeKind.Emulated512.LogicalBytes());
        Assert.Equal(4096, SectorSizeKind.Emulated512.PhysicalBytes());

        Assert.Equal(
            SectorSizeKind.Native512.PhysicalBytes(),
            SectorSizeKind.Native512.LogicalBytes());

        Assert.Equal(
            SectorSizeKind.Native4K.PhysicalBytes(),
            SectorSizeKind.Native4K.LogicalBytes());
    }

    /// <summary>
    /// The record covers one LOGICAL sector, which on 512e is 512 bytes and not 4096.
    /// </summary>
    /// <remarks>
    /// Its neighbour in PartitionTableBytesTests is called "whatever the sector size"
    /// and checked two of the three kinds. The buffer exists to cover the sector the
    /// write addresses, and the write addresses logical sectors, so a 4096 byte buffer
    /// here would overwrite the seven logical sectors after sector zero.
    /// </remarks>
    [Fact]
    public void TheRecordCoversOneLogicalSectorOnA512eDevice()
    {
        byte[] record = PartitionTableBytes.Build(Device(SectorSizeKind.Emulated512), 1);

        Assert.Equal(512, record.Length);
    }

    /// <summary>
    /// 🔴 THE ALIGNMENT GAP IS COUNTED IN LOGICAL SECTORS - 2048 of them, not 256.
    /// </summary>
    /// <remarks>
    /// Windows reads the LBA fields of a partition entry in logical sectors, so a gap
    /// counted in physical ones would start the partition at 128 KiB while the tool
    /// went on reporting a megabyte, and would declare a partition an eighth of the
    /// length it meant. The device would still appear, which is what makes this quiet.
    /// </remarks>
    [Fact]
    public void TheAlignmentGapIsCountedInLogicalSectorsOnA512eDevice()
    {
        DeviceProperties device = Device(SectorSizeKind.Emulated512);

        DeclaredPartition declared = PartitionTableBytes.PartitionDeclaredBy(device)!.Value;

        Assert.Equal(2048L, declared.FirstSector);
        Assert.Equal((DeviceBytes / 512) - 2048, declared.SectorCount);

        // And the same numbers as the record really carries them, because the record is
        // what Windows reads. The declared partition being right while the bytes written
        // were wrong would be a disagreement nothing else here notices.
        byte[] record = PartitionTableBytes.Build(device, 1);

        Assert.Equal(2048u, ReadUInt32(record, 0x1BE + 8));
        Assert.Equal((uint)((DeviceBytes / 512) - 2048), ReadUInt32(record, 0x1BE + 12));
    }

    /// <summary>
    /// 🔴 THE CAPACITY ON THE WIRE CARRIES THE LOGICAL BLOCK LENGTH.
    /// </summary>
    /// <remarks>
    /// This is the answer Windows asks for once per session and believes for the life
    /// of it. A device reporting 4096 byte blocks while addressing 512 byte ones tells
    /// the operating system it is eight times larger than it is, and this project has
    /// already measured what a capacity nobody can honour does: an application wrote
    /// 90 MB to a 64 MB device, was told every write succeeded, and flushed without an
    /// error. Silent loss, in the one place where nothing downstream can catch it.
    ///
    /// Asked through ExecuteCommand rather than through ScsiAnswers directly, because
    /// ScsiAnswers is handed the block length by its caller and it was the CALLER that
    /// the surviving mutation changed. A test below the seam would have stayed green.
    /// </remarks>
    [Fact]
    public void TheCapacityReportedOnTheWireCarriesTheLogicalBlockLength()
    {
        var disk = new VirtualDisk(DeviceBytes, 512);
        var target = new VplScsiTarget(disk, Device(SectorSizeKind.Emulated512), Serial);

        byte[] sixteen = new byte[16];
        sixteen[0] = ScsiAnswers.ServiceActionIn16Opcode;
        sixteen[1] = ScsiAnswers.ReadCapacity16ServiceAction;

        SCSIStatusCodeName status =
            target.ExecuteCommand(sixteen, new LUNStructure(0), [], out byte[] capacity16);

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.Equal(512u, ReadUInt32BigEndian(capacity16, 8));
        Assert.Equal((ulong)(DeviceBytes / 512) - 1, ReadUInt64BigEndian(capacity16, 0));

        // The ten byte form answers the same question and older callers ask it instead.
        byte[] ten = new byte[10];
        ten[0] = ScsiAnswers.ReadCapacity10Opcode;

        status = target.ExecuteCommand(ten, new LUNStructure(0), [], out byte[] capacity10);

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.Equal(512u, ReadUInt32BigEndian(capacity10, 4));
        Assert.Equal((uint)(DeviceBytes / 512) - 1, ReadUInt32BigEndian(capacity10, 0));
    }

    /// <summary>
    /// The physical size travels in the exponent, and that is the only place it travels.
    /// </summary>
    /// <remarks>
    /// The pair matters more than either half. Eight logical blocks per physical one is
    /// what makes this device 512e rather than 512, so a reader that saw a block length
    /// of 512 and an exponent of zero would be looking at a plain 512 device. Asserting
    /// the block length alone would be satisfied by exactly that.
    /// </remarks>
    [Fact]
    public void ThePhysicalSizeIsCarriedByTheExponentAndNotByTheBlockLength()
    {
        var disk = new VirtualDisk(DeviceBytes, 512);
        var target = new VplScsiTarget(disk, Device(SectorSizeKind.Emulated512), Serial);

        byte[] sixteen = new byte[16];
        sixteen[0] = ScsiAnswers.ServiceActionIn16Opcode;
        sixteen[1] = ScsiAnswers.ReadCapacity16ServiceAction;

        target.ExecuteCommand(sixteen, new LUNStructure(0), [], out byte[] capacity16);

        // Eight logical blocks to a physical one, expressed as the power of two.
        Assert.Equal(3, capacity16[13] & 0x0F);
        Assert.Equal(512u, ReadUInt32BigEndian(capacity16, 8));
    }

    private static uint ReadUInt32(byte[] record, int offset) =>
        (uint)(record[offset]
            | (record[offset + 1] << 8)
            | (record[offset + 2] << 16)
            | (record[offset + 3] << 24));

    private static uint ReadUInt32BigEndian(byte[] answer, int offset) =>
        (uint)((answer[offset] << 24)
            | (answer[offset + 1] << 16)
            | (answer[offset + 2] << 8)
            | answer[offset + 3]);

    private static ulong ReadUInt64BigEndian(byte[] answer, int offset)
    {
        ulong value = 0;
        for (int index = 0; index < 8; index++)
        {
            value = (value << 8) | answer[offset + index];
        }

        return value;
    }
}
