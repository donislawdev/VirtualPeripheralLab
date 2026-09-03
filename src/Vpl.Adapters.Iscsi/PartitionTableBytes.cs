using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Builds the master boot record a virtual device is created with.
/// </summary>
/// <remarks>
/// PURE BYTE ARITHMETIC, no operating system in it, exactly like ScsiAnswers next
/// door - and for the same reason. The live path can only be exercised on the
/// measurement machine, so everything that CAN be decided without a device is
/// decided here, where a unit test can reach it. The analyser drew this line once
/// already: marking the whole assembly Windows-only was rejected because this half
/// is arithmetic.
///
/// WRITTEN BY HAND RATHER THAN THROUGH DiskAccessLibrary, which does carry a
/// MasterBootRecord type. Two reasons, both practical. Its PartitionTableEntry
/// exposes CHS addresses as a separate type that still has to be filled in
/// correctly, so the arithmetic below would be written either way. And a record
/// built here is testable without a Disk instance, while the library's writer takes
/// one.
///
/// A LAYOUT DERIVED RATHER THAN CHOSEN - ADR-25. One primary partition spanning the
/// device, MBR scheme, because the scenario format has no field to say otherwise and
/// a field with one possible value is ceremony.
/// </remarks>
public static class PartitionTableBytes
{
    /// <summary>Where the first partition starts. 1 MiB in, expressed in sectors.</summary>
    /// <remarks>
    /// The alignment every current tool uses, and it is alignment rather than
    /// tradition: a partition starting at sector 63 straddles physical sectors on a
    /// 4Kn or 512e device, so every write turns into a read-modify-write. This
    /// product creates 512e and 4Kn devices deliberately, so the misalignment would
    /// be ours rather than the scenario's.
    /// </remarks>
    private const long AlignmentBytes = 1024 * 1024;

    /// <summary>Partition type for a Windows installable file system.</summary>
    /// <remarks>
    /// 0x07 covers NTFS and exFAT both, which is why one value serves the two file
    /// systems this slice creates. It is what Windows itself writes for either.
    /// </remarks>
    private const byte InstallableFileSystem = 0x07;

    /// <summary>Bytes of a master boot record, always one sector long.</summary>
    /// <remarks>
    /// The BUFFER is as long as one sector rather than a fixed 512, because the write
    /// carrying it covers sector zero and a short buffer would leave the rest of that
    /// sector holding whatever was there before.
    ///
    /// THE STRUCTURE INSIDE IT IS STILL 512 BYTES. This remark used to add that a 512
    /// byte buffer would also put the signature in the wrong place, which was the same
    /// mistake the code made. Disk signature, partition entry and boot signature all
    /// sit at their classic offsets whatever the sector size, and only the buffer grows
    /// with it. Measured, see the note at the signature below.
    /// </remarks>
    public static byte[] Build(DeviceProperties properties, uint diskSignature)
    {
        ArgumentNullException.ThrowIfNull(properties);

        int sectorBytes = properties.SectorSize!.Value.LogicalBytes();

        var record = new byte[sectorBytes];

        // A disk signature of zero makes Windows treat the disk as uninitialised and
        // offer to write one, which is a dialog appearing on somebody's screen in the
        // middle of a test run.
        Write32(record, 0x1B8, diskSignature);

        // A device too small to hold the alignment gap plus a partition gets a record
        // with no partitions rather than a nonsensical one. Windows shows it as
        // uninitialised, which is the truth about it.
        if (PartitionDeclaredBy(properties) is { } declared)
        {
            WriteEntry(record, 0x1BE, declared.FirstSector, declared.SectorCount);
        }

        // The signature that makes this a partition table at all. Without it Windows
        // reads the sector as data and reports the disk as raw.
        //
        // OFFSET 510, NOT THE END OF THE SECTOR. This said "sectorBytes - 2" until it
        // was measured, and the reasoning behind that was the same mistake twice: the
        // record is one sector long, so the signature looked like it belonged at the
        // end of it. Growing the buffer does not move the fields.
        //
        // Measured on a 4Kn device, arms differing in one field each. The signature at
        // 510 gave PartitionStyle MBR and exactly the partition this record declares,
        // offset 1048576 and size 15728640. The same device with the signature at 4094
        // gave PartitionStyle RAW and no partitions at all. A 512 byte device, where
        // the arithmetic already put it at 510, gave the same correct result, which is
        // what proves the measurement was reading partition tables rather than
        // something else.
        //
        // WHY THIS WENT UNNOTICED, which matters more than the offset itself. An
        // invalid table has TWO different fallbacks and only one of them looks like a
        // failure. On a fixed disk Windows reports PartitionStyle RAW and no
        // partitions, which is loud. On a REMOVABLE one it falls back to treating the
        // whole medium as a single volume, so the device still appears, still gets a
        // drive letter and still accepts files - it simply is not the layout this
        // record declares. Measured before and after: the same removable 4Kn device
        // reported one partition at offset 0 spanning the whole medium and typed
        // FAT16 with the signature misplaced, and offset 1048576, 15728640 bytes and
        // typed IFS with it at 510.
        //
        // So on the devices this product is actually about, a wrong table did not
        // announce itself. It reported a layout nobody had, while the tool went on
        // calling it SinglePrimaryMbr.
        record[510] = 0x55;
        record[511] = 0xAA;

        return record;
    }

