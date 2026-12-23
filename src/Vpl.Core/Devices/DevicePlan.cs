using System.Globalization;

namespace Vpl.Core.Devices;

/// <summary>How a value of a device plan is written.</summary>
/// <remarks>
/// Three kinds rather than one string, because the surfaces write them differently and
/// must not have to guess: the command line quotes a word and leaves a number bare, the
/// screen shows both as text. A kind carried beside the value is what lets each surface
/// render a field without knowing which field it is.
/// </remarks>
public enum DevicePlanValueKind
{
    /// <summary>A whole number, written in the invariant culture.</summary>
    Number,

    /// <summary>A word or a name, written exactly as the contract spells it.</summary>
    Text,

    /// <summary>true or false, in lower case, the way the contract writes them.</summary>
    Flag,
}

/// <summary>One line of a device plan.</summary>
/// <param name="Name">
/// The field name. A contract word, so it stays English on every surface and in every
/// language - a reader has to be able to copy it straight back into a scenario.
/// </param>
/// <param name="Kind">How the value is written.</param>
/// <param name="Value">
/// The value as the contract writes it, or null when the scenario left it unsaid.
/// </param>
public sealed record DevicePlanField(string Name, DevicePlanValueKind Kind, string? Value);

/// <summary>
/// What a device WILL be, as the ordered list of fields both surfaces show before anything
/// is created.
/// </summary>
/// <remarks>
/// 🔴 ONE LIST, AND IT USED TO BE THREE. Until 2026-10-15 the plan was written out by hand
/// in the command line's preview, again in the screen's plan rows, and a third time in the
/// test meant to keep the two equal. The command line gained driveLetter on 2026-09-02 and
/// the other two copies did not, so for six weeks the screen showed a device with less on
/// it than the device would have - and the parity test passed, because it compared the
/// screen with its own copy. OBS-69. A field added here now appears on both surfaces, and
/// there is no copy left for it to be missing from.
///
/// THE LIST, NOT THE WRITING. Each surface still renders these its own way - the command
/// line as JSON, the screen as rows - because that is what a surface is. ADR-43 refused to
/// move report RENDERING into the core for exactly that reason, and this moves none: what
/// lives here is which fields a device plan has, in which order, with which values.
///
/// THE ORDER IS PART OF WHAT IS PROMISED. The preview's machine readable output prints the
/// fields in this order, so a person comparing it with the screen compares like with like.
/// DevicePlanTests pins the names, the order, the kinds and the values.
///
/// ABSENT IS NULL, NEVER A DEFAULT - ADR-16. The preview's job is to show what the
/// scenario SAYS, and a default would be this tool writing a contract nobody agreed to, in
/// the one place the user trusts to tell them what the device will be.
///
/// WHAT IS NOT A FIELD HERE. The list of properties the scenario left unsaid, and the list
/// creation refuses over, are statements about the scenario rather than about the device,
/// and DeviceProperties already carries both. The serial number is not shown on either
/// surface today and was not before this list existed.
///
/// Part of the run plan in the glossary's terms: this is its device half, the part a
/// preview can show without a machine and without a run.
/// </remarks>
public static class DevicePlan
{
    /// <summary>The plan of one device, field by field, in the order it is shown.</summary>
    public static IReadOnlyList<DevicePlanField> Of(DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return
        [
            Number("sizeBytes", device.SizeBytes),
            Number("reportedSizeBytes", device.ReportedSizeBytes),
            Text("sectorSize", device.SectorSize?.ToScenarioValue()),
            Number("logicalSectorBytes", device.SectorSize?.LogicalBytes()),
            Number("physicalSectorBytes", device.SectorSize?.PhysicalBytes()),
            Text("fileSystem", device.FileSystem),

            // Derived, never read from the scenario - ADR-25. Shown anyway, because the
            // plan says what the device WILL be, and the layout is part of that whether the
            // scenario chose it or not. ⚠️ The value is the enum member's name, so renaming
            // the member changes what both surfaces print - the hazard RequestedDriveLetter
            // avoids by spelling its values out, carried over unchanged from the writer
            // this list replaced.
            Text("partitionLayout", DeviceProperties.PartitionLayout.ToString()),
            Flag("removable", device.Removable),

            // 🔴 THE PLAN, NOT THE FACT. "auto" cannot be resolved without creating the
            // device, and a plan creates nothing - so a letter here would be inventing the
            // one value the whole field exists to carry. The letter really assigned is read
            // from the partition and travels in the run and creation reports instead.
            Text("driveLetter", device.DriveLetter?.ToScenarioValue()),
            Text("volumeLabel", device.VolumeLabel),

            // Identity. No scenario path assigns these yet, which is why a hostile value in
            // them could not be reached by any test for a while - OBS-50. A surface writing
            // them goes through the same escaping as every other word, because the kind is
            // what decides that, not the field.
            Text("vendor", device.Vendor),
            Text("product", device.Product),
            Text("revision", device.Revision),

            // ⚠️ A KEPT KEY WITH A REFUTED MEANING. Its value is a copy of removable and
            // always was. What the name promises - that the system keeps write caching off -
            // was measured false, OBS-66. It stays because a public key does not vanish
            // without a schema version to say so, and the preview output has none yet.
            Flag("writeCachingDisabled", device.WriteCachingDisabled),

            // 🔴 DERIVED FROM THE TIMELINE AND SHOWN AS PART OF THE DEVICE, because it IS
            // one: the bit Windows reads at login, before any fault is armed. A plan hiding
            // it would describe a device that answers MODE SENSE differently from the one
            // creation goes on to build.
            Flag("advertisesWriteCache", device.AdvertisesWriteCache),
            Flag("reportsFalseCapacity", device.ReportsFalseCapacity),
        ];
    }

    private static DevicePlanField Number(string name, long? value) =>
        new(name, DevicePlanValueKind.Number, value?.ToString(CultureInfo.InvariantCulture));

    private static DevicePlanField Text(string name, string? value) =>
        new(name, DevicePlanValueKind.Text, value);

    private static DevicePlanField Flag(string name, bool? value) =>
        new(name, DevicePlanValueKind.Flag, value switch
        {
            true => "true",
            false => "false",
            null => null,
        });
}
