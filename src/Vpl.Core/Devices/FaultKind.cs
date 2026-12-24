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

    /// <summary>
    /// The medium serves every operation correctly and slowly.
    /// Catalogue name: latency.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FIRST FAULT HERE THAT TAKES A PARAMETER, and that is the larger half of
    /// what it costs. The other three are fully described by their name - write-error
    /// has had no parameters since ADR-12, and silent-corruption's range is chosen by
    /// ADR-29 rather than by the scenario. This one is a MAGNITUDE: "slow" without a
    /// number is not an experiment, so the scenario has to be able to say how slow, and
    /// the `with` block stops being something the reader can refuse wholesale.
    ///
    /// LIKE silent-corruption, NOTHING FAILS. Every read and write succeeds, no error
    /// is delivered and no operation is refused. Unlike it, the bytes are correct too -
    /// the only observable is TIME, which is why its proof is a count of operations
    /// delayed rather than anything about content or error codes.
    ///
    /// 🔴 IT IS NOT slow-motion, AND THE CATALOGUE KEEPS THEM APART ON PURPOSE. That one
    /// takes a `factor` and exists to make interface states visible to a human - the
    /// catalogue calls it the only entry that is not looking for a bug. This one
    /// reproduces a real medium: a worn controller retrying internally answers late, and
    /// an application that freezes its window or blows its own timeout is failing at
    /// something a user will meet. They also differ in what they can be measured
    /// against: a factor needs a baseline duration to multiply, and the per operation
    /// cost inside the target is microseconds, so a multiplier there would be invisible.
    ///
    /// MEASURED ON THE TEST MACHINE 2026-09-07, two runs, before any of this was
    /// written. A delay in the target reaches the application essentially one for one:
    /// a 128 KiB write through the file system took 30 ms with no fault and 7066 ms with
    /// one second per operation, over seven delayed operations. The session survived
    /// TWENTY SECONDS per operation - the initiator never re-issued INQUIRY, so it never
    /// gave up and re-established anything. That last measurement is the one that
    /// mattered: an initiator dropping the session would have made this fault an
    /// abrupt-disconnect wearing the wrong name, which is the failure this whole type
    /// exists to prevent.
    ///
    /// ⚠️ THE DELAY MULTIPLIES BY AN OPERATION COUNT NOBODY CAN PREDICT, and this is a
    /// property of the fault rather than of the implementation. Measured: a 128 KiB
    /// write cost seven device operations and a 4 KiB write cost ELEVEN, because a small
    /// file carries more file system metadata per byte. The same delayMs therefore hurts
    /// a small file more than a large one.
    /// </remarks>
    Latency = 4,

    /// <summary>
    /// The medium acknowledges a write, keeps it in a volatile cache, commits it on a
    /// flush request and loses whatever was never flushed when it goes away.
    /// Catalogue name: unflushed-write-cache.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FIRST FAULT HERE THAT HONOURS A REQUEST, and that is the whole of its
    /// design. The probe of 2026-08-17 swallowed SYNCHRONIZE CACHE and proved only that a
    /// target CAN lie about durability. The catalogue's fault exists to expose
    /// applications that finish WITHOUT forcing a flush - so a flush has to work, or the
    /// fault cannot tell a careful application from a careless one, and telling them
    /// apart is the only reason D11 refuses to let this fault slip.
    ///
    /// 🔴 IT NEEDS THE DEVICE TO ADVERTISE A WRITE CACHE, measured 2026-09-22 and the
    /// opposite of what the catalogue's 3d note implied. With the library's default
    /// caching page (WCE clear) Windows sent SYNCHRONIZE CACHE exactly ZERO times in 2412
    /// commands - not on Flush(true) from an application, not on FlushFileBuffers on the
    /// disk handle, not on dismount. It synchronises no cache the device does not claim
    /// to have. With WCE set it sends one per Flush, one on dismount, one on logout, and
    /// never once tried to switch the cache off. DeviceProperties.AdvertisesWriteCache
    /// carries that bit from the moment the device attaches, because Windows reads the
    /// caching page at login and not again.
    ///
    /// LIKE latency, NOTHING FAILS: every write returns success, every flush returns
    /// success, every read returns what the medium holds. The evidence is what the
    /// medium LACKS - bytes acknowledged and never committed - which is why its proof is
    /// a count of unflushed bytes and why a verifying read has to reach the medium rather
    /// than the cache. Measured: with a flush before close a 1 MiB file survived intact
    /// while the file system's OWN post-flush metadata (2560 bytes, written at close) did
    /// not, leaving the volume bitmap inconsistent. That second finding belongs to the
    /// file system, not to the application, and the verdict that will judge this fault
    /// has to know the difference. Catalogue section 3j.
    ///
    /// A flush commits the WHOLE cache, not one file's bytes - measured, one
    /// application's Flush committed 2 107 392 bytes that included another's unflushed
    /// data. Faithful to a real device, and the reason the fault has no per file story.
    /// </remarks>
    UnflushedWriteCache = 5,

    /// <summary>
    /// The volume on the medium is full, apart from the free bytes the scenario asked for.
    /// Catalogue name: no-space.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FIRST FAULT HERE THAT LIVES IN THE FILE SYSTEM RATHER THAN IN THE DEVICE, and
    /// that is a measured choice - ADR-65. A refusal sent from the target collapses into
    /// ERROR_IO_DEVICE 1117 whatever its sense data says (catalogue 3d), so the application
    /// would never be told "disk full" at all. A ballast file that takes the free space does
    /// deliver ERROR_DISK_FULL 112 - on NTFS, exFAT and FAT32 alike, measured 2026-12-01
    /// (catalogue 3k). The target serves every command as an ordinary device while this is
    /// armed.
    ///
    /// ⚠️ ITS ARMING IS A FILE SYSTEM CALL, AND A FILE SYSTEM CALL WRITES TO THIS DEVICE. The
    /// library serves the device's commands on one thread, so making that call on the path
    /// that crossed the threshold would wait on itself. It is deferred like write-protect's
    /// attribute (ADR-49), and nothing may follow it in a schedule (ADR-58, ADR-65 point 4).
    ///
    /// Like write-protect it is proven by a STATE: the free space read back once the ballast
    /// stands, which the report carries as faultFreeBytes.
    /// </remarks>
    NoSpace = 6,

    /// <summary>
    /// The device is gone, the way a stick is gone when it is pulled out without being ejected.
    /// Catalogue name: abrupt-disconnect.
    /// </summary>
    /// <remarks>
    /// 🔴 THE FIRST FAULT AFTER WHICH THERE IS NO DEVICE, so nothing can follow it and nothing can be
    /// read back from it. What it leaves behind is a state, like write-protect: the system, asked by
    /// serial number, no longer shows this run's disk.
    ///
    /// It has two halves, and they come in the opposite order to write-protect's (ADR-76). The device
    /// stops being there on the very write that crossed the threshold, which is one field set on the
    /// path that serves commands, so not a byte past the threshold is taken however fast the machine
    /// is. Making Windows look again is a system call and is deferred.
    ///
    /// NOT <see cref="SurpriseRemoval"/>, which shares the mechanism (ADR-68): that one is how a
    /// release ends when Windows keeps refusing, after the application has finished.
    /// </remarks>
    AbruptDisconnect = 7,
}
