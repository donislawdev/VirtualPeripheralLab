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
    ///
    /// ⚠️ A FAULT MISSING FROM THIS LIST LOOKS LIKE A HEALTHY RUN. Three faults were
    /// delivered after these lists were written and none of them was added, so a rule
    /// with no mechanism said there was nothing to judge (OBS-101). The catalogue's "fed
    /// by" field is the source, and a table in the tests holds every fault this version
    /// injects against it - a fault added without a row turns that table red.
    /// </remarks>
    public required IReadOnlyList<string> FedBy { get; init; }

    /// <summary>Whether this fault gives the rule something to judge.</summary>
    public bool IsFedBy(string? fault) => fault is not null && FedBy.Contains(fault, StringComparer.Ordinal);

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
/// 🔴 ALL NINE ARE HERE EVEN THOUGH ONLY TWO CAN BE JUDGED TODAY, and that is the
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
            FedBy =
            [
                FaultNames.WriteError,
                FaultNames.WriteProtect,
                FaultNames.NoSpace,
                FaultNames.AbruptDisconnect,
            ],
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
            FedBy =
            [
                FaultNames.WriteError,
                FaultNames.UnflushedWriteCache,
                FaultNames.NoSpace,
                FaultNames.AbruptDisconnect,
            ],
            NeedsAThreshold = true,
        },
        new()
        {
            // Fed by eject-request as well, which this version does not inject.
            Name = HandleLeak,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [FaultNames.AbruptDisconnect],
            NeedsAThreshold = true,
        },
        new()
        {
            // Every fault that hands the application an error. silent-corruption,
            // latency and unflushed-write-cache let every operation succeed, so they
            // give this rule nothing to notice the absence of a message about.
            Name = NoUserMessage,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy =
            [
                FaultNames.WriteError,
                FaultNames.WriteProtect,
                FaultNames.NoSpace,
                FaultNames.AbruptDisconnect,
            ],
            NeedsAThreshold = true,
        },
        new()
        {
            // Every fault, the catalogue says, and that includes the ones that report no
            // error: an application can leave its temporary files behind after a slow
            // medium as easily as after a refusing one.
            Name = TempLitter,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Soft,
            FedBy =
            [
                FaultNames.WriteError,
                FaultNames.SilentCorruption,
                FaultNames.WriteProtect,
                FaultNames.Latency,
                FaultNames.UnflushedWriteCache,
                FaultNames.NoSpace,
                FaultNames.AbruptDisconnect,
            ],
            NeedsAThreshold = true,
        },
        new()
        {
            // Binary by construction: the flush either happened or it did not. The
            // catalogue records "threshold: none" for exactly this reason. It is the
            // rule unflushed-write-cache exists for (ADR-56), judged on what the
            // input-output monitor saw since ADR-71.
            Name = UnflushedCompletion,
            AlwaysApplies = false,
            Certainty = RuleCertainty.Hard,
            FedBy = [FaultNames.UnflushedWriteCache],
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
            // 🔴 THE ONLY RULE WITH NO THRESHOLD AND NO FEEDING FAULT. A file the application
            // saved is still there, whole, after the device is plugged in again, or it is not
            // (ADR-75), and that is judged whether or not anything was injected. It is what
            // makes it acceptance criterion 5 - the moment the tool stops replaying known
            // faults and starts finding unknown ones.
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

    /// <summary>The longest typed name that can still be offered a nearest rule.</summary>
    /// <remarks>
    /// 🔴 WORKED OUT FROM THE CATALOGUE, NOT WRITTEN DOWN, and exact rather than generous.
    /// A hint needs a distance of at most half the shorter name (two at the least), and an
    /// edit distance is never smaller than the difference in length - so a name longer than
    /// every rule name plus that half can never be offered one. Measured 2026-11-03 (W19,
    /// R15): 30 characters for today's catalogue, and a name of a million characters spent
    /// 404 ms and 544 MB building the table that proved it.
    ///
    /// Declared after All on purpose: static fields are set in the order they are written,
    /// and this one reads the catalogue.
    /// </remarks>
    private static int LongestHintableLength { get; } =
        All.Max(rule => rule.Name.Length + Math.Max(2, rule.Name.Length / 2));

    /// <summary>
    /// The catalogue name closest to what somebody typed, for a refusal that helps.
    /// </summary>
    /// <remarks>
    /// The format asks for the NEAREST valid name rather than the list of allowed ones,
    /// because a typo is the commonest cause and a list of nine makes the reader do the
    /// comparing. Distance is plain edit distance over identifiers - no culture, no
    /// collation, nothing that could differ between machines.
    ///
    /// The scenario file is the only limit on how long a typed name is, and it allows a
    /// mebibyte. Anything past <see cref="LongestHintableLength"/> is answered without being
    /// compared, which changes no answer - only what an answer of nothing costs.
    /// </remarks>
    public static string? NearestName(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed) || typed.Length > LongestHintableLength)
        {
            return null;
        }

        string? best = null;
        int bestDistance = int.MaxValue;

        foreach (string name in All.Select(rule => rule.Name))
        {
            int distance = EditDistance(typed, name);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = name;
            }
        }

        // Beyond this the "nearest" name is noise rather than a hint, and a wrong hint
        // sends somebody looking for a typo they did not make. Half the length of the
        // shorter string is generous enough for a slip and mean enough to refuse a
        // word that was never one of ours.
        int furthestWorthOffering = Math.Max(2, Math.Min(typed.Length, best?.Length ?? 0) / 2);

        return bestDistance <= furthestWorthOffering ? best : null;
    }

    /// <summary>Plain edit distance between what was typed and one rule name.</summary>
    /// <remarks>
    /// TWO ROWS ON THE STACK RATHER THAN THE WHOLE TABLE ON THE HEAP. Each row is built from
    /// the one before it and nothing older is read again. The rows are as long as the rule
    /// name, which comes from the catalogue and is short, so they fit on the stack whatever
    /// was typed. Measured 2026-11-03 (W19, R15): the full table cost 535 MB of allocation
    /// for 31 000 names of 30 characters, which is what a mebibyte file can hold.
    /// </remarks>
    private static int EditDistance(string typed, string ruleName)
    {
        Span<int> previous = stackalloc int[ruleName.Length + 1];
        Span<int> current = stackalloc int[ruleName.Length + 1];

        for (int j = 0; j <= ruleName.Length; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= typed.Length; i++)
        {
            current[0] = i;

            for (int j = 1; j <= ruleName.Length; j++)
            {
                int substitution = typed[i - 1] == ruleName[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(previous[j] + 1, current[j - 1] + 1),
                    previous[j - 1] + substitution);
            }

            Span<int> finished = current;
            current = previous;
            previous = finished;
        }

        return previous[ruleName.Length];
    }
}
