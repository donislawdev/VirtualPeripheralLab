using Vpl.Adapters.Storage;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Cli.Commands;

/// <summary>A document, or the code to exit with instead.</summary>
internal readonly record struct ScenarioReadOutcome(
    DocumentNode? Document,
    ExitCode ExitCode,
    ScenarioMeta? Meta);

/// <summary>The device block, plus the document it came out of.</summary>
/// <remarks>
/// The whole document travels alongside the properties because the timeline lives
/// OUTSIDE the device block, and a create that only received the device block
/// would have no way to learn which fault the scenario asked for.
/// </remarks>
internal readonly record struct DeviceReadOutcome(
    DeviceProperties? Properties,
    DocumentNode? Document,
    ExitCode ExitCode,

    // Carried for the seed alone, and for the same reason it travels on the run
    // path: a report that cannot name the seed describes a run nobody can repeat.
    ScenarioMeta? Meta);

/// <summary>
/// Reads a scenario file for a command and turns whatever stopped it into a sentence.
/// </summary>
/// <remarks>
/// The SEQUENCE lives in the storage adapter and the exit codes live in the core.
/// What is left here is the only part that belongs to this surface: choosing the
/// words. A screen looking at the same result says different words about it, which
/// is exactly why the two were separated on 2026-08-23.
/// </remarks>
internal static class ScenarioFileReading
{
    /// <summary>Loads a scenario and turns whatever stopped it into a sentence.</summary>
    public static ScenarioReadOutcome ReadScenario(string path, INarrator narrator)
    {
        ScenarioLoadResult result = ScenarioFile.Load(path);

        if (result.Document is { } document)
        {
            return new ScenarioReadOutcome(document, ExitCode.Ok, result.Meta);
        }

        foreach (NarratorLine line in LinesFor(path, result))
        {
            narrator.Say(line);
        }

        return new ScenarioReadOutcome(null, result.ExitCode, null);
    }

    /// <summary>What is said about a scenario that was not read, one line per finding.</summary>
    /// <remarks>
    /// The switches below are exhaustive by throwing rather than by a default sentence. A
    /// refusal added later and given no words would otherwise reach a person as a blank
    /// line, which is the quietest way for this tool to break its first rule.
    /// </remarks>
    private static IEnumerable<NarratorLine> LinesFor(string path, ScenarioLoadResult result) => result.Failure switch
    {
        ScenarioLoadFailure.NotFound => [NarratorLine.Of(Messages.ScenarioFileNotFound, path)],

        // Reading failed on the file itself. The operating system already said why
        // on its own channel, and repeating a guess here would be inventing detail.
        ScenarioLoadFailure.Unreadable => [],

        ScenarioLoadFailure.Refused => [IntakeRefusal(path, result)],

        ScenarioLoadFailure.NotParseable => [ReadProblem(path, result.Problem!)],

        // Through the safe form for the same reason as the device refusal:
        // the field name is text from a stranger's file on its way to a terminal.
        ScenarioLoadFailure.ForbiddenField =>
            [NarratorLine.Of(Messages.CommandFieldNotAllowed, VerbatimDisplay.Of(result.OffendingField).Source)],

        ScenarioLoadFailure.SchemaRefused => [SchemaRefusal(path, result.Schema!)],

        // 🔴 A REFUSAL THAT IS A LIST RATHER THAN A SENTENCE. Format section 12 asks for
        // every validation error at once: the three meta fields are independent, so
        // reporting them one run at a time would make somebody run the tool three times
        // to learn three things it already knew.
        ScenarioLoadFailure.MetaRefused => result.MetaRefusals.Select(refusal => NarratorLine.Of(refusal)),

        // The same shape for the same reason - ADR-60 names every section of the wrong node
        // kind at once, and each one is a line of its own.
        ScenarioLoadFailure.SectionsRefused => result.SectionRefusals.Select(refusal => NarratorLine.Of(refusal)),

        _ => throw new InvalidOperationException($"No message for failure {result.Failure}."),
    };

