using DiskAccessLibrary;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The bytes behind a virtual device, held in memory for the lifetime of one run.
/// </summary>
/// <remarks>
/// In memory rather than a file, and the reason is the guard rather than speed. A
/// backing FILE is a path, and a path can be pointed somewhere it should not be -
/// which is a whole class of ways to touch the user's storage that simply does not
/// exist when the bytes live in an array. Inviolable rule 17 is easier to keep than
/// to enforce here.
///
/// The cost is named rather than discovered: a device is limited by available
/// memory, so this slice is for the sizes a fault scenario actually uses. A file
/// backed store arrives when a scenario needs a device bigger than the machine, and
/// it arrives with the path handling that decision requires.
///
/// REPORTED capacity is deliberately not this type's business. It answers for the
/// bytes it holds, and the lie about how many there are lives in the READ CAPACITY
/// answer. Keeping them apart is what makes the silent data loss a FAULT rather than
/// a bug: writes past the real end are accepted and dropped, exactly as measured.
/// </remarks>
internal sealed class VirtualDisk : Disk
{
    private readonly byte[] _bytes;
    private readonly int _bytesPerSector;

    public VirtualDisk(long sizeBytes, int bytesPerSector)
    {
        _bytesPerSector = bytesPerSector;
        _bytes = new byte[sizeBytes];
    }

    public override int BytesPerSector => _bytesPerSector;

    public override long Size => _bytes.Length;

    /// <summary>Highest sector this disk has been written to, or -1 when untouched.</summary>
    /// <remarks>
    /// Not a statistic. It is the only way to tell "the initialising write reached the
    /// device" apart from "the call returned without complaining", and the difference
    /// between those two is what a whole probe run was spent discovering.
    /// </remarks>
    public long HighestSectorWritten { get; private set; } = -1;

    public override byte[] ReadSectors(long sectorIndex, int sectorCount)
    {
        var buffer = new byte[sectorCount * BytesPerSector];
        long offset = sectorIndex * BytesPerSector;

        // Past the real end reads as zeroes rather than throwing. A device that
        // reports more capacity than it has must answer for the sectors it claims.
        if (offset >= _bytes.Length)
        {
            return buffer;
        }

        int available = (int)Math.Min(buffer.Length, _bytes.Length - offset);
        Array.Copy(_bytes, offset, buffer, 0, available);
        return buffer;
    }

    public override void WriteSectors(long sectorIndex, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        long offset = sectorIndex * BytesPerSector;

        // Silently dropped past the real end, and silent is correct here. This is the
        // measured behaviour of a device that lies about its capacity: the application
        // is told the write succeeded and the bytes are gone.
        if (offset >= _bytes.Length)
        {
            return;
        }

        int writable = (int)Math.Min(data.Length, _bytes.Length - offset);
        Array.Copy(data, 0, _bytes, offset, writable);

        long lastSector = sectorIndex + ((writable - 1) / BytesPerSector);
        if (lastSector > HighestSectorWritten)
        {
            HighestSectorWritten = lastSector;
        }
    }
}
