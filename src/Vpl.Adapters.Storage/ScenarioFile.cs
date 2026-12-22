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
    public static ScenarioLoadResult Load(string path) => AsScenario(ReadDocument(path));

    /// <summary>What was read, judged as a scenario. A refusal comes back as it was.</summary>
    internal static ScenarioLoadResult AsScenario(ScenarioLoadResult read)
    {
        ArgumentNullException.ThrowIfNull(read);

        if (read.Document is not { } parsed)
        {
            return read;
        }

        ScenarioShapeDecision shape = ScenarioShapeGuard.Inspect(parsed);

        if (!shape.IsAccepted)
        {
            return ScenarioLoadResult.ForbiddenField(shape.OffendingField ?? string.Empty);
        }

        // 🔴 STEPS SIX AND SEVEN (step eight, ADR-60, runs between them), ADDED 2026-09-08
        // BY ADR-52, AND THEY ARE HERE RATHER
        // THAN ON THE SURFACES FOR THE REASON THIS TYPE EXISTS AT ALL. Both are mandatory
        // for every command, and a check that lives on a surface is a check the next
        // surface does not have - which is the shape this file was created to end.
        //
        // 🔴 THE VERSION IS ASKED BEFORE THE MEANING OF ANYTHING ELSE. A newer contract
        // may change what a field MEANS without changing its name (format section 13), so
        // reading a v2 device block with v1 rules would produce a plan that looks right
        // and describes something else. That is why a version we do not understand hands
        // back NO document: there is no surface here that shows a FILE, only surfaces that
        // show things derived from one.
        SchemaVersionResult schema = SchemaVersion.Read(parsed);
        if (!schema.IsUnderstood)
        {
            return ScenarioLoadResult.SchemaRefused(schema);
        }

        // 🔴 STEP EIGHT, ADDED 2026-11-02 BY ADR-60, after the version for the reason the
        // version goes first: a newer contract may give a section another node kind. A
        // section of the wrong kind used to be read as absent by its reader, which is how
        // `assertions: data-integrity` raised nothing and ran green. Before meta, because a
        // meta written as a list is better told it is a list than that it is missing.
        IReadOnlyList<string> sections = ScenarioSections.RefusalsFor(parsed);
        if (sections.Count > 0)
        {
            return ScenarioLoadResult.SectionsRefused(sections);
        }

        MetaReadResult meta = MetaSection.Read(parsed);

        return meta.Meta is { } accepted
            ? ScenarioLoadResult.Loaded(parsed, accepted)
            : ScenarioLoadResult.MetaRefused(meta.RefusalKeys);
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
        string text;
        try
        {
            sizeBytes = new FileInfo(path).Length;

            IntakeVerdict bySize = ScenarioIntake.InspectSize(sizeBytes);
            if (bySize != IntakeVerdict.Accepted)
            {
                return ScenarioLoadResult.Refused(bySize, sizeBytes);
            }

            // 🔴 THE LIMIT IS ENFORCED WHILE READING, NOT ONLY BEFORE IT. The size above
            // comes from the directory entry, which is the right thing to ask before
            // opening anything - and it is a promise about a moment that has passed by
            // the time the bytes are read. Two ways it is wrong:
            //
            //   the file GROWS between the two steps, and the whole file is read anyway,
            //   the path is not a regular file at all - a named pipe, a console device -
            //   where the directory entry says zero bytes and the read never ends.
            //
            // Reading through a stream with a hard stop answers both, because the stop
            // is on what has actually arrived rather than on what was promised.
            if (ReadNoMoreThanTheLimit(path) is not { } contents)
            {
                return ScenarioLoadResult.Refused(IntakeVerdict.TooLarge, ScenarioIntake.MaxSizeBytes + 1);
            }

            text = contents;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return ScenarioLoadResult.Unreadable();
        }

        return DocumentIn(text, sizeBytes);
    }

    /// <summary>The document in a text already read, or what stopped it.</summary>
    /// <param name="text">The whole text of the file.</param>
    /// <param name="sizeBytes">The size of that file, for a refusal to name.</param>
    internal static ScenarioLoadResult DocumentIn(string text, long sizeBytes)
    {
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

    /// <summary>
    /// The whole file as text, or null when it carries more than the limit allows.
    /// </summary>
    /// <remarks>
    /// Reads one byte MORE than the limit and refuses the moment that byte arrives, so a
    /// file of any size at all is bounded by what this method will hold. The alternative -
    /// asking how big it is and then reading it - trusts an answer given before the read
    /// began.
    ///
    /// The stream is opened for reading and shared for reading and writing, so a scenario
    /// somebody has open in an editor still loads. Decoding is left to the same defaults
    /// the previous read used, byte order mark included.
    /// </remarks>
    private static string? ReadNoMoreThanTheLimit(string path)
    {
        const int ChunkBytes = 64 * 1024;

        using var file = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, ChunkBytes, FileOptions.SequentialScan);

        using var bounded = new MemoryStream();
        var chunk = new byte[ChunkBytes];

        while (true)
        {
            int read = file.Read(chunk, 0, chunk.Length);
            if (read <= 0)
            {
                break;
            }

            bounded.Write(chunk, 0, read);

            if (bounded.Length > ScenarioIntake.MaxSizeBytes)
            {
                return null;
            }
        }

        using var reader = new StreamReader(bounded, detectEncodingFromByteOrderMarks: true);
        bounded.Position = 0;
        return reader.ReadToEnd();
    }
}
