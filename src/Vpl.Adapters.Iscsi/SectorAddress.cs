namespace Vpl.Adapters.Iscsi;

/// <summary>Where on the medium a sector begins.</summary>
internal static class SectorAddress
{
    /// <summary>
    /// The byte a sector starts at, or the length of the medium for any sector past its end.
    /// </summary>
    /// <remarks>
    /// 🔴 THE NUMBER CAME OFF A SOCKET, and multiplying it is where it went wrong. Sector two to
    /// the power of 55 times 512 bytes is exactly zero in 64 bits, so a write there landed on the
    /// first sector of the device and was answered as good - measured 2026-12-22, found by the
    /// fuzzing tests. A check for a negative result catches only the half of the addresses that
    /// wrap past the sign. Compared before it is multiplied, no address wraps at all.
    /// </remarks>
    /// <param name="sector">Zero or more.</param>
    /// <param name="bytesPerSector">Above zero.</param>
    /// <param name="mediumLength">How many bytes there are.</param>
    public static long OffsetOf(long sector, int bytesPerSector, long mediumLength) =>
        sector > mediumLength / bytesPerSector ? mediumLength : Math.Min(sector * bytesPerSector, mediumLength);
}
