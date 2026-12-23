namespace Vpl.Core.Devices;

/// <summary>Where a device does not hold the last bytes it was given - mediumDivergence in the glossary.</summary>
/// <remarks>
/// This is where data-integrity gets the content it expects. A device under a fault holds in its hands
/// exactly the bytes it does not keep: a write it refuses arrives with its data, and a write cache that
/// is lost still has them. So nothing else has to be remembered, and no copy of the user's data is kept:
/// only the place, compared with the medium at that moment (ADR-62).
///
/// 🔴 A PLACE IS NOT DAMAGE YET. A sector may belong to no file, or differ only past the end of the file
/// that owns it, or hold the file system's own records. Which file lost what is asked separately.
///
/// ⚠️ IT DOES NOT SEE silent-corruption. That fault changes what a read returns, never what the medium
/// holds (OBS-105).
/// </remarks>
/// <param name="BytesPerSector">The size of a sector, which every index here counts in.</param>
/// <param name="Sectors">The sectors that differ, in ascending order. A sector past the real end of the device is named like any other.</param>
/// <param name="Complete">
/// <c>false</c> when there were more places than could be remembered. Then a sector missing from the list
/// proves nothing.
/// </param>
public sealed record MediumDivergence(int BytesPerSector, IReadOnlyList<DivergentSector> Sectors, bool Complete);

/// <summary>One sector whose last bytes the device does not hold.</summary>
/// <param name="Index">Which sector of the device, counted from zero.</param>
/// <param name="FirstDifference">The first byte within the sector that differs, counted from zero.</param>
public readonly record struct DivergentSector(long Index, int FirstDifference);
