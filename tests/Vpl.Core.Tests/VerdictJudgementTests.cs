using System.Linq;
using System.Collections.Generic;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>
/// Holds what the verdict engine concludes from recorded evidence.
/// </summary>
/// <remarks>
/// 🔴 THIS IS THE PAYOFF OF ARCHITECTURE SECTION 5, AND IT IS WORTH SAYING OUT LOUD.
/// Collecting evidence needs administrator rights, a real device and a machine this
/// suite is forbidden to create one on. Judging needs none of that - so every
/// conclusion the tool draws is tested here, against evidence written by hand, without
/// recreating a single pathology. Splitting the two is what makes a diagnostic tool
/// testable at all.
///
/// ⚠️ EVERY FaultProof BELOW IS A RECORDING, NOT A SIMULATION. Nothing here pretends to
/// be a device. These are the values a real run wrote down, in the shape it wrote them,
/// and the assertions are about what somebody should conclude from them.
/// </remarks>
public sealed class VerdictJudgementTests
{
    private static readonly string[] NothingRaised = [];

    /// <summary>A run that asked for nothing at all.</summary>
    private static FaultProof NothingAsked() => FaultProof.NothingAsked();

    /// <summary>A run whose fault really bit, proven the way that fault is proven.</summary>
    private static FaultProof Provoked(string faultName, ReadPath path, int differingBytes) =>
        new(faultName, true, true, true, 5, 0, path, differingBytes, 4096, 512);

    [Fact]
    public void EveryRuleOfTheCatalogueGetsExactlyOneVerdict()
    {
        // The floor under every other assertion here. A judgement that skipped rules
        // would let each test below pass by looking at a shorter list, and a report
        // missing a rule lets the reader assume it passed.
        IReadOnlyList<Verdict> verdicts = VerdictJudgement.Judge(NothingAsked(), NothingRaised);

        Assert.True(
            verdicts.Count == VerdictRules.All.Count,
            $"{verdicts.Count} verdicts for {VerdictRules.All.Count} rules.");

        string[] missing =
        [
            .. VerdictRules.All.Select(rule => rule.Name)
                .Except(verdicts.Select(verdict => verdict.RuleName), StringComparer.Ordinal)
        ];

        Assert.True(missing.Length == 0, "Rules with no verdict: " + string.Join(", ", missing));
    }

    [Fact]
    public void ARuleNothingFedSaysSoRatherThanClaimingItCouldNotJudge()
    {
        // 🔴 THE DISTINCTION ADR-39 EXISTS FOR. "There was nothing to judge" is an
        // ordinary healthy outcome on nearly every run; "I could not judge this" means
        // something outside the application needs fixing. They encode almost identically
        // and mean opposite things.
        Verdict verdict = Judge(NothingAsked(), VerdictRules.IgnoredError);

        Assert.Equal(VerdictStatus.NotApplicable, verdict.Status);
        Assert.Equal(VerdictReasons.NoFeedingFault, verdict.ReasonKey);
    }

    [Fact]
    public void AFaultThatWasArmedAndNeverBitFeedsNothing()
    {
        // ARMED IS NOT PROVOKED, and the report keeps them apart for the same reason.
        // A rule judged on a fault that never fired would be judging the application's
        // reaction to something that did not happen to it.
        var armedAndQuiet = new FaultProof(
            FaultNames.WriteError, true, Armed: true, Provoked: false,
            0, 0, ReadPath.NotNeeded, 0, 0, 0);

        Assert.Equal(VerdictStatus.NotApplicable, Judge(armedAndQuiet, VerdictRules.IgnoredError).Status);
    }

    [Fact]
    public void ARuleWhoseThresholdNobodyMeasuredIsBlockedRatherThanGuessedAt()
    {
        // 🔴 THE TEMPTING WRONG ANSWER IS TO JUDGE IT ANYWAY. The catalogue's threshold
        // column is proposals to be measured and says so; ADR-4 is open because the only
        // honest way to pick one is to count warnings against a mature application. A
        // threshold set too low produces the avalanche that teaches people to ignore
        // every verdict, including the true ones.
        FaultProof bit = Provoked(FaultNames.WriteError, ReadPath.NotNeeded, 0);
        Verdict verdict = Judge(bit, VerdictRules.IgnoredError);

        Assert.Equal(VerdictStatus.Blocked, verdict.Status);
        Assert.Equal(VerdictReasons.ThresholdNotMeasured, verdict.ReasonKey);
    }

    [Fact]
    public void TheRuleBlockedByTheInterfaceQuestionSaysThatRatherThanTalkingAboutThresholds()
    {
        // no-user-message is blocked by ADR-3 and ADR-8 - there is no way to watch the
        // application's windows - and calling that a threshold problem would send the
        // reader to the wrong open question entirely.
        FaultProof bit = Provoked(FaultNames.WriteError, ReadPath.NotNeeded, 0);
        Verdict verdict = Judge(bit, VerdictRules.NoUserMessage);

        Assert.Equal(VerdictStatus.Blocked, verdict.Status);
        Assert.Equal(VerdictReasons.NoInterfaceObservation, verdict.ReasonKey);
    }

    [Fact]
    public void AMediumHoldingWhatWasWrittenToItPasses()
    {
        Verdict verdict = Judge(
            Provoked(FaultNames.SilentCorruption, ReadPath.DeviceDirect, differingBytes: 0),
            VerdictRules.DataIntegrity);

        Assert.Equal(VerdictStatus.Passed, verdict.Status);
        Assert.Equal(VerdictReasons.MediumMatchesWhatWasWritten, verdict.ReasonKey);
    }

