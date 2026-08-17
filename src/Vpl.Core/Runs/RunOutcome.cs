namespace Vpl.Core.Runs;

/// <summary>
/// Everything a finished run has to say about itself, before any of it is turned
/// into one number or one sentence.
/// </summary>
/// <remarks>
/// Every category is carried separately and none of them is folded into another.
/// The exit code has to collapse all of this into a single value, because
/// continuous integration needs one bit - but the collapse happens once, in one
/// place, and never destroys what it collapsed. A summary that named only the
/// most dramatic category would give the reader a true sentence and a false
/// picture of scope.
/// </remarks>
public sealed record RunOutcome
{
    /// <summary>How many faults the scenario asked for.</summary>
    public required int FaultsRequested { get; init; }

    /// <summary>How many were actually injected. Fewer means the run proved less than it looks.</summary>
    public required int FaultsInjected { get; init; }

    /// <summary>Rules that were raised to assertions and broke.</summary>
    public required int AssertionsFailed { get; init; }

    /// <summary>Rules that could not be judged at all.</summary>
    public required int RulesBlocked { get; init; }

    /// <summary>Rules that were judged and passed.</summary>
    public required int RulesPassed { get; init; }

    /// <summary>
    /// Set when the run stopped because a target was refused on safety grounds.
    /// Nothing else matters once this is present.
    /// </summary>
    public ExitCode? SecurityRefusal { get; init; }

    /// <summary>Set when the tool itself failed, as opposed to the application under test.</summary>
    public ExitCode? ToolFailure { get; init; }

    /// <summary>True when at least one requested fault never reached the device.</summary>
    public bool AnyFaultMissing => FaultsInjected < FaultsRequested;

    /// <summary>
    /// True when the run left something unexamined. Reported separately from failure
    /// on purpose, because the two call for different repairs: fix the environment
    /// rather than fix the application.
    /// </summary>
    public bool AnythingUnexamined => AnyFaultMissing || RulesBlocked > 0;
}
