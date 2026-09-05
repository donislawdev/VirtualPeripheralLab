using System.Linq;
using System.Collections.Generic;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// Holds the rule that the counters account for every rule in the catalogue.
/// </summary>
/// <remarks>
/// 🔴 A CATEGORY OF OUTCOME WITH NO COUNTER IS INVISIBLE UNTIL THE DAY SOMETHING LANDS
/// IN IT, and this project has now met that shape twice. OBS-10 recorded it before any
/// rule existed: the skeleton reported all nine as blocked, which was correct while
/// nothing judged anything and would stop being correct at the first rule.
///
/// ⚠️ THE SECOND TIME WAS WORSE AND IT WAS MINE. Adding the verdict engine gave the
/// report counters for passed, blocked, not applicable and BROKEN ASSERTIONS - and a
/// rule that breaks without having been raised is none of those. D5 makes warning the
/// default, so that is the ORDINARY case rather than an edge one. The four counters
/// added up to nine only because nothing could fail yet: agreement by accident, which
/// looks exactly like agreement by design.
///
/// So the assertion below is arithmetic over evidence chosen to put a rule in every
/// category at once, rather than over whatever a quiet run happens to produce.
/// </remarks>
public sealed class RunOutcomeCoverageTests
{
    /// <summary>Builds the counters the command builds, from one set of verdicts.</summary>
    /// <remarks>
    /// Written out here rather than called, because the arithmetic lives in the command
    /// and the command needs a device to run. ⚠️ THAT IS A REAL LIMIT AND IT IS NAMED:
    /// this proves the categories are exhaustive, not that the command counts them that
    /// way. The two are kept in step by there being one obvious way to write it and by
    /// the mutation entry that reddens when it is written differently.
    /// </remarks>
    private static (int Passed, int Failed, int Blocked, int NotApplicable, int Assertions) Count(
        IReadOnlyList<Verdict> verdicts) =>
        (
            verdicts.Count(verdict => verdict.Status == VerdictStatus.Passed),
            verdicts.Count(verdict => verdict.Status == VerdictStatus.Failed),
            verdicts.Count(verdict => verdict.Status == VerdictStatus.Blocked),
            verdicts.Count(verdict => verdict.Status == VerdictStatus.NotApplicable),
            verdicts.Count(verdict => verdict.BrokeAnAssertion));

    [Fact]
    public void TheFourOutcomesAccountForEveryRuleInTheCatalogue()
    {
        foreach (FaultProof proof in EvidenceCoveringEveryCategory())
        {
            var counts = Count(VerdictJudgement.Judge(proof, [VerdictRules.DataIntegrity]));
            int accounted = counts.Passed + counts.Failed + counts.Blocked + counts.NotApplicable;

            Assert.True(
                accounted == VerdictRules.All.Count,
                $"{accounted} rules accounted for out of {VerdictRules.All.Count}. "
                + $"passed {counts.Passed}, failed {counts.Failed}, blocked {counts.Blocked}, "
                + $"not applicable {counts.NotApplicable}.");
        }
    }

    [Fact]
    public void ABrokenAssertionIsAlwaysAlsoABrokenRule()
    {
        // The containment that keeps the two failure counters honest. If a run could
        // report more broken assertions than broken rules, one of the two would be
        // measuring something other than what its name says.
        foreach (FaultProof proof in EvidenceCoveringEveryCategory())
        {
            var counts = Count(VerdictJudgement.Judge(
                proof, [.. VerdictRules.All.Select(rule => rule.Name)]));

            Assert.True(
                counts.Assertions <= counts.Failed,
                $"{counts.Assertions} broken assertions against {counts.Failed} broken rules.");
        }
    }

    [Fact]
    public void TheEvidenceUsedHerePutsARuleInEveryCategory()
    {
        // 🔴 THE FLOOR, AND THE WHOLE REASON THE FIRST HOLE WENT UNSEEN. Arithmetic over
        // a quiet run adds up whatever the counters happen to cover, because the empty
        // categories cannot disagree. This asserts the evidence above really does land a
        // rule in each of the four, so the sum is tested rather than assumed.
        var seen = new HashSet<VerdictStatus>();

        foreach (FaultProof proof in EvidenceCoveringEveryCategory())
        {
            foreach (Verdict verdict in VerdictJudgement.Judge(proof, [VerdictRules.DataIntegrity]))
            {
                seen.Add(verdict.Status);
            }
        }

        foreach (VerdictStatus status in Enum.GetValues<VerdictStatus>())
        {
            Assert.True(seen.Contains(status), $"No evidence here produces {status}.");
        }
    }

    /// <summary>Recorded evidence chosen so that every outcome occurs at least once.</summary>
    private static IEnumerable<FaultProof> EvidenceCoveringEveryCategory()
    {
        // Nothing asked for: most of the catalogue has nothing to judge.
        yield return FaultProof.NothingAsked();

        // A fault that really bit, proven without reading: rules needing a threshold
        // become blocked, and data-integrity has no read to work from.
        yield return new FaultProof(
            FaultNames.WriteError, true, true, true, 5, 0, ReadPath.NotNeeded, 0, 0, 0);

        // Read straight from the device and clean: data-integrity passes.
        yield return new FaultProof(
            FaultNames.SilentCorruption, true, true, true, 0, 0, ReadPath.DeviceDirect, 0, 4096, 512);

        // Read straight from the device and different: data-integrity fails.
        yield return new FaultProof(
            FaultNames.SilentCorruption, true, true, true, 0, 0, ReadPath.DeviceDirect, 512, 4096, 512);
    }
}
