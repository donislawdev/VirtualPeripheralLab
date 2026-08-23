namespace Vpl.Core.Scenarios;

/// <summary>Why a scenario file was refused before it was understood.</summary>
/// <remarks>
/// One value per limit, even though every one of them ends in the same exit code.
/// The code is what another team's pipeline branches on and one bit is all it needs,
/// while the person holding the file needs to be told which limit they crossed - a
/// distinction the command line rules already draw, and the reason this is an enum
/// here rather than three codes in the table.
/// </remarks>
public enum IntakeVerdict
{
    /// <summary>The file may be read.</summary>
    Accepted,

    /// <summary>Larger than the tool will read at all.</summary>
    TooLarge,

    /// <summary>Nested deeper than the tool will walk.</summary>
    TooDeep,

    /// <summary>Carries an anchor. Forbidden by D23.</summary>
    UsesAnchor,

    /// <summary>Carries an alias. Forbidden by D23, and the amplification comes from here.</summary>
    UsesAlias,

    /// <summary>Carries an explicit type tag. Forbidden by D23.</summary>
    UsesTypeTag,
}

/// <summary>What was measured about a scenario file before parsing it.</summary>
/// <remarks>
/// Facts only, no judgement - the adapter that can read YAML fills this in and the
/// core decides. That split is the layering rule rather than ceremony: the limits
/// are part of a public contract, and a public contract does not live in an adapter.
///
/// <see cref="WalkWasCutShort"/> is required rather than inferred because everything
/// else in this record depends on it. A walk that stopped early has counted only
/// what it reached, so a zero in <see cref="Anchors"/> means "none so far" and not
/// "none in the file".
///
/// The verdict deliberately does not branch on that flag, and it is worth saying so
/// rather than leaving it to look like an oversight. A walk stops early for exactly
/// two reasons: it hit the depth it must not exceed, which the verdict reads from
/// the depth itself, or the text stopped being parseable, which the reader refuses a
/// moment later on its own. The flag is here so that a caller can tell a lower bound
/// from a total, and so that a test can prove the walk really did stop early instead
/// of quietly walking a hostile file to the end.
/// </remarks>
public sealed record ScenarioIntakeFacts
{
    /// <summary>The deepest nesting reached before the walk stopped.</summary>
    public required int MaxDepth { get; init; }

    /// <summary>Anchors seen so far.</summary>
    public required int Anchors { get; init; }

    /// <summary>Aliases seen so far.</summary>
    public required int Aliases { get; init; }

    /// <summary>Explicit type tags seen so far.</summary>
    public required int TypeTags { get; init; }

    /// <summary>Whether the walk stopped before the end of the file.</summary>
    public required bool WalkWasCutShort { get; init; }
}

/// <summary>
/// Decides whether a scenario file may be read at all.
/// </summary>
/// <remarks>
/// In the glossary, scenarioIntake. This executes D23, which closed on 2026-08-16
/// with "YAML, forbidding anchors, aliases and type tags, with size and depth limits
/// checked BEFORE parsing" - and which nothing implemented until 2026-08-23. The
/// format contract described all of it in the present tense in the meantime.
///
/// NOT THE SHAPE GUARD, and putting a limit in the wrong one has a measured cost.
/// ScenarioShapeGuard asks what a file SAYS and walks a built tree, so by definition
/// it runs after the file has already cost whatever it costs. This asks whether the
/// file may be read, and is answered from the parser's event stream, where an alias
/// is one event rather than a subtree. Measured on 2026-08-23: an alias bomb of 224
/// characters is 116 505 nodes in a tree and 62 events in the stream.
///
/// WHY DEPTH IS DECIDED BEFORE THE CONSTRUCTS, which looks arbitrary and is not. The
/// walk stops at the first depth it must not exceed, because walking a hostile file
/// to the end is the cost being avoided - measured, 21 772 ms against 12 ms for the
/// same file. Everything counted after that point was never reached, so the other
/// numbers are lower bounds and cannot refuse anything on their own.
/// </remarks>
public static class ScenarioIntake
{
    /// <summary>The largest scenario file the tool will read.</summary>
    /// <remarks>
    /// The scenario shipped with the project is 713 bytes, so this is roughly 1470
    /// times the only real example that exists. Generous on purpose: a limit that
    /// refuses a file somebody legitimately wrote costs more than one that lets a
    /// large file through, because the depth limit below is what actually bounds the
    /// work. Measured 2026-08-23: a 1 MB file that is wide rather than deep reads in
    /// 346 ms and builds its tree, which is why no separate node count limit exists -
    /// forbidding aliases removes amplification at the source, and without it the
    /// tree is linear in the size this constant already bounds.
    /// </remarks>
    public const long MaxSizeBytes = 1024L * 1024L;

    /// <summary>The deepest nesting the tool will walk.</summary>
    /// <remarks>
    /// The scenario shipped with the project reaches depth 5, measured on the parser's
    /// events rather than counted from indentation. This is roughly six times that.
    ///
    /// It also keeps every recursive walk downstream inside a depth nothing can
    /// overflow. ScenarioShapeGuard recurses over the document and so does the
    /// reader that builds it, and neither carries a limit of its own - they do not
    /// need one while nothing reaches them without passing here first. That ordering
    /// is load bearing and is the reason this check cannot be moved later.
    /// </remarks>
    public const int MaxDepth = 32;

    /// <summary>Whether a file of this size may be read at all.</summary>
    /// <remarks>
    /// SEPARATE FROM THE VERDICT BELOW, and a surviving mutant is what forced the
    /// split rather than taste. Until 2026-08-23 the size was carried in the facts and
    /// judged alongside them, which meant the limit was answered TWICE: once early,
    /// before the file was read, and again afterwards. Deleting the early one - the
    /// only one that stops a file entering memory - changed nothing anybody could
    /// observe, because the late one still refused. The mutation registry reported the
    /// mutant as surviving, which is exactly what a check nothing depends on looks
    /// like.
    ///
    /// Split this way, the size is answered where it is known - from the directory
    /// entry, before reading - and the facts below describe only what the walk saw.
    /// Removing the early call now lets an oversized file through, and several tests
    /// say so.
    /// </remarks>
    public static IntakeVerdict InspectSize(long sizeBytes) =>
        sizeBytes > MaxSizeBytes ? IntakeVerdict.TooLarge : IntakeVerdict.Accepted;

    /// <summary>Whether a file the walk saw this much of may be read.</summary>
    public static IntakeVerdict Inspect(ScenarioIntakeFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        // Depth before the construct checks, and the remarks above say why: a walk that
        // was cut short counted only what it reached.
        if (facts.MaxDepth > MaxDepth)
        {
            return IntakeVerdict.TooDeep;
        }

        if (facts.Aliases > 0)
        {
            return IntakeVerdict.UsesAlias;
        }

        if (facts.Anchors > 0)
        {
            return IntakeVerdict.UsesAnchor;
        }

        if (facts.TypeTags > 0)
        {
            return IntakeVerdict.UsesTypeTag;
        }

        return IntakeVerdict.Accepted;
    }
}