    /// <summary>The partition this record declares, or null when it declares none.</summary>
    /// <remarks>
    /// ONE SOURCE FOR THE GEOMETRY. Build writes this partition into the record and the
    /// adoption check compares the same numbers against what the system reports, so both
    /// ask here rather than repeating the arithmetic. Two copies would agree until one of
    /// them was edited, and the one that drifted would be the one nobody was reading.
    ///
    /// The byte form travels alongside the sector form because the record is written in
    /// sectors while the storage stack answers in bytes.
    /// </remarks>
    public static DeclaredPartition? PartitionDeclaredBy(DeviceProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        int sectorBytes = properties.SectorSize!.Value.LogicalBytes();
        long totalSectors = properties.SizeBytes!.Value / sectorBytes;
        long firstSector = AlignmentBytes / sectorBytes;
        long sectorCount = totalSectors - firstSector;

        if (sectorCount <= 0)
        {
            return null;
        }

        return new DeclaredPartition(
            firstSector, sectorCount, firstSector * sectorBytes, sectorCount * sectorBytes);
    }

    /// <summary>Whether the system adopted the layout this record declares.</summary>
    /// <remarks>
    /// 🔴 THREE ANSWERS. True, false, and null for "the system could not be asked". The
    /// third is not a convenience: a failure to read the layout is a statement about this
    /// tool, and reporting it as false would be a statement about the device.
    ///
    /// WHY THE COMPARISON IS ON GEOMETRY RATHER THAN ON THE STYLE. A removable device
    /// whose table Windows will not read is still reported with a partition style of MBR,
    /// and with one partition - starting at offset zero and covering the whole medium.
    /// Measured 2026-09-03, with an arm carrying no boot signature at all reported
    /// identically to one carrying a misplaced signature. The style alone cannot tell
    /// those from a device that came up as asked. The offset and the length can.
    /// </remarks>
    public static bool? LayoutAdopted(DeviceProperties properties, ObservedLayout observed)
    {
        ArgumentNullException.ThrowIfNull(properties);

        if (!observed.Known)
        {
            return null;
        }

        if (PartitionDeclaredBy(properties) is not { } declared)
        {
            // Nothing was declared, so the system agreeing that there is nothing IS the
            // layout being adopted. A partition appearing where none was written is a
            // disagreement like any other.
            return observed.PartitionOffset is null && observed.PartitionSize is null;
        }

        return observed.PartitionOffset == declared.OffsetBytes
            && observed.PartitionSize == declared.SizeBytes;
    }

    /// <summary>Whether a device is big enough to carry a partition at all.</summary>
    public static bool FitsAPartition(DeviceProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);

        int sectorBytes = properties.SectorSize!.Value.LogicalBytes();
        return properties.SizeBytes!.Value / sectorBytes > AlignmentBytes / sectorBytes;
    }

    private static void WriteEntry(byte[] record, int offset, long firstSector, long sectorCount)
    {
        // Not bootable. Nothing here is meant to be booted from, and marking it active
        // would be a claim about the device that is not true.
        record[offset] = 0x00;

        WriteChs(record, offset + 1, firstSector);
        record[offset + 4] = InstallableFileSystem;
        WriteChs(record, offset + 5, firstSector + sectorCount - 1);

        // A partition table entry holds 32 bit sector numbers, so a device beyond that
        // range is clamped rather than silently truncated by the cast. 2 TiB at 512
        // byte sectors, and far more at 4Kn.
        Write32(record, offset + 8, (uint)Math.Min(firstSector, uint.MaxValue));
        Write32(record, offset + 12, (uint)Math.Min(sectorCount, uint.MaxValue));
    }

    /// <summary>
    /// The legacy cylinder-head-sector form of a sector number.
    /// </summary>
    /// <remarks>
    /// Obsolete for addressing and still required to be present. Windows reads the
    /// LBA fields, but a record whose CHS fields are absurd is reported as damaged by
    /// some tools, so they are filled in properly.
    ///
    /// The geometry is the conventional 255 heads by 63 sectors. Beyond what that can
    /// express the accepted marker is the maximum value, which is what every current
    /// tool writes and what Windows expects to see on a large disk.
    /// </remarks>
    private static void WriteChs(byte[] record, int offset, long lba)
    {
        const long HeadsPerCylinder = 255;
        const long SectorsPerTrack = 63;

        long cylinder = lba / (HeadsPerCylinder * SectorsPerTrack);
        long head = lba / SectorsPerTrack % HeadsPerCylinder;
        long sector = (lba % SectorsPerTrack) + 1;

        if (cylinder > 1023)
        {
            record[offset] = 0xFE;
            record[offset + 1] = 0xFF;
            record[offset + 2] = 0xFF;
            return;
        }

        record[offset] = (byte)head;

        // The cylinder is ten bits: its top two ride in the high bits of the byte the
        // sector number shares.
        record[offset + 1] = (byte)(((cylinder >> 2) & 0xC0) | sector);
        record[offset + 2] = (byte)(cylinder & 0xFF);
    }

    private static void Write32(byte[] record, int offset, uint value)
    {
        // Little endian, because that is what the structure is, not what the machine
        // happens to be. Writing this with BitConverter would produce a record that is
        // correct on x64 and wrong the day anything runs elsewhere.
        record[offset] = (byte)(value & 0xFF);
        record[offset + 1] = (byte)((value >> 8) & 0xFF);
        record[offset + 2] = (byte)((value >> 16) & 0xFF);
        record[offset + 3] = (byte)((value >> 24) & 0xFF);
    }
}
