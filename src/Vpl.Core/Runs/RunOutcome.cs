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
    /// <remarks>
    /// A SUBSET of <see cref="RulesFailed"/>, never the whole of it. D5 makes warning the
    /// default, so a rule can break without stopping anybody's pipeline, and this counts
    /// only the ones somebody deliberately raised.
    /// </remarks>
    public required int AssertionsFailed { get; init; }

    /// <summary>Rules that were judged and broke, whether or not they were raised.</summary>
    /// <remarks>
    /// 🔴 WITHOUT THIS, A BROKEN RULE NOBODY RAISED IS COUNTED NOWHERE - and that is the
    /// DEFAULT case, not an edge one. D5 says no rule is an assertion until a scenario
    /// says so, so the ordinary first run reports its failures as warnings. Counting only
    /// the raised ones left the four counters adding up to the catalogue purely because
    /// nothing could fail yet, which is agreement by accident.
    ///
    /// It is the same shape OBS-10 recorded one level up: a category of outcome with no
    /// counter of its own, invisible until the day something lands in it.
    /// </remarks>
    public required int RulesFailed { get; init; }

    /// <summary>Rules that could not be judged at all.</summary>
    public required int RulesBlocked { get; init; }

    /// <summary>Rules that were judged and passed.</summary>
    public required int RulesPassed { get; init; }

    /// <summary>Rules that had nothing to judge, because no fault fed them.</summary>
    /// <remarks>
    /// 🔴 ITS OWN COUNTER, AND OBS-10 NAMED THIS REPAIR SITE BEFORE THE RULES EXISTED.
    /// Without it the four counters do not add up to the size of the catalogue, and a
    /// reader comparing them finds a gap with no name - which is worse than a number
    /// they can act on.
    ///
    /// ⚠️ IT IS NOT A COMPLAINT AND MUST NOT BE READ BESIDE RulesBlocked AS ONE. This
    /// says the run was fine and most of the catalogue simply had nothing to say about
    /// one injected fault. Blocked says something outside the application needs fixing.
    /// The two encode almost identically in several languages, which is why the glossary
    /// chose names that look nothing alike.
    /// </remarks>
    public required int RulesNotApplicable { get; init; }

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
