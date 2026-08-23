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
    public static ScenarioLoadResult Load(string path)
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

        ScenarioShapeDecision shape = ScenarioShapeGuard.Inspect(document);

        return shape.IsAccepted
            ? ScenarioLoadResult.Loaded(document)
            : ScenarioLoadResult.ForbiddenField(shape.OffendingField ?? string.Empty);
    }
}
