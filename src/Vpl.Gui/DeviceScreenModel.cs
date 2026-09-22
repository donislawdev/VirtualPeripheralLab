using Vpl.Adapters.Storage;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Gui;

/// <summary>One line of the device plan: a scenario field name and its value.</summary>
/// <remarks>
/// Public because the view binds to it, and a record rather than a tuple for the same
/// reason - a template binds to a NAME, and Item1 is not one.
///
/// Both halves are already text. Formatting happens where the plan is built so that the
/// view holds no logic at all, which is what keeps the appearance guard able to read
/// every design value this screen uses: they are all in the XAML template.
/// </remarks>
public sealed record DevicePlanRow(string Field, string Value);

/// <summary>What a device screen got back from asking for a scenario.</summary>
/// <remarks>
/// A status key is carried even on success, because a screen that says nothing after
/// doing something is the shape inviolable rule 1 forbids. The key is a key and never
/// a sentence, for the same reason everywhere else in this project.
/// </remarks>
public sealed record DeviceScreenOutcome
{
    /// <summary>Translation key describing what happened. Never null, never a sentence.</summary>
    public required string StatusKey { get; init; }

    /// <summary>The device the scenario describes, or null when there is not one.</summary>
    public DeviceProperties? Properties { get; init; }

    /// <summary>True when a plan can be shown.</summary>
    public bool HasPlan => this.Properties is not null;
}

/// <summary>
/// The path from a typed in file name to either a device plan or a reason there is not
/// one, shared by both device screens.
/// </summary>
/// <remarks>
/// WHY THIS IS NOT IN A WINDOW. Two screens ask the same question and would otherwise
/// answer it twice, which is how the command line ended up with three copies of the
/// load sequence before ScenarioFile.Load was pulled out of it. The same mistake one
/// floor up is still the same mistake.
///
/// WHY IT IS NOT IN THE CORE EITHER. It maps failures onto INTERFACE wording, and the
/// wording is this surface's own. The command line says the same things in different
/// words on purpose - it is English by rule and speaks to a pipeline, this speaks to a
/// person in whichever language is on.
///
/// It touches no WPF type, so it is testable without a desktop.
/// </remarks>
public static class DeviceScreenModel
{
    /// <summary>Reads the scenario at that path, or says why it could not.</summary>
    public static DeviceScreenOutcome Read(string? path)
    {
        // An empty box is not a failure, and reporting it as one would teach the user
        // that the tool is broken when they have simply not typed anything yet.
        if (string.IsNullOrWhiteSpace(path))
        {
            return new DeviceScreenOutcome { StatusKey = UiStrings.NothingLoadedYet };
        }

        ScenarioLoadResult loaded = ScenarioFile.Load(path);
        if (!loaded.IsLoaded)
        {
            return new DeviceScreenOutcome { StatusKey = RefusalKey(loaded) };
        }

        DeviceReadResult read = DeviceSection.Read(loaded.Document!);
        if (read.IsMissing)
        {
            return new DeviceScreenOutcome { StatusKey = UiStrings.DeviceSectionMissing };
        }

        if (!read.IsAccepted)
        {
            return new DeviceScreenOutcome { StatusKey = UiStrings.DeviceFieldNotUnderstood };
        }

        DeviceProperties device = read.Properties!;

        // Which of the two sentences depends on whether CREATING would be refused, and
        // the preview screen shows it as readily as the create one. Naming the blockage
        // before anything is attempted is the whole point of a preview - ADR-20.
        string status = device.MissingForCreation.Count > 0
            ? UiStrings.CreateBlocked
            : UiStrings.CreateReady;

        return new DeviceScreenOutcome { StatusKey = status, Properties = device };
    }

    /// <summary>
    /// Which refusal it was. One key per case rather than one general apology.
    /// </summary>
    /// <remarks>
    /// The intake verdicts are spelled out one by one rather than folded into a single
    /// "refused" sentence. A person who is told their file is too deep can fix it. A
    /// person told only that it was refused has to guess which of five limits they hit.
    /// </remarks>
    private static string RefusalKey(ScenarioLoadResult loaded) => loaded.Failure switch
    {
        ScenarioLoadFailure.NotFound => UiStrings.ScenarioNotFound,
        ScenarioLoadFailure.Unreadable => UiStrings.ScenarioUnreadable,
        ScenarioLoadFailure.NotParseable => UiStrings.ScenarioNotParseable,
        ScenarioLoadFailure.ForbiddenField => UiStrings.ScenarioForbiddenField,
        ScenarioLoadFailure.Refused => loaded.Intake switch
        {
            IntakeVerdict.TooLarge => UiStrings.ScenarioTooLarge,
            IntakeVerdict.TooDeep => UiStrings.ScenarioTooDeep,
            IntakeVerdict.UsesAnchor => UiStrings.ScenarioUsesAnchor,
            IntakeVerdict.UsesAlias => UiStrings.ScenarioUsesAlias,
            IntakeVerdict.UsesTypeTag => UiStrings.ScenarioUsesTypeTag,

            // Accepted alongside a Refused failure is a contradiction rather than a
            // case. Reporting it as an ordinary refusal would hide a bug in the loader
            // behind a sentence about the user's file.
            _ => UiStrings.ScenarioNotParseable,
        },
        _ => UiStrings.ScenarioNotParseable,
    };

    /// <summary>
    /// The plan as field name and value pairs, in the order the command prints them.
    /// </summary>
    /// <remarks>
    /// The names are scenario field names and stay English in every language. The order
    /// matches the command's machine readable output so that a person comparing the two
    /// surfaces is comparing like with like.
    ///
    /// Absent is rendered as "null" rather than as a blank or a guessed default: the
    /// preview's job is to show what the scenario SAYS, and a blank cell reads as a
    /// value of nothing rather than as a question nobody answered.
    /// </remarks>
    public static IReadOnlyList<DevicePlanRow> PlanRows(DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return
        [
            new("sizeBytes", Text(device.SizeBytes)),
            new("reportedSizeBytes", Text(device.ReportedSizeBytes)),
            new("sectorSize", device.SectorSize?.ToScenarioValue() ?? Absent),
            new("logicalSectorBytes", Text(device.SectorSize?.LogicalBytes())),
            new("physicalSectorBytes", Text(device.SectorSize?.PhysicalBytes())),
            new("fileSystem", device.FileSystem ?? Absent),
            new("partitionLayout", device.PartitionLayout.ToString()),
            new("removable", Text(device.Removable)),
            new("volumeLabel", device.VolumeLabel ?? Absent),
            new("vendor", device.Vendor),
            new("product", device.Product),
            new("revision", device.Revision),
            new("writeCachingDisabled", Text(device.WriteCachingDisabled)),
            new("advertisesWriteCache", Text(device.AdvertisesWriteCache)),
            new("reportsFalseCapacity", Text(device.ReportsFalseCapacity)),
        ];
    }

    /// <summary>How an unstated property is written on screen.</summary>
    public const string Absent = "null";

    private static string Text(long? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? Absent;

    private static string Text(int? value) =>
        value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? Absent;

    // Lower case, because these are the contract's words rather than prose. The machine
    // readable output writes them this way and a person reading both should not have to
    // wonder whether True and true are the same answer.
    private static string Text(bool? value) => value switch
    {
        true => "true",
        false => "false",
        null => Absent,
    };

    private static string Text(bool value) => value ? "true" : "false";
}
