namespace Vpl.Core.Devices;

/// <summary>
/// Everything a virtual device is from the moment it is created, held in one place.
/// </summary>
/// <remarks>
/// This record is the single source of truth for device identity. The adapter
/// derives its protocol answers from here and never the other way round, and never
/// in parallel - a second place holding the same fact drifts from the first one
/// within weeks.
///
/// A trap worth naming before someone falls into it: removability LOOKS like an
/// adapter concern, because on the wire it is one bit in one protocol answer. It is
/// not. It is a property of the device, written in the scenario, and it has to be
/// judgeable WITHOUT starting anything - otherwise the plan preview cannot show it,
/// and the user discovers it from the result instead.
///
/// These are device properties, not faults. The difference is the line the whole
/// fault catalogue stands on: a property exists from the beginning, a fault happens
/// in time and has a trigger. The same observable situation can be either one, and
/// for the application under test they are not the same thing.
/// </remarks>
public sealed record DeviceProperties
{
    // Every property is optional, and that is a deliberate reading of a contract that
    // does not say otherwise. The format document lists the device fields WITHOUT a
    // mandatory column - the column exists for scenario metadata and not here - so
    // nothing in the contract makes any of them required. Treating them as optional is
    // the safe direction: widening a contract later is safe, narrowing it is breaking.
    //
    // The consequence is that a property can be ABSENT, and absent is not the same as
    // false or as zero. A preview that printed a default here would be inventing a
    // contract nobody wrote, and would do it in the one place the user trusts to tell
    // them what the device will be.

    /// <summary>Real capacity, when the scenario states one.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>
    /// Sector size as the scenario spells it: one of a closed vocabulary rather than
    /// a plain number. Absent when the scenario does not say.
    /// </summary>
    public SectorSizeKind? SectorSize { get; init; }

    /// <summary>File system the device is created with, when the scenario states one.</summary>
    public string? FileSystem { get; init; }

    /// <summary>Removable medium rather than a fixed disk, when the scenario states it.</summary>
    public bool? Removable { get; init; }

    /// <summary>Volume label, when the scenario asks for one.</summary>
    public string? VolumeLabel { get; init; }

    /// <summary>
    /// The drive letter the scenario asked for, or null when it did not mention one.
    /// </summary>
    /// <remarks>
    /// 🔴 NULLABLE ON TOP OF A TYPE THAT ALREADY HAS A "NONE", and the two are not the
    /// same thing to a reader. Null means the scenario said nothing and the preview
    /// prints null, exactly as it does for every other unstated property. None means the
    /// author wrote "none" on purpose. Both end in a device with no letter - what differs
    /// is what the report can honestly say the scenario asked for.
    /// </remarks>
    public RequestedDriveLetter? DriveLetter { get; init; }

    /// <summary>Whether this device is meant to end up with a drive letter.</summary>
    /// <remarks>
    /// Absence of the field means none, which is why this reads through a null. The
    /// decision and its price are recorded at RequestedDriveLetter.
    /// </remarks>
    public bool WantsADriveLetter => DriveLetter?.WantsOne == true;

    /// <summary>The empty folder the device is mounted in besides any letter, or null - ADR-64.</summary>
    /// <remarks>
    /// 🔴 NEVER READ FROM THE SCENARIO. The device section refuses a field of this name and sends
    /// the reader to the launch profile, and the run copies the profile's folder in here just
    /// before the device is created - so the one place a device's presentation in the system is
    /// described stays one place, while the folder itself stays a local choice (D18 reasoning).
    /// </remarks>
    public string? MountPath { get; init; }

    /// <summary>
    /// Capacity the device REPORTS, when the scenario asks for one different from the
    /// real capacity. Absent means the device reports what it has.
    /// </summary>
    public long? DeclaredSizeBytes { get; init; }

    // Identity. The scenario contract carries no fields for these yet, so they are
    // the tool's own and live here rather than being invented inside the adapter.
    public string Vendor { get; init; } = "VPL";
    public string Product { get; init; } = "VirtualDevice";
    public string Revision { get; init; } = "0001";
    public string? Serial { get; init; }

    /// <summary>
    /// A copy of <see cref="Removable"/>, kept under a name whose meaning was refuted.
    /// </summary>
    /// <remarks>
    /// 🔴 THE NAME SAYS SOMETHING THAT IS NOT TRUE, and the value does not depend on it.
    /// It was written as "the operating system keeps write caching off for a removable
    /// device", and the comment here once called that measured. It was not, and when it
    /// was measured on 2026-09-23 it came out false in both halves - OBS-66. Our
    /// removable device is not in the quick removal policy at all, and with the policy
    /// forced on, unflushed-write-cache behaved identically to the byte: no MODE SELECT
    /// in 21138 commands and every flush delivered one to one. What decides that fault
    /// is the bit the device advertises - AdvertisesWriteCache below.
    ///
    /// ⚠️ KEPT, NOT REMOVED, because writeCachingDisabled is a public key of the plan
    /// and inviolable rule 3 forbids a key vanishing without a schema version to say so.
    /// The preview output has no schema version yet, so the key and this property go
    /// when it gets its first one. Until then the value stays exactly what it was - a
    /// value quietly changed under a kept name would be the worse break.
    ///
    /// Absent when the scenario does not say whether the device is removable, for the
    /// same reason Removable is - ADR-16.
    /// </remarks>
    public bool? WriteCachingDisabled => Removable;

