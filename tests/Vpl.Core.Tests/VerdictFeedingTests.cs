using Vpl.Core.Devices;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// Holds which rules each fault this version injects gives something to judge.
/// </summary>
/// <remarks>
/// 🔴 THE TABLE BELOW IS THE CATALOGUE, COPIED BY HAND ON PURPOSE. The catalogue lives
/// outside the repository and no test may read it, so its "fed by" field is written out
/// here turned around - fault to rules - and narrowed to the faults FaultNames resolves.
/// The lists in code stood still while three faults were delivered after them, and
/// nothing noticed: a rule with no mechanism read as a rule with nothing to judge, which
/// is the ordinary healthy outcome (OBS-101).
///
/// The assertions go through the judgement rather than through the lists, because the
/// judgement is the only thing that reads them. A list that matched the table and was
/// ignored by the judge would be the same hole with a green test above it.
/// </remarks>
public sealed class VerdictFeedingTests
{
    private static readonly string[] NothingRaised = [];

    /// <summary>The catalogue's "fed by", per fault this version injects.</summary>
    private static readonly Dictionary<string, string[]> Feeds = new(StringComparer.Ordinal)
    {
        [FaultNames.WriteError] =
        [
            VerdictRules.IgnoredError,
            VerdictRules.RetryStorm,
            VerdictRules.PartialFileLeft,
            VerdictRules.NoUserMessage,
            VerdictRules.TempLitter,
        ],
        [FaultNames.SilentCorruption] = [VerdictRules.TempLitter, VerdictRules.UnverifiedRead],
        [FaultNames.WriteProtect] =
        [
            VerdictRules.IgnoredError,
            VerdictRules.NoUserMessage,
            VerdictRules.TempLitter,
        ],
        [FaultNames.Latency] = [VerdictRules.TempLitter],
        [FaultNames.UnflushedWriteCache] =
        [
            VerdictRules.PartialFileLeft,
            VerdictRules.TempLitter,
            VerdictRules.UnflushedCompletion,
        ],

        // Named in the fields of ignored-error and partial-file-left, and fed by the two
        // collective ones as well: it hands the application ERROR_DISK_FULL (catalogue 3k),
        // so it is a fault that returns an error, and every fault feeds temp-litter.
        [FaultNames.NoSpace] =
        [
            VerdictRules.IgnoredError,
            VerdictRules.PartialFileLeft,
            VerdictRules.NoUserMessage,
            VerdictRules.TempLitter,
        ],

        // Named in the fields of ignored-error, partial-file-left and handle-leak, and an error the
        // application gets, so the two collective ones as well (ADR-76).
        [FaultNames.AbruptDisconnect] =
        [
            VerdictRules.IgnoredError,
            VerdictRules.PartialFileLeft,
            VerdictRules.HandleLeak,
            VerdictRules.NoUserMessage,
            VerdictRules.TempLitter,
        ],
    };

    [Fact]
    public void EveryFaultThisVersionInjectsHasARowInTheTable()
    {
        // 🔴 THE SIXTH FAULT IS WHAT THIS IS FOR. A fault added to FaultKind and given a
        // name gets judged by nothing until somebody remembers these lists, and that is
        // exactly how three faults went unjudged. Every row has to be a fault this version
        // resolves, and every fault it resolves has to have a row.
        var rowKinds = new List<FaultKind>();

        foreach (string name in Feeds.Keys)
        {
            Assert.True(FaultNames.TryResolve(name, out FaultKind kind), $"{name} is not a fault this version injects.");
            rowKinds.Add(kind);
        }

        FaultKind[] injectable = [.. Enum.GetValues<FaultKind>().Where(kind => kind != FaultKind.None)];
        FaultKind[] withoutRow = [.. injectable.Except(rowKinds)];

        Assert.True(withoutRow.Length == 0, "Faults with no row: " + string.Join(", ", withoutRow));
        Assert.Equal(injectable.Length, rowKinds.Count);
    }

    [Fact]
    public void AProvokedFaultFeedsExactlyTheRulesTheCatalogueGivesIt()
    {
        // Both directions in one sweep. A rule the table gives a fault must have
        // something to say about it, and a rule the table does not give it must say
        // there was nothing to judge - a list naming a foreign fault would otherwise
        // report every run of that fault as a hole.
        var wrong = new List<string>();

        foreach ((string fault, string[] fed) in Feeds)
        {
            foreach (Verdict verdict in VerdictJudgement.Judge(RecordedRun.WithFaults(fault), NothingRaised))
            {
                VerdictRule rule = VerdictRules.All.Single(each => each.Name == verdict.RuleName);
                bool owesAVerdict = rule.AlwaysApplies || fed.Contains(verdict.RuleName, StringComparer.Ordinal);
                bool saidNothingToJudge = verdict.Status == VerdictStatus.NotApplicable;

                if (owesAVerdict == saidNothingToJudge)
                {
                    wrong.Add($"{fault} -> {verdict.RuleName}: {verdict.Status} ({verdict.ReasonKey})");
                }
            }
        }

        Assert.True(wrong.Count == 0, "Rules fed wrongly:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// 🔴 EVERY STEP FEEDS ITS RULES, NOT ONLY THE LAST ONE (OBS-104). A timeline of a refused write and then
    /// corrupted reads used to be judged as though only the corruption had happened, and the rules
    /// about the refusal said there was nothing to judge.
    /// </summary>
    [Fact]
    public void AStepThatIsNoLongerInForceStillFeedsItsRules()
    {
        IReadOnlyList<Verdict> verdicts = VerdictJudgement.Judge(
            RecordedRun.WithFaults(FaultNames.WriteError, FaultNames.SilentCorruption), NothingRaised);

        string[] nothingToJudge =
        [
            .. verdicts.Where(verdict => verdict.Status == VerdictStatus.NotApplicable).Select(verdict => verdict.RuleName),
        ];

        Assert.Equal([VerdictRules.HandleLeak, VerdictRules.UnflushedCompletion], nothingToJudge);
    }

    /// <summary>
    /// A rule with no threshold must have a judge of its own, or it would tell a person to wait for a
    /// number nobody is going to measure.
    /// </summary>
    [Fact]
    public void OnlyARuleThatNeedsAThresholdSaysItIsWaitingForOne()
    {
        VerdictInput everyFault = RecordedRun.WithFaults([.. Feeds.Keys]);

        string[] waiting =
        [
            .. VerdictJudgement.Judge(everyFault, NothingRaised)
                .Where(verdict => verdict.ReasonKey == VerdictReasons.ThresholdNotMeasured)
                .Select(verdict => verdict.RuleName),
        ];

        Assert.NotEmpty(waiting);
        Assert.All(waiting, name => Assert.True(VerdictRules.Find(name)!.NeedsAThreshold, name));
    }
}
