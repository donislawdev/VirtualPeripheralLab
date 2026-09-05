using Vpl.Core.Devices;

namespace Vpl.Core.Verdicts;

/// <summary>How sure the catalogue is that breaking a rule is a defect.</summary>
/// <remarks>
/// 🔴 THIS IS NOT THE SAME AXIS AS "warning or assertion", and the catalogue calls
/// confusing them its single most important finding. Consequence is chosen by the
/// USER, in the scenario. Certainty is chosen by US, when the rule is written. Folding
/// them into one flag produces false alarms, and false alarms kill trust in the whole
/// mechanism within a very short time.
/// </remarks>
public enum RuleCertainty
{
    /// <summary>Wrong whatever the application is doing. No sensible reason to behave so.</summary>
    Hard = 0,

    /// <summary>Sometimes wrong. There is a defensible arrangement in which it is correct.</summary>
    Soft = 1,
}

/// <summary>
/// One rule of the verdict catalogue, as data rather than as a branch.
/// </summary>
/// <remarks>
/// The catalogue is a public vocabulary: these names travel inside other people's
/// scenario files, so they are identifiers under D20 and may never be renamed. Holding
/// them as data keeps the list countable, comparable and testable without running any
/// of the judging.
/// </remarks>
public sealed record VerdictRule
{
    /// <summary>The catalogue name, kebab-case, public and permanent.</summary>
    public required string Name { get; init; }

    public required RuleCertainty Certainty { get; init; }

    /// <summary>
    /// The faults whose injection gives this rule something to judge. Empty means the
    /// rule works with no fault at all.
    /// </summary>
    /// <remarks>
    /// 🔴 EMPTY IS A REAL VALUE HERE, NOT A GAP. data-integrity judges whatever the
    /// medium holds, so it never has the status notApplicable - which is exactly what
    /// makes it the one rule able to find damage nobody went looking for.
    /// </remarks>
    public required IReadOnlyList<string> FedBy { get; init; }

    /// <summary>
    /// Whether judging this rule needs a threshold ADR-4 does not yet allow us to pick.
    /// </summary>
    /// <remarks>
    /// 🔴 A RULE THAT NEEDS ONE IS BLOCKED RATHER THAN JUDGED ON A GUESS - ADR-39.
    /// The catalogue's threshold column is proposals to be measured, and it says so.
    /// Judging on a proposal would give nine working rules and nine numbers taken from
    /// the ceiling, and a threshold set too low is the failure that teaches people to
    /// ignore every verdict including the true ones.
    /// </remarks>
    public required bool NeedsAThreshold { get; init; }

    /// <summary>
    /// Whether this rule judges with no fault at all, so it never has nothing to say.
    /// </summary>
    /// <remarks>
    /// 🔴 STATED RATHER THAN DERIVED FROM AN EMPTY FedBy, and the first version of this
    /// type made exactly that mistake. An empty list has two meanings that point in
    /// opposite directions: "nothing feeds this rule, it always applies" and "the faults
    /// that feed it are ones this version cannot inject, so it has nothing to judge".
    /// Deriving the flag reported handle-leak as UNJUDGEABLE on every run, when the
    /// truthful answer is that nothing gave it anything to judge - a hole where there
    /// was an ordinary healthy outcome.
    /// </remarks>
    public required bool AlwaysApplies { get; init; }
}

/// <summary>
/// The catalogue, in the order it is written down.
/// </summary>
/// <remarks>
/// 🔴 ALL NINE ARE HERE EVEN THOUGH ONLY ONE CAN BE JUDGED TODAY, and that is the
/// point rather than an oversight. A rule missing from this list is a rule the report
/// never mentions, and a fault with no judge produces data with no verdict - which the
/// catalogue names as the very thing this product exists not to be.
///
/// Every rule the tool cannot judge says so BY NAME and WITH A REASON. The version of
/// this code before ADR-39 reported one number, "9 blocked", which is true and useless:
/// it names no rule, gives no reason, and leaves the reader unable to tell whether to
/// fix their environment or wait for a release.
/// </remarks>
public static class VerdictRules
{
    public const string IgnoredError = "ignored-error";
    public const string RetryStorm = "retry-storm";
    public const string PartialFileLeft = "partial-file-left";
    public const string HandleLeak = "handle-leak";
    public const string NoUserMessage = "no-user-message";
    public const string TempLitter = "temp-litter";
    public const string UnflushedCompletion = "unflushed-completion";
    public const string UnverifiedRead = "unverified-read";
    public const string DataIntegrity = "data-integrity";

