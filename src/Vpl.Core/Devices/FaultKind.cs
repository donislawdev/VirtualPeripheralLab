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
}
