namespace Vpl.Core.Devices;

/// <summary>Every file on the volume and where its content lies, as Windows shows it at one moment - fileMap in the glossary.</summary>
/// <remarks>
/// Names, sizes and places, not content. That is enough to tell which file lost something once it is laid
/// beside <see cref="MediumDivergence"/>, and it spares reading the whole device twice (ADR-75).
///
/// The folder Windows keeps on every volume for itself is left out: no application saves there.
/// </remarks>
/// <param name="Files">The files, in no promised order.</param>
/// <param name="Damaged">Whether a folder could not be read because the file system says it is damaged.</param>
/// <param name="Gaps">Why the map is not whole, or empty when it is. Damage is not one of these.</param>
public sealed record FileMap(
    IReadOnlyList<MappedFile> Files, bool Damaged, IReadOnlyList<MediumCheckReason> Gaps);

/// <summary>One file in the map.</summary>
/// <param name="Path">From the root of the volume, without the leading separator, as the monitor names files too.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Runs">
/// Where its content lies, from its first byte on. Empty for an empty file and for one kept inside the file
/// system's own records. Null when the file system says the file is damaged and will not open it.
/// </param>
/// <param name="Inline">
/// The content of a file kept inside the file system's own records. It has no place of its own to compare,
/// and there are at most a few hundred bytes of it. Null for every other file.
/// </param>
public sealed record MappedFile(string Path, long Size, IReadOnlyList<SectorRun>? Runs, IReadOnlyList<byte>? Inline = null);

/// <summary>Sectors that follow one another on the device.</summary>
/// <param name="First">The first of them, counted from the start of the device, or <see cref="Nowhere"/>.</param>
/// <param name="Count">How many there are.</param>
public readonly record struct SectorRun(long First, long Count)
{
    /// <summary>
    /// The first sector of a stretch of a file that takes up no place: one left empty in a sparse file, or
    /// saved by compression.
    /// </summary>
    public const long Nowhere = -1;
}
