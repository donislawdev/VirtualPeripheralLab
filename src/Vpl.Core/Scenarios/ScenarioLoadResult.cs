namespace Vpl.Core.Scenarios;

/// <summary>Why loading a scenario stopped.</summary>
public enum ScenarioLoadFailure
{
    /// <summary>There is no file at that path.</summary>
    NotFound,

    /// <summary>The file is there and could not be read.</summary>
    Unreadable,

    /// <summary>Refused before being read - see the intake verdict.</summary>
    Refused,

    /// <summary>Read and could not be turned into a document - see the problem.</summary>
    NotParseable,

    /// <summary>A document, carrying a field a scenario may not have.</summary>
    ForbiddenField,

    /// <summary>A document whose declared contract version we cannot act on.</summary>
    /// <remarks>
    /// 🔴 COVERS TWO VERY DIFFERENT SITUATIONS ON PURPOSE, AND THE VERDICT TELLS THEM
    /// APART - ADR-52. A file with no version, or a version that is not one, is a file
    /// to repair and ends with the usual code for that. A file from a NEWER contract is
    /// not wrong at all: it is correct and we are old, and it has its own code so that
    /// somebody's pipeline can tell "fix your scenario" from "upgrade your tool".
    /// </remarks>
    SchemaRefused,

    /// <summary>A document whose meta block does not carry what the format requires.</summary>
    MetaRefused,

    /// <summary>
    /// A document with a top level section written as a node kind this version does not
    /// read - ADR-60.
    /// </summary>
    SectionsRefused,
}

/// <summary>
/// A scenario document, or the reason there is not one.
/// </summary>
/// <remarks>
/// The shape of what every surface gets back from loading a scenario, and the
/// reason it exists at all is a debt this project measured rather than guessed at.
/// The sequence from a path to a document - exists, size, read, intake, parse,
/// shape guard - lived THREE TIMES inside the command line adapter, once per
/// command, and the third copy was found by counting rather than by reading.
///
/// WHY THE RESULT IS HERE AND THE LOADING IS NOT. The exit codes are a public
/// contract, and a public contract does not live in an adapter. Which code a
/// failure carries is therefore decided here, once. Opening files and knowing which
/// library parses is the adapter's business, and rendering any of this into a
/// sentence belongs to whichever surface a person is looking at.
///
/// WHAT IT DELIBERATELY DOES NOT CARRY: a message. A screen and a command line say
/// different things about the same refusal, and a result type that carried English
/// prose would make one of them wrong.
/// </remarks>
public sealed record ScenarioLoadResult
{
    private ScenarioLoadResult()
    {
    }

    /// <summary>The document, when there is one.</summary>
    public DocumentNode? Document { get; private init; }

    /// <summary>What stopped it, when something did.</summary>
    public ScenarioLoadFailure? Failure { get; private init; }

    /// <summary>The intake verdict, when the failure was a refusal.</summary>
    public IntakeVerdict Intake { get; private init; }

    /// <summary>Where the reader stopped, when the failure was a parse.</summary>
    public ScenarioReadProblem? Problem { get; private init; }

    /// <summary>The field a scenario may not carry, when that was the failure.</summary>
    public string? OffendingField { get; private init; }

    /// <summary>The size of the file, when it was measured.</summary>
    public long SizeBytes { get; private init; }

    /// <summary>What the declared contract version came to, when it was read.</summary>
    public SchemaVersionResult? Schema { get; private init; }

    /// <summary>Every reason the meta block was refused, when it was.</summary>
    public IReadOnlyList<string> MetaRefusals { get; private init; } = [];

    /// <summary>Every section of the wrong node kind, when that was the failure.</summary>
    public IReadOnlyList<string> SectionRefusals { get; private init; } = [];

    /// <summary>What the scenario says about itself, when it loaded.</summary>
    /// <remarks>
    /// 🔴 CARRIED OUT OF THE LOAD RATHER THAN READ AGAIN BY EACH SURFACE, and the reason
    /// is the one this whole type was created for: the sequence from a path to a document
    /// lived three times and a check added to it got added twice. The seed is the input
    /// the determinism contract stands on, so a surface that forgot to read it would
    /// report a run nobody can reproduce.
    /// </remarks>
    public ScenarioMeta? Meta { get; private init; }