    [Fact]
    public void AMediumReturningOtherBytesFails()
    {
        Verdict verdict = Judge(
            Provoked(FaultNames.SilentCorruption, ReadPath.DeviceDirect, differingBytes: 512),
            VerdictRules.DataIntegrity);

        Assert.Equal(VerdictStatus.Failed, verdict.Status);
        Assert.Equal(VerdictReasons.MediumDiffersFromWhatWasWritten, verdict.ReasonKey);

        // A heuristic verdict without its evidence is an accusation. These are the
        // numbers somebody needs to go and look at the medium themselves.
        Assert.Contains(verdict.Evidence, fact => fact.Name == "offset");
        Assert.Contains(verdict.Evidence, fact => fact.Name == "differingBytes" && fact.Value == "512");
    }

    [Fact]
    public void AReadTheCacheMayHaveAnsweredIsBlockedEvenWhenItLooksClean()
    {
        // 🔴 THE MEASURED ONE, AND THE REASON THIS PRODUCT HAS A ReadPath AT ALL. The
        // same content read two ways gave 0 differing bytes through the file system and
        // 8 by a raw sector read - the system masked a fault we injected ourselves.
        // A clean-looking result from such a route is exactly the shape that lies, so it
        // earns blocked and never "passed".
        Verdict verdict = Judge(
            Provoked(FaultNames.SilentCorruption, ReadPath.SystemBuffered, differingBytes: 0),
            VerdictRules.DataIntegrity);

        Assert.Equal(VerdictStatus.Blocked, verdict.Status);
        Assert.Equal(VerdictReasons.ReadMayHaveBeenCached, verdict.ReasonKey);
    }

    [Fact]
    public void AMissingReadIsBlockedRatherThanTakenAsAnIntactMedium()
    {
        Verdict verdict = Judge(
            Provoked(FaultNames.SilentCorruption, ReadPath.Missing, differingBytes: 0),
            VerdictRules.DataIntegrity);

        Assert.Equal(VerdictStatus.Blocked, verdict.Status);
        Assert.Equal(VerdictReasons.NoVerifyingRead, verdict.ReasonKey);
    }

    [Fact]
    public void DataIntegrityNeverReportsThatThereWasNothingToJudge()
    {
        // It is the one rule with no feeding fault, so notApplicable would be wrong for
        // it in every case - and that property is what makes it able to find damage
        // nobody went looking for.
        foreach (ReadPath path in Enum.GetValues<ReadPath>())
        {
            Verdict verdict = Judge(Provoked(FaultNames.WriteError, path, 0), VerdictRules.DataIntegrity);
            Assert.True(
                verdict.Status != VerdictStatus.NotApplicable,
                $"data-integrity said notApplicable for read path {path}.");
        }

        Assert.NotEqual(VerdictStatus.NotApplicable, Judge(NothingAsked(), VerdictRules.DataIntegrity).Status);
    }

    [Fact]
    public void ABrokenRuleStopsThePipelineOnlyWhenTheScenarioRaisedIt()
    {
        // 🔴 BOTH HALVES, AND D5 IS WHY. A first run must not bury somebody in red or
        // they switch the tool off before it has said anything true. Raising is a
        // deliberate act, written in the scenario, never a default.
        FaultProof corrupted = Provoked(FaultNames.SilentCorruption, ReadPath.DeviceDirect, 512);

        Verdict unraised = Judge(corrupted, VerdictRules.DataIntegrity);
        Assert.Equal(VerdictStatus.Failed, unraised.Status);
        Assert.False(unraised.BrokeAnAssertion);

        Verdict raised = VerdictJudgement
            .Judge(corrupted, [VerdictRules.DataIntegrity])
            .Single(verdict => verdict.RuleName == VerdictRules.DataIntegrity);

        Assert.True(raised.RaisedToAssertion);
        Assert.True(raised.BrokeAnAssertion);
    }

    [Fact]
    public void RaisingARuleThatDidNotBreakStopsNothing()
    {
        // The control in the other direction. Without it "raised" and "broken" could be
        // the same field and every assertion in the suite above would still pass.
        Verdict raised = VerdictJudgement
            .Judge(Provoked(FaultNames.SilentCorruption, ReadPath.DeviceDirect, 0), [VerdictRules.DataIntegrity])
            .Single(verdict => verdict.RuleName == VerdictRules.DataIntegrity);

        Assert.Equal(VerdictStatus.Passed, raised.Status);
        Assert.True(raised.RaisedToAssertion);
        Assert.False(raised.BrokeAnAssertion);
    }

    [Fact]
    public void ABlockedRuleNeverStopsThePipelineHoweverItWasRaised()
    {
        // Blocked means the repair is in the environment or in this tool, never in the
        // application - which is why it earns exit code 11 rather than 10. Letting it
        // break an assertion would turn somebody's pipeline red over our own gap.
        IReadOnlyList<Verdict> verdicts = VerdictJudgement.Judge(
            Provoked(FaultNames.WriteError, ReadPath.NotNeeded, 0),
            [.. VerdictRules.All.Select(rule => rule.Name)]);

        foreach (Verdict verdict in verdicts.Where(v => v.Status == VerdictStatus.Blocked))
        {
            Assert.False(
                verdict.BrokeAnAssertion,
                $"{verdict.RuleName} was blocked and still counted as a broken assertion.");
        }
    }

    private static Verdict Judge(FaultProof proof, string ruleName) =>
        VerdictJudgement.Judge(proof, NothingRaised).Single(verdict => verdict.RuleName == ruleName);
}
