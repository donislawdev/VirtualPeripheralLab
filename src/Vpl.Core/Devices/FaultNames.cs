namespace Vpl.Core.Devices;

/// <summary>
/// Translates the catalogue's public fault names into what this version can inject.
/// </summary>
/// <remarks>
/// 🔴 THE ONE PLACE THE TWO VOCABULARIES MEET. Scenario files carry kebab-case names
/// that are public identifiers and may never be renamed (D20); the executor works on
/// a closed enum. Every other part of the product uses one side or the other and
/// never both, which is what keeps a rename in either from quietly changing meaning.
///
/// 🔴 AN UNKNOWN NAME IS REFUSED RATHER THAN IGNORED, and this is the whole reason
/// the type returns a bool instead of a nullable. A scenario asking for a fault this
/// version cannot inject must not run as though it asked for nothing - that is a run
/// reporting success for work it never did, which inviolable rule 1 forbids outright.
///
/// The set here is DELIBERATELY SMALLER than the catalogue. The catalogue describes
/// what the product is for; this describes what today's executor delivers, and the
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

        kind = FaultKind.None;
        return false;
    }
}