    /// <summary>Whether a document came back.</summary>
    public bool IsLoaded => this.Document is not null;

    /// <summary>The code the process ends with when this result is the answer.</summary>
    /// <remarks>
    /// Decided here rather than at each call site, because a code chosen per command
    /// is a code that drifts per command - and these are the numbers other people's
    /// pipelines branch on.
    /// </remarks>
    public ExitCode ExitCode => this.Failure switch
    {
        null => Vpl.Core.ExitCode.Ok,
        ScenarioLoadFailure.NotFound => Vpl.Core.ExitCode.Config,
        ScenarioLoadFailure.Unreadable => Vpl.Core.ExitCode.Io,

        // The twenties, because this is a refusal rather than a complaint about
        // syntax: the tool has not read the file and is not saying it is wrong.
        ScenarioLoadFailure.Refused => Vpl.Core.ExitCode.InputRefused,
        ScenarioLoadFailure.NotParseable => Vpl.Core.ExitCode.Config,
        ScenarioLoadFailure.ForbiddenField => Vpl.Core.ExitCode.Config,

        // 🔴 THE ONE PLACE THE SIX EVER COMES FROM - ADR-52. Until 2026-09-08 this code
        // stood in the enum, was printed in the help table as a value the tool can
        // return, and nothing anywhere returned it. A promise in a table with no
        // mechanism behind it is what inviolable rule 16 calls worse than its absence.
        ScenarioLoadFailure.SchemaRefused =>
            this.Schema?.Verdict == SchemaVersionVerdict.TooNew
                ? Vpl.Core.ExitCode.SchemaTooNew
                : Vpl.Core.ExitCode.Config,

        ScenarioLoadFailure.MetaRefused => Vpl.Core.ExitCode.Config,
        ScenarioLoadFailure.SectionsRefused => Vpl.Core.ExitCode.Config,
        _ => Vpl.Core.ExitCode.Runtime,
    };

    /// <summary>A document, without the parts only a scenario has.</summary>
    /// <remarks>
    /// Used by the path a launch profile takes, which is a document and is not a
    /// scenario - it has no meta block and no schema version, and asking it for either
    /// would make profiles impossible (ADR-31).
    /// </remarks>
    public static ScenarioLoadResult Loaded(DocumentNode document) =>
        new() { Document = document };

    /// <summary>A scenario: a document that also said what it is and how old it is.</summary>
    public static ScenarioLoadResult Loaded(DocumentNode document, ScenarioMeta meta) =>
        new() { Document = document, Meta = meta };

    public static ScenarioLoadResult NotFound() =>
        new() { Failure = ScenarioLoadFailure.NotFound };

    public static ScenarioLoadResult Unreadable() =>
        new() { Failure = ScenarioLoadFailure.Unreadable };

    public static ScenarioLoadResult Refused(IntakeVerdict verdict, long sizeBytes) =>
        new() { Failure = ScenarioLoadFailure.Refused, Intake = verdict, SizeBytes = sizeBytes };

    public static ScenarioLoadResult NotParseable(ScenarioReadProblem problem) =>
        new() { Failure = ScenarioLoadFailure.NotParseable, Problem = problem };

    public static ScenarioLoadResult ForbiddenField(string field) =>
        new() { Failure = ScenarioLoadFailure.ForbiddenField, OffendingField = field };

    public static ScenarioLoadResult SchemaRefused(SchemaVersionResult schema) =>
        new() { Failure = ScenarioLoadFailure.SchemaRefused, Schema = schema };

    public static ScenarioLoadResult MetaRefused(IReadOnlyList<string> refusalKeys) =>
        new() { Failure = ScenarioLoadFailure.MetaRefused, MetaRefusals = refusalKeys };

    public static ScenarioLoadResult SectionsRefused(IReadOnlyList<string> refusalKeys) =>
        new() { Failure = ScenarioLoadFailure.SectionsRefused, SectionRefusals = refusalKeys };
}
