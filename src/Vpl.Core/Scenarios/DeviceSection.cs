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
    private const string DeviceField = "device";
    private const string SizeBytesField = "sizeBytes";
    private const string DeclaredSizeBytesField = "declaredSizeBytes";
    private const string SectorSizeField = "sectorSize";
    private const string FileSystemField = "fileSystem";
    private const string RemovableField = "removable";
    private const string VolumeLabelField = "volumeLabel";

    /// <summary>The closed vocabulary from the format contract.</summary>
    private static readonly string[] KnownFileSystems =
        ["FAT12", "FAT16", "FAT32", "exFAT", "NTFS", "RAW"];

    public static DeviceReadResult Read(DocumentNode document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document is not DocumentMap root)
        {
            return DeviceReadResult.Missing();
        }

        DocumentNode? section = Find(root, DeviceField);
        if (section is not DocumentMap device)
        {
            return DeviceReadResult.Missing();
        }

        // Absent is absent. Only a value that IS there and cannot be understood is a
        // refusal - a missing field is the contract's silence, not the user's mistake.
        long? sizeBytes = null;
        string? sizeText = Scalar(device, SizeBytesField);
        if (sizeText is not null)
        {
            if (!long.TryParse(sizeText, out long parsed) || parsed <= 0)
            {
                return DeviceReadResult.Rejected(SizeBytesField, sizeText);
            }

            sizeBytes = parsed;
        }

        long? declared = null;
        string? declaredText = Scalar(device, DeclaredSizeBytesField);
        if (declaredText is not null)
        {
            if (!long.TryParse(declaredText, out long parsed) || parsed <= 0)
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

        return DeviceReadResult.Accepted(new DeviceProperties
        {
            SizeBytes = sizeBytes,
            DeclaredSizeBytes = declared,
            SectorSize = sector,
            FileSystem = fileSystem,
            Removable = removable,
            VolumeLabel = Scalar(device, VolumeLabelField),
        });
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

    public bool IsAccepted => Properties is not null;

    public static DeviceReadResult Accepted(DeviceProperties properties) =>
        new() { Properties = properties };

    public static DeviceReadResult Missing() => new() { IsMissing = true };

    public static DeviceReadResult Rejected(string field, string? value) =>
        new() { OffendingField = field, OffendingValue = value };
}
