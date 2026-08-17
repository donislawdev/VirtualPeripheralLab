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

    /// <summary>A repro file carries a command, the session is non-interactive and no explicit consent was given.</summary>
    LaunchRefused = 21,

    /// <summary>Interrupted by the user.</summary>
    Interrupted = 130,

    /// <summary>Terminated by the operating system.</summary>
    Terminated = 143,
}
