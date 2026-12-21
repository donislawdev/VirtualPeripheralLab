using System.Globalization;
using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>
/// Reads the device block of a scenario into the one record that holds device
/// identity.
/// </summary>
/// <remarks>
/// Works on an already parsed document and knows nothing about YAML, for the same
/// reason the shape guard does: the parser belongs to an adapter, and a core that
/// reaches for it stops being testable without files.
///
/// Unknown fields are IGNORED rather than refused. That is the forward compatibility
/// half of the format contract, and it pulls in the opposite direction from the shape
/// guard, which refuses a named list. Both are contract, and the guard runs first.
/// </remarks>
public static class DeviceSection
{
    /// <summary>The section this lives in.</summary>
    internal const string Field = "device";

    private const string SizeBytesField = "sizeBytes";
    private const string DeclaredSizeBytesField = "declaredSizeBytes";
    private const string SectorSizeField = "sectorSize";
    private const string FileSystemField = "fileSystem";
    private const string RemovableField = "removable";
    private const string VolumeLabelField = "volumeLabel";
    private const string DriveLetterField = "driveLetter";
    private const string MountPathField = "mountPath";

    /// <summary>The closed vocabulary from the format contract.</summary>
    private static readonly string[] KnownFileSystems =
        ["FAT12", "FAT16", "FAT32", "exFAT", "NTFS", "RAW"];

    /// <summary>Every field this reader reads. Each of them is one single value.</summary>
    /// <remarks>
    /// ⚠️ A FIELD READ BELOW AND LEFT OUT OF THIS LIST IS READ AS ABSENT AGAIN when somebody
    /// writes it as a list, which is the defect ADR-60 closed - and nothing turns red on its
    /// own when that happens. A new field goes into this list in the same edit that reads it.
    /// </remarks>
    private static readonly string[] SingleValueFields =
    [
        SizeBytesField, DeclaredSizeBytesField, SectorSizeField, FileSystemField,
        RemovableField, VolumeLabelField, DriveLetterField, MountPathField,
    ];

