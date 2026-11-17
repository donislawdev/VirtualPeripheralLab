namespace Vpl.Adapters.Iscsi;

/// <summary>Offset and length of the partition a master boot record declares.</summary>
/// <remarks>
/// Carries the sector form as well as the byte form because the record is written in
/// sectors and compared against the system in bytes. Deriving one from the other twice
/// is how the two would eventually disagree.
///
/// Its measured counterpart, ObservedLayout, moved to the core in A4a. This one stays: only
/// the code that writes the record reads it.
/// </remarks>
public readonly record struct DeclaredPartition(
    long FirstSector,
    long SectorCount,
    long OffsetBytes,
    long SizeBytes);
