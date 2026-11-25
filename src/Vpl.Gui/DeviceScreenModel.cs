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
    ///
    /// 🔴 THE SCHEMA AND THE META BLOCK HAVE SENTENCES OF THEIR OWN since the run screen, which
    /// reads the same files. Until then both fell through to "could not be turned into a
    /// document", which is false about a file that parsed - and a version newer than this tool
    /// means the file is right and the tool is old, the opposite repair (ADR-52).
    ///
    /// Shared by every screen that reads a scenario, so the screens cannot word one refusal two
    /// ways.
    /// </remarks>
    internal static string RefusalKey(ScenarioLoadResult loaded) => loaded.Failure switch
    {
        ScenarioLoadFailure.NotFound => UiStrings.ScenarioNotFound,
        ScenarioLoadFailure.Unreadable => UiStrings.ScenarioUnreadable,
        ScenarioLoadFailure.NotParseable => UiStrings.ScenarioNotParseable,
        ScenarioLoadFailure.ForbiddenField => UiStrings.ScenarioForbiddenField,
        ScenarioLoadFailure.SchemaRefused => loaded.Schema?.Verdict == SchemaVersionVerdict.TooNew
            ? UiStrings.ScenarioSchemaTooNew
            : UiStrings.ScenarioSchemaRefused,
        ScenarioLoadFailure.MetaRefused => UiStrings.ScenarioMetaRefused,

        // One sentence for every section rather than one per section. The command line
        // names which, and this screen shows one status line - ADR-60.
        ScenarioLoadFailure.SectionsRefused => UiStrings.ScenarioSectionWrongNodeKind,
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
    /// 🔴 READ FROM THE CORE'S DEVICE PLAN, the list the command line writes too. Until
    /// 2026-10-15 this method spelled the fields out itself, and when the command gained
    /// driveLetter this copy did not - so the screen showed a device with less on it than
    /// the device would have. OBS-69. Nothing here chooses a field any more, so nothing
    /// here can fall behind.
    ///
    /// The names are scenario field names and stay English in every language. Values come
    /// as the contract writes them - lower case true and false, invariant digits - so a
    /// person reading both surfaces never wonders whether True and true are one answer.
    ///
    /// Absent is rendered as "null" rather than as a blank or a guessed default: the
    /// preview's job is to show what the scenario SAYS, and a blank cell reads as a
    /// value of nothing rather than as a question nobody answered.
    /// </remarks>
    public static IReadOnlyList<DevicePlanRow> PlanRows(DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return [.. DevicePlan.Of(device).Select(field => new DevicePlanRow(field.Name, field.Value ?? Absent))];
    }

    /// <summary>How an unstated property is written on screen.</summary>
    public const string Absent = "null";
}
