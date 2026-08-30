namespace Vpl.Core;

/// <summary>
/// Every way a run can end. This table is a public contract: other people's CI
/// branches on these numbers.
/// </summary>
/// <remarks>
/// Frozen as decision D22. The complete set exists from the first version on
/// purpose, because adding a code after release is a breaking change - a run that
/// ends with zero today would end with four tomorrow, and someone else's pipeline
/// would turn red without any change on their side.
///
/// The numbering has deliberate gaps so that related codes can be added inside a
/// band rather than appended at the end.
///
/// A code is a property of the error, carried from where the error is raised. It
/// is never selected by a switch at the entry point, because then every new
/// failure mode silently gets the generic code.
/// </remarks>
public enum ExitCode
{
    /// <summary>The run succeeded and no assertion failed. Warnings also end with this.</summary>
    Ok = 0,

    /// <summary>A tool failure that cannot be attributed anywhere else.</summary>
    Runtime = 1,

    /// <summary>Bad invocation syntax or an unknown flag.</summary>
    Usage = 2,

    /// <summary>The scenario is malformed: bad syntax, unknown fault or rule name.</summary>
    Config = 3,

    /// <summary>The scenario is well formed but cannot be carried out.</summary>
    Data = 4,

    /// <summary>Writing a report failed, or the tool lacks access to its own files.</summary>
    Io = 5,

    /// <summary>The file comes from a newer schema version than this binary understands.</summary>
    SchemaTooNew = 6,

    /// <summary>A rule raised to an assertion was broken. This is the domain code.</summary>
    AssertionFailed = 10,

    /// <summary>Nothing could be judged: missing rights, or an observation surface out of reach.</summary>
    NotEvaluable = 11,

    /// <summary>The fault could not be injected, so the run proved nothing.</summary>
    FaultNotInjected = 12,

    /// <summary>The chosen target is not a virtual device created by this tool.</summary>
    UnsafeTarget = 20,

    /// <summary>
    /// Something would start a program, the session is non-interactive and no explicit
    /// consent was given.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE WORDING USED TO SAY "a repro file", and that was narrower than the rule it
    /// carries. D19 wrote the five conditions for the repro file because that artifact
    /// travels between people; ADR-30 found that nothing said what protects a LOCAL
    /// launch profile, and extended them. The two decisions read like a pair and are
    /// not one.
    ///
    /// The meaning of the code is unchanged - consent was needed and could not be got -
    /// so this is a widening of when it fires, never a change to what it means. Widening
    /// a contract is safe, narrowing is not (rule 15 section 1).
    /// </remarks>
    LaunchRefused = 21,

    /// <summary>The input was refused before it was understood: over an explicit limit, or using a forbidden construct.</summary>
    /// <remarks>
    /// In the 20s because it is a refusal rather than a complaint about syntax. The
    /// tool has not read the file and is not saying it is wrong - it is saying it
    /// will not read it. That distinction matters to whoever holds the file: CONFIG
    /// means find the mistake, this means the file is outside what the tool accepts
    /// at all, and the repair is to shrink it or drop the construct.
    ///
    /// One code for every limit rather than one each. The command line rules put it
    /// plainly - a pipeline needs one bit and a person needs the detail - so which
    /// limit was crossed is carried by the message, and the group a pipeline can
    /// branch on stays the group.
    ///
    /// It also covers the template directory when that arrives, which is the same
    /// question asked of a different input, so the name says input rather than
    /// scenario.
    /// </remarks>
    InputRefused = 22,

    /// <summary>Interrupted by the user.</summary>
    Interrupted = 130,

    /// <summary>Terminated by the operating system.</summary>
    Terminated = 143,
}