    /// <summary>
    /// Whether the device tells the system it has a write cache - the WCE bit of the
    /// caching mode page.
    /// </summary>
    /// <remarks>
    /// 🔴 DERIVED FROM THE TIMELINE, NOT FROM THE DEVICE BLOCK, and set from the moment
    /// the device attaches. Windows reads the caching page once, at login, and never
    /// again - so a bit switched on when the fault is armed is a bit nobody read.
    /// True exactly when some carriable timeline step asks for unflushed-write-cache:
    /// that fault is proven by a flush request that commits a withheld write, and
    /// measured 2026-09-22 the request never comes to a device that claims no cache -
    /// zero SYNCHRONIZE CACHE in 2412 commands, Flush(true) included. With the bit set
    /// Windows sends one per Flush and never tries to switch the cache off.
    ///
    /// ⚠️ NOT THE SAME THING AS WriteCachingDisabled ABOVE, though the two sit a line
    /// apart. That one was meant to describe the policy Windows applies to removable
    /// media, and its meaning was measured false. This one describes what the device
    /// says about itself, and the measurement says the policy changed nothing observable
    /// at the device (no MODE SELECT, flushes sent) while this bit changed everything.
    /// The plan sentence that stood beside the older property was removed from both
    /// surfaces on 2026-10-13 - OBS-66.
    ///
    /// False for every scenario that does not ask for that fault, so the four faults
    /// measured before this bit existed keep the traffic they were measured under.
    /// </remarks>
    public bool AdvertisesWriteCache { get; init; }

    /// <summary>How the device is divided, before anything is formatted on it.</summary>
    /// <remarks>
    /// DERIVED, never read from the scenario, and that is ADR-25 rather than an
    /// omission. The format carries no field for a partition table, and v1 offers one
    /// layout, so a field here would be a choice with a single value - ceremony rather
    /// than a decision. It becomes a property of each device the day a second scheme is
    /// measured, and widening a contract then is safe where narrowing it now would not be.
    ///
    /// A property rather than a constant inside the adapter, because the plan preview
    /// has to be able to show it. The user should learn how their device will be laid
    /// out BEFORE it exists, not from what Windows reports afterwards.
    /// </remarks>
    public static PartitionLayout PartitionLayout => PartitionLayout.SinglePrimaryMbr;

    /// <summary>Whether creating this device will put a file system on it.</summary>
    /// <remarks>
    /// RAW is in the format's closed vocabulary and means an unformatted device, so
    /// it counts as no file system just as silence does - ADR-27. The distinction
    /// matters beyond the format step: a device that will be mounted cannot also be
    /// written to raw afterwards.
    /// </remarks>
    public bool WillCarryAFileSystem =>
        FileSystem is not null && !FileSystem.Equals("RAW", StringComparison.Ordinal);

    /// <summary>Whether a program that saves files will find this device - see <see cref="Devices.VolumeReach"/>.</summary>
    /// <remarks>
    /// The folder counts only once the run has copied it in from the launch profile, so a screen
    /// asking before that passes the folder it knows of itself.
    /// </remarks>
    public VolumeReach VolumeReach
    {
        get
        {
            if (!WillCarryAFileSystem)
            {
                return VolumeReach.NoVolume;
            }

            return WantsADriveLetter || !string.IsNullOrWhiteSpace(MountPath) ? VolumeReach.ByPath : VolumeReach.NoPath;
        }
    }

    /// <summary>Capacity the device reports, which is the real one unless the scenario says otherwise.</summary>
    public long? ReportedSizeBytes => DeclaredSizeBytes ?? SizeBytes;

    /// <summary>True when the device lies about its capacity.</summary>
    public bool ReportsFalseCapacity => DeclaredSizeBytes is not null && DeclaredSizeBytes != SizeBytes;

    /// <summary>Names every property the scenario left unsaid, so the preview can list them.</summary>
    public IReadOnlyList<string> UnspecifiedProperties
    {
        get
        {
            var missing = new List<string>();
            if (SizeBytes is null) missing.Add("sizeBytes");
            if (SectorSize is null) missing.Add("sectorSize");
            if (FileSystem is null) missing.Add("fileSystem");
            if (Removable is null) missing.Add("removable");
            return missing;
        }
    }

