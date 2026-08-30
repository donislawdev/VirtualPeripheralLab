namespace Vpl.Core.Devices;

/// <summary>
/// The faults this version can actually inject.
/// </summary>
/// <remarks>
/// A CLOSED SET, not a copy of the catalogue. The catalogue names 27 faults and this
/// type names the ones the executor can carry out today - keeping them apart is what
/// lets the tool refuse a fault it cannot deliver instead of appearing to inject it.
///
/// 🔴 THESE ARE NOT THE PUBLIC NAMES. The scenario says "write-error" in kebab-case,
/// which is an identifier that may never be renamed (D20). This enum is the internal
/// shape, and the mapping between them lives in FaultNames - one place, so a rename
/// here cannot silently change what a scenario means.
///
/// WHY AN ENUM RATHER THAN THE NAME ITSELF. The active fault is read once per device
/// operation, which is tens of thousands of times while an application copies a file
/// (architecture section 15b). A string comparison on that path costs more than the
/// check is worth, and the set is closed anyway.
/// </remarks>
public enum FaultKind
{
    /// <summary>No fault is active. The device behaves as an ordinary one.</summary>
    /// <remarks>
    /// Present on purpose rather than modelled as an absent value. The hot path needs
    /// one field it can compare without a null check, and "nothing is wrong with this
    /// device" is a real state rather than missing information.
    /// </remarks>
    None = 0,

    /// <summary>The medium refuses a write. Catalogue name: write-error.</summary>
    WriteError = 1,

    /// <summary>
    /// The medium returns bytes other than the ones stored, and reports no error.
    /// Catalogue name: silent-corruption.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONLY FAULT HERE WHOSE PROOF IS NOT AN ERROR. Every operation succeeds -
    /// the write is accepted, the read completes, nothing is reported. The evidence is
    /// the CONTENT, which is why it needs a verifying read and why that read has to
    /// carry the path it took (ADR-2, architecture 5b).
    ///
    /// Its scope and pattern are decided by ADR-29 rather than by the scenario: the
    /// catalogue gives this fault sectorRange and pattern, and the format has neither
    /// yet. The default is a NAMED, ADDRESS KEYED range, deliberately not the shape the
    /// probe used - that one keyed off request boundaries, which no report can state.
    /// </remarks>
    SilentCorruption = 2,
}
