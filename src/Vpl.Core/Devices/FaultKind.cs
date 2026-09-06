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

    /// <summary>
    /// The medium reports itself write protected and refuses to take bytes.
    /// Catalogue name: write-protect.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ONLY FAULT HERE THAT NEEDS TWO MECHANISMS, and the reason is measured
    /// rather than architectural. Setting the write protect bit in the MODE SENSE
    /// answer makes the medium SAY it is protected - Get-Disk agrees, and a volume
    /// mounted afterwards comes up read only. It refuses nothing on its own: measured
    /// on 2026-09-06, fifteen writes reached the medium in one run and fourteen in
    /// another while that bit was set, including after a UNIT ATTENTION and a forced
    /// rescan. A run arms its fault AFTER the volume is mounted, so the bit alone
    /// would leave a report describing an injection that never bit.
    ///
    /// What bites is the disk's read only attribute, which the executor sets in the
    /// same breath. Measured: writes through the file system and raw writes to the
    /// device both come back ERROR_WRITE_PROTECT 19, and the target's own counter does
    /// not move, so the refusal is real rather than a buffered lie. Catalogue section
    /// 3f carries the table and both negative controls.
    ///
    /// ⚠️ THE ERROR CODE IS NOT THE ONE THE OTHER REFUSING FAULT DELIVERS, and that is
    /// the whole point of having this fault as well as write-error. Sense data sent per
    /// write collapses into ERROR_IO_DEVICE 1117 whatever it says - measured on four
    /// variants. Here the write never reaches the device at all, so the application
    /// sees the code that actually describes what happened to it.
    /// </remarks>
    WriteProtect = 3,
}
