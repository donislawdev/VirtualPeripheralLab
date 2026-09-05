using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Core.Verdicts;

/// <summary>
/// Turns recorded evidence into one verdict per rule.
/// </summary>
/// <remarks>
/// 🔴 A PURE FUNCTION, AND THAT IS THE WHOLE POINT OF THE SEPARATION IN ARCHITECTURE
/// SECTION 5. Collecting evidence needs the system, administrator rights and a real
/// device, and is close to untestable. Judging needs none of those. Split this way,
/// every conclusion the tool draws can be tested against recorded evidence without
/// recreating a single pathology - which section 14 of the architecture rules calls
/// the only way a diagnostic tool gets sensible coverage.
///
/// Nothing here touches the clock, the file system or the network. Given the same
/// evidence it returns the same verdicts, on any machine, which is what D24 asks of
/// everything in this product.
/// </remarks>
public static class VerdictJudgement
{
    /// <summary>Judges every rule in the catalogue against one run's evidence.</summary>
    /// <param name="proof">What trying to inject and provoke a fault produced.</param>
    /// <param name="assertions">Rule names the scenario raised to hard assertions.</param>
    /// <remarks>
    /// Every rule appears in the result, including the ones that had nothing to say.
    /// A report listing only the interesting rules would let a reader believe the rest
    /// passed, and ADR-14 requires the summary to name every category of incomplete
    /// success even when the exit code carries only one.
    /// </remarks>
    public static IReadOnlyList<Verdict> Judge(FaultProof proof, IReadOnlyCollection<string> assertions)
    {
        ArgumentNullException.ThrowIfNull(assertions);

        var verdicts = new List<Verdict>(VerdictRules.All.Count);

        foreach (VerdictRule rule in VerdictRules.All)
        {
            bool raised = assertions.Contains(rule.Name, StringComparer.Ordinal);
            verdicts.Add(JudgeOne(rule, proof) with { RaisedToAssertion = raised });
        }

        return verdicts;
    }

    private static Verdict JudgeOne(VerdictRule rule, FaultProof proof)
    {
        // 🔴 THE ONLY RULE THIS VERSION CAN ACTUALLY JUDGE, and ADR-39 records why it
        // is the only candidate: no threshold at all, and no feeding fault, so it never
        // has to wait for ADR-4 or for a fault this version cannot inject.
        if (string.Equals(rule.Name, VerdictRules.DataIntegrity, StringComparison.Ordinal))
        {
            return JudgeDataIntegrity(rule, proof);
        }

        // ⚠️ ORDER MATTERS AND IT IS NOT THE OBVIOUS ONE. "Nothing fed this rule" is
        // checked BEFORE "no mechanism exists", because a rule with nothing to judge is
        // an ordinary, healthy outcome while a missing mechanism is a hole. Reversing
        // these would report a hole on every run, for rules that were never going to
        // say anything, and teach the reader to skip the whole section.
        if (!rule.AlwaysApplies && !AnythingFed(rule, proof))
        {
            return new Verdict
            {
                RuleName = rule.Name,
                Status = VerdictStatus.NotApplicable,
                ReasonKey = VerdictReasons.NoFeedingFault,
            };
        }

        // Blocked from here down, never notApplicable - ADR-39 point 2. The two encode
        // almost identically and mean opposite things: one says the run was fine, the
        // other says something outside the application needs fixing.
        return new Verdict
        {
            RuleName = rule.Name,
            Status = VerdictStatus.Blocked,
            ReasonKey = MissingMechanism(rule),
        };
    }

    /// <summary>Why this rule has no mechanism yet, named as precisely as it can be.</summary>
    private static string MissingMechanism(VerdictRule rule)
    {
        // no-user-message is blocked by ADR-3 rather than by a threshold, and saying
        // "threshold" about it would send the reader to the wrong open question. The
        // catalogue is explicit that its result is blocked and never "passed".
        if (string.Equals(rule.Name, VerdictRules.NoUserMessage, StringComparison.Ordinal))
        {
            return VerdictReasons.NoInterfaceObservation;
        }

        // A threshold nobody has measured beats the monitor as a reason, because it
        // blocks the rule even on the day the monitor exists.
        return rule.NeedsAThreshold
            ? VerdictReasons.ThresholdNotMeasured
            : VerdictReasons.NoInputOutputMonitor;
    }

    /// <summary>
    /// Whether any fault that feeds this rule actually reached the device.
    /// </summary>
    /// <remarks>
    /// ARMED IS NOT ENOUGH - the fault has to have been provoked. A rule fed by a fault
    /// that was armed and never bit has nothing to judge, and calling that
    /// notApplicable is the truthful answer: no behaviour was provoked to react to.
    /// </remarks>
    private static bool AnythingFed(VerdictRule rule, FaultProof proof) =>
        proof.Provoked
        && proof.FaultName is { } name
        && rule.FedBy.Contains(name, StringComparer.Ordinal);

    /// <summary>
    /// Compares what the medium returned against what was put there.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ROUTE DECIDES BEFORE THE RESULT DOES, and architecture 5b makes that
    /// binding rather than cautious. A read the system cache may have answered looks
    /// exactly like a clean device and is not one, measured: the same content gave 0
    /// differing bytes through the file system and 8 by a raw sector read. Reporting
    /// "passed" from such a read would be the tool masking a fault it injected itself.
    ///
    /// ⚠️ WHAT THIS COVERS TODAY IS NARROWER THAN THE CATALOGUE, and the gap is named
    /// rather than glossed over. The verifying read reaches the range the proof needed,
    /// not every sector the application wrote, and it reports an OFFSET rather than a
    /// file name - joining a sector to a file is a separate component, measured in
    /// ADR-13. Widening the range and adding the name are the next slices, and until
    /// then this rule finds damage in the region it looked at and says so.
    /// </remarks>
    private static Verdict JudgeDataIntegrity(VerdictRule rule, FaultProof proof)
    {
        if (proof.ProofReadPath is ReadPath.NotNeeded or ReadPath.Missing)
        {
            return new Verdict
            {
                RuleName = rule.Name,
                Status = VerdictStatus.Blocked,
                ReasonKey = VerdictReasons.NoVerifyingRead,
            };
        }

        if (proof.ProofReadPath == ReadPath.SystemBuffered)
        {
            return new Verdict
            {
                RuleName = rule.Name,
                Status = VerdictStatus.Blocked,
                ReasonKey = VerdictReasons.ReadMayHaveBeenCached,
                Evidence = [Fact("readPath", proof.ProofReadPath)],
            };
        }

        VerdictEvidence[] evidence =
        [
            Fact("readPath", proof.ProofReadPath),
            Fact("offset", proof.ProofOffset),
            Fact("length", proof.ProofLength),
            Fact("differingBytes", proof.DifferingBytes),
        ];

        return new Verdict
        {
            RuleName = rule.Name,
            Status = proof.DifferingBytes > 0 ? VerdictStatus.Failed : VerdictStatus.Passed,
            ReasonKey = proof.DifferingBytes > 0
                ? VerdictReasons.MediumDiffersFromWhatWasWritten
                : VerdictReasons.MediumMatchesWhatWasWritten,
            Evidence = evidence,
        };
    }

    // Invariant on purpose. A number in evidence is a fact somebody may compare between
    // two runs on two machines, so it must not pick up a separator from either of them.
    private static VerdictEvidence Fact(string name, long value) =>
        new(name, value.ToString(CultureInfo.InvariantCulture));

    private static VerdictEvidence Fact(string name, ReadPath path) =>
        new(name, path.ToString());
}