    private static NarratorLine IntakeRefusal(string path, ScenarioLoadResult result) => result.Intake switch
    {
        IntakeVerdict.TooLarge => NarratorLine.Of(
            Messages.ScenarioTooLarge, path, result.SizeBytes, ScenarioIntake.MaxSizeBytes),
        IntakeVerdict.TooDeep => NarratorLine.Of(
            Messages.ScenarioTooDeep, path, ScenarioIntake.MaxDepth),
        IntakeVerdict.UsesAnchor => NarratorLine.Of(Messages.ScenarioUsesAnchor, path),
        IntakeVerdict.UsesAlias => NarratorLine.Of(Messages.ScenarioUsesAlias, path),
        IntakeVerdict.UsesTypeTag => NarratorLine.Of(Messages.ScenarioUsesTypeTag, path),
        _ => throw new InvalidOperationException($"No message for intake verdict {result.Intake}."),
    };

    private static NarratorLine ReadProblem(string path, ScenarioReadProblem problem) => NarratorLine.Of(
        problem.Kind switch
        {
            ScenarioReadProblemKind.UnsupportedKey => Messages.ScenarioKeyNotSupported,
            ScenarioReadProblemKind.MultipleDocuments => Messages.ScenarioHasSeveralDocuments,
            ScenarioReadProblemKind.Malformed => Messages.ScenarioNotParseable,
            _ => throw new InvalidOperationException($"No message for read problem {problem.Kind}."),
        },
        path,
        problem.Line,
        problem.Column);

    /// <summary>What is said about the version of the format a scenario declares.</summary>
    /// <remarks>
    /// 🔴 FIVE SENTENCES FOR FIVE FINDINGS, AND ONE OF THEM IS NOT A COMPLAINT
    /// ABOUT THE FILE. A version newer than this tool means the file is right and
    /// the tool is old, which is the opposite repair - ADR-52.
    ///
    /// The declared text goes through the safe form for the same reason the name of a
    /// forbidden field does: it is characters from a stranger's file on their way to a
    /// terminal.
    /// </remarks>
    private static NarratorLine SchemaRefusal(string path, SchemaVersionResult schema) => NarratorLine.Of(
        schema.Verdict switch
        {
            SchemaVersionVerdict.Missing => schema.FormerSpellingPresent
                ? Messages.SchemaMissingButFormerSpellingPresent
                : Messages.SchemaMissing,
            SchemaVersionVerdict.NotAWholeNumber => Messages.SchemaNotAWholeNumber,
            SchemaVersionVerdict.NotPositive => Messages.SchemaNotPositive,
            SchemaVersionVerdict.TooNew => Messages.SchemaTooNew,
            _ => throw new InvalidOperationException($"No message for schema verdict {schema.Verdict}."),
        },
        path,
        SchemaVersion.Field,
        SchemaVersion.Understood,
        schema.Verdict == SchemaVersionVerdict.TooNew
            ? schema.Version.ToString(null as IFormatProvider)
            : VerbatimDisplay.Of(schema.DeclaredText ?? SchemaVersion.FormerField).Source);

    /// <summary>
    /// Reads a scenario file down to its device properties, or says why it could not.
    /// </summary>
    /// <remarks>
    /// Shared by the preview and by creation on purpose. Two copies of this sequence
    /// would let one of them skip the shape guard, and the shape guard is the thing
    /// that keeps a scenario from carrying a command.
    /// </remarks>
    public static DeviceReadOutcome ReadDeviceFromScenario(string path, INarrator narrator)
    {
        ScenarioReadOutcome scenario = ReadScenario(path, narrator);
        if (scenario.Document is not { } document)
        {
            return new DeviceReadOutcome(null, null, scenario.ExitCode, null);
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceSectionMissing));
            return new DeviceReadOutcome(null, null, ExitCode.Config, null);
        }

        if (!read.IsAccepted)
        {
            RefusalNarration.DeviceRefusal(narrator, read);
            return new DeviceReadOutcome(null, null, read.RefusalExitCode, null);
        }

        return new DeviceReadOutcome(read.Properties!, document, ExitCode.Ok, scenario.Meta);
    }
}
