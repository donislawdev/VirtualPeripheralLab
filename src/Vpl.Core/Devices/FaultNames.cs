namespace Vpl.Core.Devices;

/// <summary>
/// Translates the catalogue's public fault names into what this version can inject.
/// </summary>
/// <remarks>
/// 🔴 THE ONE PLACE THE TWO VOCABULARIES MEET. Scenario files carry kebab-case names
/// that are public identifiers and may never be renamed (D20). The executor works on
/// a closed enum. Every other part of the product uses one side or the other and
/// never both, which is what keeps a rename in either from quietly changing meaning.
///
/// 🔴 AN UNKNOWN NAME IS REFUSED RATHER THAN IGNORED, and this is the whole reason
/// the type returns a bool instead of a nullable. A scenario asking for a fault this
/// version cannot inject must not run as though it asked for nothing - that is a run
/// reporting success for work it never did, which inviolable rule 1 forbids outright.
///
/// The set here is DELIBERATELY SMALLER than the catalogue. The catalogue describes
/// what the product is for. This describes what today's executor delivers, and the
/// gap between them is honest rather than embarrassing. Every entry added here has to
/// be measured on the real mechanism first.
/// </remarks>
public static class FaultNames
{
    /// <summary>The catalogue name of the fault that makes the medium refuse writes.</summary>
    public const string WriteError = "write-error";

    /// <summary>The catalogue name of the fault that returns bytes other than the stored ones.</summary>
    public const string SilentCorruption = "silent-corruption";

    /// <summary>The catalogue name of the fault that makes the medium report itself read only.</summary>
    public const string WriteProtect = "write-protect";

    /// <summary>The catalogue name of the fault that makes the medium answer slowly.</summary>
    /// <remarks>
    /// ⚠️ NOT slow-motion, WHICH IS A DIFFERENT CATALOGUE ENTRY AND IS THE ONE IN THE
    /// MANDATORY SEVEN. Both make a device answer late and they are not interchangeable:
    /// slow-motion takes a factor and exists to make interface states visible to a
    /// person, this one takes a delay and reproduces a worn medium. The signature preset
    /// asks for THIS one, which is a gap between D11 and the preset list that nothing
    /// computes - written down as OBS-51 rather than resolved by picking whichever name
    /// was closer to hand.
    /// </remarks>
    public const string Latency = "latency";

    /// <summary>
    /// The catalogue name of the fault that acknowledges writes into a volatile cache.
    /// </summary>
    /// <remarks>
    /// One of the two faults D11 does not allow to slip out of the first release, and
    /// the fifth name here. Measured on the real mechanism 2026-09-22 across five probe
    /// runs before this line was written - catalogue section 3j.
    /// </remarks>
    public const string UnflushedWriteCache = "unflushed-write-cache";

    /// <summary>The catalogue name of the fault that leaves the volume without free space.</summary>
    /// <remarks>
    /// One of the three D11 faults the first release still lacked, and the sixth name here.
    /// Measured on the real mechanism 2026-12-01 on three file systems before this line was
    /// written - catalogue section 3k, ADR-65.
    /// </remarks>
    public const string NoSpace = "no-space";

    /// <summary>The catalogue name of the fault that takes the device away in the middle of the work.</summary>
    /// <remarks>
    /// The sixth of the seven D11 faults and the seventh name here. Measured on the real mechanism -
    /// catalogue section 3l, ADR-76.
    /// </remarks>
    public const string AbruptDisconnect = "abrupt-disconnect";

    /// <summary>Every fault that can be asked for, the most ordinary ones first.</summary>
    public static IReadOnlyList<string> All { get; } =
        [WriteError, NoSpace, WriteProtect, AbruptDisconnect, UnflushedWriteCache, Latency, SilentCorruption];

    /// <summary>Resolves a catalogue name to a fault this version can carry out.</summary>
    /// <returns><c>true</c> when the name is one this version knows how to inject.</returns>
    public static bool TryResolve(string? catalogueName, out FaultKind kind)
    {
        // Ordinal on purpose. These are identifiers, not prose, and a culture aware
        // comparison here would make the meaning of a scenario depend on the machine
        // reading it - which is exactly what D24 forbids.
        if (string.Equals(catalogueName, WriteError, StringComparison.Ordinal))
        {
            kind = FaultKind.WriteError;
            return true;
        }

        if (string.Equals(catalogueName, SilentCorruption, StringComparison.Ordinal))
        {
            kind = FaultKind.SilentCorruption;
            return true;
        }

        if (string.Equals(catalogueName, WriteProtect, StringComparison.Ordinal))
        {
            kind = FaultKind.WriteProtect;
            return true;
        }

        if (string.Equals(catalogueName, Latency, StringComparison.Ordinal))
        {
            kind = FaultKind.Latency;
            return true;
        }

        if (string.Equals(catalogueName, UnflushedWriteCache, StringComparison.Ordinal))
        {
            kind = FaultKind.UnflushedWriteCache;
            return true;
        }

        if (string.Equals(catalogueName, NoSpace, StringComparison.Ordinal))
        {
            kind = FaultKind.NoSpace;
            return true;
        }

        if (string.Equals(catalogueName, AbruptDisconnect, StringComparison.Ordinal))
        {
            kind = FaultKind.AbruptDisconnect;
            return true;
        }

        kind = FaultKind.None;
        return false;
    }
}