    public static DeviceReadResult Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap root)
        {
            return DeviceReadResult.Missing();
        }

        // A device that is there and is not a block never reaches this line from a file:
        // the loader refuses it first (ScenarioSections, ADR-60). Handed a document some
        // other way, it is as absent as one that is not there - neither carries a field.
        DocumentNode? section = Find(root, Field);
        if (section is not DocumentMap device)
        {
            return DeviceReadResult.Missing();
        }

        // 🔴 ADR-60. A field this reader reads, written as a list or a block, came back from
        // Scalar as null - the very value an ABSENT field gives - so `fileSystem: [NTFS]`
        // made a RAW device and said nothing. Asked before any value is judged, and in
        // document order, so the person is sent to the first such line the way the shape
        // guard sends them to the first forbidden one.
        if (FirstFieldThatIsNotASingleValue(device) is { } wrongKind)
        {
            return DeviceReadResult.WrongNodeKind(wrongKind);
        }

        // Absent is absent. Only a value that IS there and cannot be understood is a
        // refusal - a missing field is the contract's silence, not the user's mistake.
        long? sizeBytes = null;
        string? sizeText = Scalar(device, SizeBytesField);
        if (sizeText is not null)
        {
            if (!long.TryParse(sizeText, CultureInfo.InvariantCulture, out long parsed) || parsed <= 0)
            {
                return DeviceReadResult.Rejected(SizeBytesField, sizeText);
            }

            sizeBytes = parsed;
        }

        long? declared = null;
        string? declaredText = Scalar(device, DeclaredSizeBytesField);
        if (declaredText is not null)
        {
            if (!long.TryParse(declaredText, CultureInfo.InvariantCulture, out long parsed) || parsed <= 0)
            {
                return DeviceReadResult.Rejected(DeclaredSizeBytesField, declaredText);
            }

            declared = parsed;
        }

        SectorSizeKind? sector = null;
        string? sectorText = Scalar(device, SectorSizeField);
        if (sectorText is not null)
        {
            sector = SectorSizes.TryParse(sectorText);
            if (sector is null)
            {
                return DeviceReadResult.Rejected(SectorSizeField, sectorText);
            }
        }

        string? fileSystem = Scalar(device, FileSystemField);
        if (fileSystem is not null && !KnownFileSystems.Contains(fileSystem, StringComparer.Ordinal))
        {
            return DeviceReadResult.Rejected(FileSystemField, fileSystem);
        }

        bool? removable = null;
        string? removableText = Scalar(device, RemovableField);
        if (removableText is not null)
        {
            if (!TryReadBoolean(removableText, out bool parsed))
            {
                return DeviceReadResult.Rejected(RemovableField, removableText);
            }

            removable = parsed;
        }

        RequestedDriveLetter? driveLetter = null;
        string? driveLetterText = Scalar(device, DriveLetterField);
        if (driveLetterText is not null)
        {
            driveLetter = RequestedDriveLetter.TryParse(driveLetterText);
            if (driveLetter is null)
            {
                return DeviceReadResult.Rejected(DriveLetterField, driveLetterText);
            }
        }

        // 🔴 REFUSED RATHER THAN IGNORED, and it is the sibling of the field above in the
        // format: a mount path is what you ask for INSTEAD of a letter. This version
        // delivers the letter and not the folder, so a scenario asking for a folder has
        // to be told - given a letter instead, or given nothing, it would be answered
        // with a device that is not the one it described.
        string? mountPath = Scalar(device, MountPathField);
        if (mountPath is not null)
        {
            return DeviceReadResult.NotDeliveredYet(
                MountPathField, mountPath, DeviceRefusalKeys.MountPathNotDelivered);
        }

        // 🔴 ADR-35. Checked AFTER parsing rather than during it, because a number that
        // parses is a different complaint from a number that is too big, and the reader
        // deserves to be told which. Measured: without this, long.MaxValue passed through
        // the preview with exit code 0 and was printed as the plan for a device that could
        // never exist.
        if (sizeBytes is { } requested && requested > DeviceLimits.LargestBackableDeviceBytes)
        {
            return DeviceReadResult.OutOfRange(
                SizeBytesField, sizeText, DeviceRefusalKeys.SizeBeyondWhatCanBeBacked);
        }

        // 🔴 ADR-36 and ADR-37. THE ONLY RULE HERE THAT SPANS TWO FIELDS, which is why it
        // sits at the end instead of beside either of them. A size that is not a whole
        // number of sectors is silently truncated by the division that turns bytes into
        // blocks, so a scenario asking for 1000 bytes at 512 gets a device of 512 and a
        // plan that still says 1000.
        //
        // Skipped entirely when no sector size was given. Such a scenario cannot create a
        // device at all - the sector size is on the list of fields creation requires - and
        // that absence is already reported on its own. Refusing here as well would answer
        // one missing field with a complaint about another.
        //
        // The LOGICAL size is the one compared against. On a 512e device the addressable
        // unit is 512 over a 4096 byte medium, so a size that is a multiple of 512 and not
        // of 4096 is correct and must stay allowed.
        if (sector is { } kind)
        {
            int logical = kind.LogicalBytes();

            if (sizeBytes is { } bytes && bytes % logical != 0)
            {
                return DeviceReadResult.OutOfRange(
                    SizeBytesField, sizeText, DeviceRefusalKeys.SizeIsNotWholeSectors);
            }

            // ADR-37 asks for a lie of at least one sector as well. There is no separate
            // check for it and there must not be one: a POSITIVE whole multiple of the
            // sector size is already at least one sector, so the test would be unreachable
            // and would read like a guard that guards nothing.
            if (declared is { } lie && lie % logical != 0)
            {
                return DeviceReadResult.OutOfRange(
                    DeclaredSizeBytesField, declaredText, DeviceRefusalKeys.SizeIsNotWholeSectors);
            }
        }

        return DeviceReadResult.Accepted(new DeviceProperties
        {
            SizeBytes = sizeBytes,
            DeclaredSizeBytes = declared,
            SectorSize = sector,
            FileSystem = fileSystem,
            Removable = removable,
            VolumeLabel = Scalar(device, VolumeLabelField),
            DriveLetter = driveLetter,

            // 🔴 THE ONE PROPERTY OF THE DEVICE THAT COMES FROM OUTSIDE ITS OWN BLOCK, and
            // it is read here rather than at the call sites so that every surface shows
            // the same plan. The preview, the run, the create command and the window all
            // start from this record; a bit derived at three of the four would be a plan
            // that differed by which command printed it, which is the parity defect this
            // project keeps a guard against. The reason it is a property of the device at
            // all is in the record: the system asks for it at login, before any schedule.
            AdvertisesWriteCache = Timeline.AsksForAWriteBackCache(Timeline.Read(document)),
        });
    }

    /// <summary>The two facts about the device a timeline step can depend on.</summary>
    /// <remarks>
    /// 🔴 READ WITHOUT JUDGING, AND THAT IS WHY IT IS NOT Read. The timeline is read by
    /// Read itself (for the write cache bit above), so calling Read from there would go round
    /// in a circle. And it does not need a verdict on the block: a file system or a size this
    /// reader refuses is refused by Read in its own words, on every path that creates a
    /// device. What the timeline needs is only whether a no-space step has a volume to fill
    /// and how large it may ask that volume to stay empty (ADR-65 point 6).
    ///
    /// A value that does not parse reads as unknown here, which asks nothing of the step -
    /// the device block's own refusal already names the line.
    /// </remarks>
    internal static DeviceFactsForTimeline FactsForTimeline(DocumentNode document)
    {
        if (document is not DocumentMap root || Find(root, Field) is not DocumentMap device)
        {
            return new DeviceFactsForTimeline(CarriesAFileSystem: false, SizeBytes: null);
        }

        string? fileSystem = Scalar(device, FileSystemField);
        long? size = long.TryParse(
            Scalar(device, SizeBytesField),
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out long parsed) && parsed > 0 ? parsed : null;

        // The same test DeviceProperties.WillCarryAFileSystem makes, asked of the text rather
        // than of a record this method deliberately does not build.
        return new DeviceFactsForTimeline(
            CarriesAFileSystem: new DeviceProperties { FileSystem = fileSystem }.WillCarryAFileSystem,
            SizeBytes: size);
    }

    /// <summary>
    /// Only the two spellings the format allows. Deliberately not a permissive parser:
    /// accepting yes, on or 1 here would quietly widen a public contract.
    /// </summary>
    private static bool TryReadBoolean(string? text, out bool value)
    {
        switch (text)
        {
            case "true":
                value = true;
                return true;
            case "false":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static DocumentNode? Find(DocumentMap map, string name)
    {
        foreach (DocumentField field in map.Fields)
        {
            if (string.Equals(field.Name, name, StringComparison.Ordinal))
            {
                return field.Value;
            }
        }

        return null;
    }

    private static string? Scalar(DocumentMap map, string name) =>
        Find(map, name) is DocumentScalar scalar ? scalar.Value : null;

    /// <summary>The first field this reader reads that holds a list or a block.</summary>
    /// <remarks>
    /// Unknown fields are not asked about at all, whatever they hold. Format section 3b
    /// ignores them so that a file written for a later version still reads here, and a
    /// later version may well give a new field a list.
    /// </remarks>
    private static string? FirstFieldThatIsNotASingleValue(DocumentMap device)
    {
        foreach (DocumentField field in device.Fields)
        {
            if (field.Value is not DocumentScalar
                && SingleValueFields.Contains(field.Name, StringComparer.Ordinal))
            {
                return field.Name;
            }
        }

        return null;
    }
}

/// <summary>What the device block says that a timeline step can depend on.</summary>
/// <param name="CarriesAFileSystem">Whether the device will be formatted with a file system.</param>
/// <param name="SizeBytes">The device's real size, or null when the block does not give one that parses.</param>
internal readonly record struct DeviceFactsForTimeline(bool CarriesAFileSystem, long? SizeBytes);

/// <summary>Translation keys for refusals that are about the tool, not the file.</summary>
/// <remarks>
/// Named in the core beside the decision that produces them, in the same shape as the
/// timeline's refusal keys. The core says WHICH sentence, a surface says what it says.
/// </remarks>
public static class DeviceRefusalKeys
{
    public const string MountPathNotDelivered = "error.device.mountPathNotDelivered";

    /// <summary>ADR-35: larger than anything this implementation can back.</summary>
    public const string SizeBeyondWhatCanBeBacked = "error.device.sizeBeyondWhatCanBeBacked";

    /// <summary>ADR-36 and ADR-37: not a whole number of sectors.</summary>
    public const string SizeIsNotWholeSectors = "error.device.sizeIsNotWholeSectors";

    /// <summary>ADR-60: a field that is one value, written as a list or a block.</summary>
    public const string FieldIsNotASingleValue = "error.device.fieldIsNotASingleValue";

    /// <summary>The device block leaves out what creating needs. Takes the missing names.</summary>
    /// <remarks>
    /// In the core since A4a, from the iSCSI adapter, with the same value. The decision it
    /// names - DeviceProperties.MissingForCreation - has always been the core's, and the use
    /// case that refuses before creating anything cannot reach an adapter to spell it.
    /// </remarks>
    public const string PropertiesMissingForCreation = "error.device.propertiesMissingForCreation";
}

/// <summary>What reading the device block produced.</summary>
/// <remarks>
/// Three outcomes and not two. A scenario without a device block is not the same
/// thing as a scenario whose device block is wrong, and collapsing them would make
/// the tool answer a missing section with a complaint about a field.
/// </remarks>
public sealed record DeviceReadResult
{
    private DeviceReadResult() { }

    /// <summary>The device block was read.</summary>
    public DeviceProperties? Properties { get; private init; }

    /// <summary>The scenario carries no device block at all.</summary>
    public bool IsMissing { get; private init; }

    /// <summary>The field that made the block unreadable, when one did.</summary>
    public string? OffendingField { get; private init; }

    /// <summary>The value that was refused, kept so the message can quote it.</summary>
    public string? OffendingValue { get; private init; }

    /// <summary>
    /// Which sentence explains this refusal, or null for the ordinary one.
    /// </summary>
    /// <remarks>
    /// 🔴 A REFUSAL CAN MEAN TWO DIFFERENT THINGS AND THEY SEND A READER TO OPPOSITE
    /// PLACES. "This value is not one I understand" says look at what you wrote. "This
    /// field is part of the contract and this version does not deliver it" says the
    /// file is fine and the tool is behind. Answering the second with the first would
    /// send somebody hunting for a typo in a line they wrote correctly.
    /// </remarks>
    public string? RefusalMessageKey { get; private init; }

    /// <summary>Which code a refusal ends the run with.</summary>
    /// <remarks>
    /// 🔴 THE TABLE ALREADY DREW THIS LINE AND THE CODE DID NOT READ IT. Code 3 means
    /// the scenario is malformed - bad syntax, a fault name nobody knows. Code 4 means
    /// the scenario is well formed and cannot be carried out. Until 2026-09-03 every
    /// refusal from this reader answered 3, which was right for "sizeBytes: banana" and
    /// wrong for a number that is perfectly good and simply too large.
    ///
    /// Defaults to 3 so that the refusals that were already correct stay untouched. Only
    /// OutOfRange sets 4, and only values that used to be ACCEPTED reach it, so no run
    /// that worked yesterday changes its answer today.
    /// </remarks>
    public ExitCode RefusalExitCode { get; private init; } = ExitCode.Config;

    public bool IsAccepted => Properties is not null;

    public static DeviceReadResult Accepted(DeviceProperties properties) =>
        new() { Properties = properties };

    public static DeviceReadResult Missing() => new() { IsMissing = true };

    public static DeviceReadResult Rejected(string field, string? value) =>
        new() { OffendingField = field, OffendingValue = value };

    /// <summary>
    /// The field is understood, belongs to the contract, and is not delivered yet.
    /// </summary>
    /// <remarks>
    /// Refused rather than ignored, which is the harder of the two and the right one.
    /// A scenario asking to mount a device in a folder, quietly given a device with no
    /// folder, would send its author to look for their own mistake - and every run of
    /// it would report a success that answered a different question.
    /// </remarks>
    public static DeviceReadResult NotDeliveredYet(string field, string? value, string messageKey) =>
        new() { OffendingField = field, OffendingValue = value, RefusalMessageKey = messageKey };

    /// <summary>The field is one this reader reads, and it holds a list or a block.</summary>
    /// <remarks>
    /// 🔴 ADR-60, AND A FOURTH PLACE TO LOOK. Not "I do not understand this value" - there
    /// is no value to quote, and a person told that would look for a typo in the text.
    /// What is wrong is the form the line is written in. Code 3, because the file is
    /// wrong and the repair is in it.
    /// </remarks>
    public static DeviceReadResult WrongNodeKind(string field) =>
        new()
        {
            OffendingField = field,
            RefusalMessageKey = DeviceRefusalKeys.FieldIsNotASingleValue,
        };

    /// <summary>
    /// The value is understood, belongs to the contract, and is outside the range this
    /// version accepts.
    /// </summary>
    /// <remarks>
    /// A third reason, separate from the two above on purpose. "I do not understand this"
    /// sends a reader to look at what they typed. "The tool does not deliver this yet"
    /// says the file is fine. This one says the file is readable, the field is real, and
    /// the NUMBER is the problem - which is a fourth place to look.
    /// </remarks>
    public static DeviceReadResult OutOfRange(string field, string? value, string messageKey) =>
        new()
        {
            OffendingField = field,
            OffendingValue = value,
            RefusalMessageKey = messageKey,
            RefusalExitCode = ExitCode.Data,
        };
}