    /// <summary>
    /// Properties this record leaves unsaid that a device cannot be BUILT without.
    /// </summary>
    /// <remarks>
    /// READING the contract stays permissive and ACTING on it needs more, and holding
    /// those two apart is the whole point of this being separate from the list above.
    /// The format states no mandatory column, so absence is legal and a preview prints
    /// it as null - that does not change here. What changes is that a wire has no way
    /// to carry "unknown": the removable bit is one bit, capacity is one number, and a
    /// device has to be one thing or the other the moment it exists.
    ///
    /// So creation refuses and NAMES what it needs rather than choosing for the user.
    /// A default picked here would be this tool writing a contract nobody agreed to,
    /// in the one place where the wrong guess produces a device that looks right - a
    /// fixed disk when the whole product is about removable media, or a sector size
    /// that misaligns every write.
    ///
    /// The file system is deliberately NOT in this list, and the reason CHANGED on
    /// 2026-08-23 while the answer stayed the same. It used to be that nothing created
    /// one. Now creation does, and its absence still blocks nothing because ADR-27
    /// settled that a scenario saying nothing about a file system gets an unformatted
    /// device - which is a legal device rather than an incomplete request.
    ///
    /// The drive letter is absent from this list for the same reason: saying nothing
    /// means no letter, and a device with no letter is a device.
    /// </remarks>
    public IReadOnlyList<string> MissingForCreation
    {
        get
        {
            var required = new List<string>();
            if (SizeBytes is null) required.Add("sizeBytes");
            if (SectorSize is null) required.Add("sectorSize");
            if (Removable is null) required.Add("removable");
            return required;
        }
    }
}

/// <summary>
/// How a device is divided before anything is formatted on it.
/// </summary>
/// <remarks>
/// ONE VALUE TODAY, AND AN ENUM ANYWAY. A boolean or a bare constant would say the
/// same thing now and force a rewrite of every reader the moment GPT is measured.
/// The single value is the whole of ADR-25 in the type system: v1 lays out one
/// primary MBR partition spanning the device, derived rather than chosen.
///
/// What is deliberately NOT here: GPT, several partitions, a hidden partition and
/// unallocated space. All four are in product-spec 8.1 and none is delivered, which
/// is written down rather than left as an empty enum to be discovered later.
/// </remarks>
public enum PartitionLayout
{
    /// <summary>One primary MBR partition spanning the whole device.</summary>
    SinglePrimaryMbr,
}

/// <summary>
/// The closed vocabulary the scenario uses for sector size.
/// </summary>
/// <remarks>
/// Not an integer, because two of the three values are not numbers. The contract
/// lists 512, 512e and 4Kn and does not spell out what the last two mean, so the
/// logical and physical sizes below carry the industry meaning: 512e reports 512
/// byte logical sectors over 4096 byte physical ones, 4Kn reports 4096 for both.
/// Stated here rather than assumed silently, because a wrong reading here produces
/// a device that looks right and misaligns every write.
/// </remarks>
public enum SectorSizeKind
{
    /// <summary>512 byte logical and physical sectors.</summary>
    Native512,

    /// <summary>512 byte logical sectors emulated over 4096 byte physical ones.</summary>
    Emulated512,

    /// <summary>4096 byte logical and physical sectors.</summary>
    Native4K,
}

/// <summary>Turns the sector size vocabulary into the two numbers a device needs.</summary>
public static class SectorSizes
{
    /// <summary>The value a scenario writes, exactly as the contract spells it.</summary>
    public static string ToScenarioValue(this SectorSizeKind kind) => kind switch
    {
        SectorSizeKind.Native512 => "512",
        SectorSizeKind.Emulated512 => "512e",
        SectorSizeKind.Native4K => "4Kn",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Sector size the operating system addresses the device with.</summary>
    public static int LogicalBytes(this SectorSizeKind kind) => kind switch
    {
        SectorSizeKind.Native512 => 512,
        SectorSizeKind.Emulated512 => 512,
        SectorSizeKind.Native4K => 4096,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Sector size the medium really uses underneath.</summary>
    public static int PhysicalBytes(this SectorSizeKind kind) => kind switch
    {
        SectorSizeKind.Native512 => 512,
        SectorSizeKind.Emulated512 => 4096,
        SectorSizeKind.Native4K => 4096,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Reads the vocabulary value, returning null for anything outside it.</summary>
    public static SectorSizeKind? TryParse(string? value) => value switch
    {
        "512" => SectorSizeKind.Native512,
        "512e" => SectorSizeKind.Emulated512,
        "4Kn" => SectorSizeKind.Native4K,
        _ => null,
    };
}
