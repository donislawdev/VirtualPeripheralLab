namespace Vpl.Adapters.Iscsi;

/// <summary>
/// What the operating system reports for an attached device, or that it could not be asked.
/// </summary>
/// <remarks>
/// THE MEASURED COUNTERPART OF partitionLayout, which is the plan. Two types on purpose:
/// the plan is derived from the device model and always exists, while this is an answer
/// from outside that can disagree with the plan or fail to arrive at all.
///
/// WHY THIS EXISTS. Until 2026-09-03 the boot signature was written at the end of sector
/// zero, which is offset 510 on a 512 byte device and 4094 on a 4Kn one. Windows reads
/// 510. No 4Kn device carried the layout this tool wrote, and no report said so: creation
/// succeeded, the zeroing landed, a drive letter was assigned and the exit code was zero.
/// An invalid table has two fallbacks and only one of them is loud. A fixed disk shows as
/// raw. A removable one is handed back as a single volume covering the whole medium, so
/// the device appears, takes a letter and accepts files. Removable is what this product
/// is about, so the silent fallback was the one that mattered.
///
/// THREE ANSWERS, NOT TWO. Adopted, not adopted, and could not be read. The third is
/// separate because "I did not find it" and "it is not there" are different statements,
/// and collapsing them would turn a failure to ask into an accusation about the device.
/// </remarks>
public readonly record struct ObservedLayout(
    bool Known,
    string? Style,
    long? PartitionOffset,
    long? PartitionSize)
{
    /// <summary>The system could not be asked, so nothing is claimed either way.</summary>
    public static ObservedLayout Unknown => new(false, null, null, null);

    /// <summary>What the system answered. A null offset means it reported no partition.</summary>
    public static ObservedLayout Read(string? style, long? partitionOffset, long? partitionSize) =>
        new(true, style, partitionOffset, partitionSize);
}

/// <summary>Offset and length of the partition a master boot record declares.</summary>
/// <remarks>
/// Carries the sector form as well as the byte form because the record is written in
/// sectors and compared against the system in bytes. Deriving one from the other twice
/// is how the two would eventually disagree.
/// </remarks>
public readonly record struct DeclaredPartition(
    long FirstSector,
    long SectorCount,
    long OffsetBytes,
    long SizeBytes);