    /// <summary>The nine, in catalogue order.</summary>
    public static IReadOnlyList<VerdictRule> All { get; } =
    [
        new()
        {
            Name = IgnoredError,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [FaultNames.WriteError],
            NeedsAThreshold = true,
        },
        new()
        {
            Name = RetryStorm,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy = [FaultNames.WriteError],
            NeedsAThreshold = true,
        },
        new()
        {
            Name = PartialFileLeft,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [FaultNames.WriteError],
            NeedsAThreshold = true,
        },
        new()
        {
            // Fed by eject-request and abrupt-disconnect, neither of which this version
            // injects, so the list is empty of names this version knows. It is written
            // as a fed rule rather than an always-applying one because it IS one - the
            // difference decides between notApplicable and a real judgement later.
            Name = HandleLeak,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [],
            NeedsAThreshold = true,
        },
        new()
        {
            Name = NoUserMessage,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy = [FaultNames.WriteError],
            NeedsAThreshold = true,
        },
        new()
        {
            Name = TempLitter,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy = [FaultNames.WriteError, FaultNames.SilentCorruption],
            NeedsAThreshold = true,
        },
        new()
        {
            // Binary by construction: the flush either happened or it did not. The
            // catalogue records "threshold: none" for exactly this reason.
            Name = UnflushedCompletion,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [],
            NeedsAThreshold = false,
        },
        new()
        {
            Name = UnverifiedRead,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy = [FaultNames.SilentCorruption],
            NeedsAThreshold = true,
        },
        new()
        {
            // 🔴 THE ONLY RULE WITH NO THRESHOLD AND NO FEEDING FAULT. The checksum
            // matches or it does not, and it judges whatever the medium holds whether
            // or not anything was injected. That is what makes it acceptance criterion
            // 5 - the moment the tool stops replaying known faults and starts finding
            // unknown ones.
            Name = DataIntegrity,
            AlwaysApplies = true,
            Certainty = RuleCertainty.Hard,
            FedBy = [],
            NeedsAThreshold = false,
        },
    ];

    /// <summary>Finds a rule by its catalogue name.</summary>
    /// <remarks>
    /// Ordinal, because these are identifiers rather than prose. A culture aware
    /// comparison would make the meaning of somebody's scenario depend on the machine
    /// reading it, which D24 forbids outright.
    /// </remarks>
    public static VerdictRule? Find(string? name) =>
        All.FirstOrDefault(rule => string.Equals(rule.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The catalogue name closest to what somebody typed, for a refusal that helps.
    /// </summary>
    /// <remarks>
    /// The format asks for the NEAREST valid name rather than the list of allowed ones,
    /// because a typo is the commonest cause and a list of nine makes the reader do the
    /// comparing. Distance is plain edit distance over identifiers - no culture, no
    /// collation, nothing that could differ between machines.
    /// </remarks>
    public static string? NearestName(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return null;
        }

        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (VerdictRule rule in All)
        {
            int distance = EditDistance(typed, rule.Name);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = rule.Name;
            }
        }

        // Beyond this the "nearest" name is noise rather than a hint, and a wrong hint
        // sends somebody looking for a typo they did not make. Half the length of the
        // shorter string is generous enough for a slip and mean enough to refuse a
        // word that was never one of ours.
        int furthestWorthOffering = Math.Max(2, Math.Min(typed.Length, best?.Length ?? 0) / 2);

        return bestDistance <= furthestWorthOffering ? best : null;
    }

    private static int EditDistance(string one, string other)
    {
        int[,] cost = new int[one.Length + 1, other.Length + 1];

        for (int i = 0; i <= one.Length; i++)
        {
            cost[i, 0] = i;
        }

        for (int j = 0; j <= other.Length; j++)
        {
            cost[0, j] = j;
        }

        for (int i = 1; i <= one.Length; i++)
        {
            for (int j = 1; j <= other.Length; j++)
            {
                int substitution = one[i - 1] == other[j - 1] ? 0 : 1;
                cost[i, j] = Math.Min(
                    Math.Min(cost[i - 1, j] + 1, cost[i, j - 1] + 1),
                    cost[i - 1, j - 1] + substitution);
            }
        }

        return cost[one.Length, other.Length];
    }
}
