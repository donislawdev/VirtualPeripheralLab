namespace Vpl.Core.Scenarios;

/// <summary>Why a scenario text could not be turned into a document.</summary>
public enum ScenarioReadProblemKind
{
    /// <summary>The text is not valid YAML.</summary>
    Malformed,

    /// <summary>
    /// The text is valid YAML and carries a key this tool cannot represent.
    /// </summary>
    /// <remarks>
    /// A key that is not a scalar - a sequence or a mapping used as a key. The
    /// scenario format has no such thing, and the reader used to give every one of
    /// them the empty name instead, so two structurally different keys arrived as two
    /// fields called the same thing. That is a document unfaithful to the file, which
    /// is the one thing the reader exists not to produce.
    ///
    /// Separate from Malformed because the repair is different and the sentence a
    /// person needs is different. Nothing is wrong with their YAML.
    /// </remarks>
    UnsupportedKey,

    /// <summary>The text carries more than one YAML document.</summary>
    /// <remarks>
    /// A scenario is one document. YAML lets a file hold several, separated by ---,
    /// and until 2026-08-23 the reader took the FIRST and said nothing about the rest.
    /// Measured: a file whose second document asked for a different device was read as
    /// the first one, reported as a success, and the second half never mentioned. That
    /// is inviolable rule 1 - a run that did less than it promised has to say so.
    ///
    /// Refusing rather than warning, because a warning ends in exit code zero by
    /// decision, and a pipeline that sees zero has been told the whole file was used.
    /// </remarks>
    MultipleDocuments,
}

/// <summary>Where the reader stopped, and why.</summary>
/// <remarks>
/// Carried out of the reader rather than collapsed into a null, because a diagnostic
/// tool that answers "this file is not valid YAML" and nothing else has thrown away
/// what it already knew. The parser reports a line and a column for every failure -
/// measured on four kinds of malformed input, all four carried both.
///
/// WHAT IS DELIBERATELY NOT CARRIED: the parser's own message. It is the dependency's
/// English prose, and the tool's own text is written here rather than forwarded from
/// a library whose wording is outside this project's control. The cost is real and is
/// worth naming: on a duplicate key the parser says which key, and a line and column
/// is less than that.
/// </remarks>
public sealed record ScenarioReadProblem
{
    public required ScenarioReadProblemKind Kind { get; init; }

    /// <summary>One based line. Zero when the parser gave no position.</summary>
    public required long Line { get; init; }

    /// <summary>One based column. Zero when the parser gave no position.</summary>
    public required long Column { get; init; }
}
