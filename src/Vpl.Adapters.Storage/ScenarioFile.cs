using Vpl.Core.Scenarios;

namespace Vpl.Adapters.Storage;

/// <summary>
/// The one path from a scenario file to a document, for every surface.
/// </summary>
/// <remarks>
/// Moved out of the command line adapter on 2026-08-23. It had lived there in THREE
/// copies, one per command, and the third was found by counting occurrences rather
/// than by reading - which is the whole argument for it living somewhere else. A
/// check added to a sequence written out three times gets added twice.
///
/// It is here rather than in an application layer because that layer does not exist
/// by decision, and rather than staying on a surface because the screen owed for
/// device preview and device create needs the same sequence and cannot use a
/// sequence that renders command line messages on its way through.
///
/// THE ORDER IS THE CONTRACT AND NOT AN IMPLEMENTATION DETAIL:
///
///   1. the file exists,
///   2. its SIZE, taken from the directory entry, so a file over the limit is never
///      read into memory - which is what D23 means by "before parsing", and what a
///      check placed after reading would quietly not do,
///   3. the intake walk over parse events, where depth and the forbidden constructs
///      are decided and where a hostile file stops costing anything,
///   4. only now a document,
///   5. and only now the shape guard, which asks what the document SAYS.
///
/// Steps four and five are recursive walks with no depth limit of their own. They do
/// not need one while nothing reaches them without passing step three, and that is
/// the reason the order cannot be rearranged for tidiness.
/// </remarks>
public static class ScenarioFile
{
    /// <summary>Loads a scenario, or says what stopped it.</summary>
    /// <remarks>
    /// 🔴 THE SHAPE GUARD IS THE LAST STEP AND IT IS WHAT MAKES THIS A SCENARIO LOADER
    /// RATHER THAN A YAML LOADER. Everything before it - size, depth, anchors, aliases,
    /// type tags, parsing - is common to every document this tool reads. The refusal of
    /// execution fields is what only a scenario gets.
    ///
    /// A launch profile goes through <see cref="ReadDocument"/> instead, because those
    /// same field names are its entire content (ADR-31). The two paths differ by exactly
    /// one step and that difference is load bearing in both directions: applying the
    /// guard to a profile makes profiles impossible, and skipping it for a scenario
    /// opens the hole the guard exists to close. Both directions have a test.
    /// </remarks>
    public static ScenarioLoadResult Load(string path)
    {
        ScenarioLoadResult read = ReadDocument(path);

        if (read.Document is not { } parsed)
        {
            return read;
        }

        ScenarioShapeDecision shape = ScenarioShapeGuard.Inspect(parsed);

        return shape.IsAccepted
            ? read
            : ScenarioLoadResult.ForbiddenField(shape.OffendingField ?? string.Empty);
    }

    /// <summary>
    /// Reads any document this tool accepts, WITHOUT deciding what shape it must have.
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT A SCENARIO LOADER, and calling it one would be the mistake. It applies
    /// every protection that is about the FILE - a hostile input is hostile whatever it
    /// claims to be - and none of the rules that are about what a scenario may contain.
    ///
    /// Used by the launch profile reader, whose fields a scenario is forbidden to carry.
    /// </remarks>
    internal static ScenarioLoadResult ReadDocument(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            return ScenarioLoadResult.NotFound();
        }

        long sizeBytes;
        try
        {
            sizeBytes = new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return ScenarioLoadResult.Unreadable();
        }
        catch (UnauthorizedAccessException)
        {
            return ScenarioLoadResult.Unreadable();
        }

        IntakeVerdict bySize = ScenarioIntake.InspectSize(sizeBytes);
        if (bySize != IntakeVerdict.Accepted)
        {
            return ScenarioLoadResult.Refused(bySize, sizeBytes);
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return ScenarioLoadResult.Unreadable();
        }
        catch (UnauthorizedAccessException)
        {
            return ScenarioLoadResult.Unreadable();
        }

        IntakeVerdict intake = ScenarioIntake.Inspect(ScenarioIntakeReader.Measure(text));
        if (intake != IntakeVerdict.Accepted)
        {
            return ScenarioLoadResult.Refused(intake, sizeBytes);
        }

        DocumentNode? document = YamlScenarioReader.TryRead(text, out ScenarioReadProblem? problem);
        if (document is null)
        {
            return ScenarioLoadResult.NotParseable(problem
                ?? throw new InvalidOperationException(
                    "The reader refused a scenario and said nothing about where."));
        }

        // Stops here on purpose. What the document is ALLOWED TO CONTAIN is decided by
        // whoever asked for it, because a scenario and a launch profile want opposite
        // answers about the same field names.
        return ScenarioLoadResult.Loaded(document);
    }
}
