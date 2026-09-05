namespace Vpl.Core.Verdicts;

/// <summary>
/// What one rule concluded, and why.
/// </summary>
/// <remarks>
/// 🔴 THE REASON IS NOT DECORATION. A status on its own tells the reader that
/// something could not be judged and leaves them with no idea what to do about it -
/// wait for a release, grant a permission, or change their scenario. Those are three
/// different repairs and only the reason separates them.
///
/// The reason is a KEY rather than a sentence, for the same reason every other piece
/// of user facing text is: the interface is translated and the command line is English
/// by rule, so each surface renders the same finding in its own words.
/// </remarks>
public sealed record Verdict
{
    /// <summary>The catalogue name of the rule this is about.</summary>
    public required string RuleName { get; init; }

    public required VerdictStatus Status { get; init; }

    /// <summary>Why this status, as a message key.</summary>
    public required string ReasonKey { get; init; }

    /// <summary>
    /// Whether the scenario raised this rule to a hard assertion.
    /// </summary>
    /// <remarks>
    /// Carried on the verdict rather than looked up again when the exit code is
    /// decided. The two would then be two readings of the same list, and the report
    /// could say a rule was an assertion while the exit code disagreed.
    /// </remarks>
    public bool RaisedToAssertion { get; init; }

    /// <summary>
    /// What was measured, in the shape the reader needs to act on it. Empty when there
    /// was nothing to measure.
    /// </summary>
    /// <remarks>
    /// ⚠️ A HEURISTIC VERDICT WITHOUT ITS EVIDENCE IS AN ACCUSATION, and rule 14
    /// section 8a forbids exactly that. Everything here is a fact the tool observed,
    /// never a conclusion it drew.
    /// </remarks>
    public IReadOnlyList<VerdictEvidence> Evidence { get; init; } = [];

    /// <summary>True when this rule broke AND the scenario had raised it to an assertion.</summary>
    /// <remarks>
    /// 🔴 BOTH HALVES, AND D5 IS WHY. No rule is an assertion by default: a first run
    /// must not bury somebody in red, or they switch the tool off before it has said
    /// anything true. A broken rule that was never raised is a warning and ends in
    /// exit code 0.
    /// </remarks>
    public bool BrokeAnAssertion => Status == VerdictStatus.Failed && RaisedToAssertion;
}

/// <summary>One measured fact standing behind a verdict.</summary>
/// <remarks>
/// A name and a value rather than prose, so that a machine reader can act on it and a
/// person can read it. The name is an identifier and stays English on every surface,
/// exactly as fault names and scenario field names do.
/// </remarks>
public readonly record struct VerdictEvidence(string Name, string Value);
