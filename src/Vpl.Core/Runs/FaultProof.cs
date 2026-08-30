namespace Vpl.Core.Runs;

/// <summary>
/// What trying to inject a fault and provoke it produced.
/// </summary>
/// <remarks>
/// 🔴 THREE SEPARATE CLAIMS, and the whole type exists to keep them apart: ASKED is
/// not ARMED, and ARMED is not PROVEN. A run can be asked for a fault it cannot arm,
/// and can arm one the device then ignores. Those are three different findings and a
/// single boolean would collapse them into one sentence.
///
/// In the core rather than beside the command, for the same reason RunOutcome is: it
/// answers "what did this run prove", which is a domain question. Keeping it in the
/// command line project also put it out of reach of tests, and the defect described
/// below was found on hardware because of exactly that.
/// </remarks>
public readonly record struct FaultProof(
    string? FaultName,
    bool AnyFaultRequested,
    bool Armed,
    bool Provoked,
    int RefusedOperations,
    int DeliveredErrorCode)
{
    /// <summary>The scenario asked for no fault at all.</summary>
    public static FaultProof NothingAsked() => new(null, false, false, false, 0, 0);

    /// <summary>The scenario asked, and this run could not deliver.</summary>
    /// <remarks>
    /// 🔴 SEPARATE FROM NothingAsked, and the separation was paid for on real
    /// hardware. The first version had one empty state for both, so a run asked for a
    /// fault and delivering none exited 0 - printing "the fault was not injected" in
    /// prose while reporting success to anything reading the exit code. Measured on
    /// the test machine 2026-08-30.
    ///
    /// It is the same failure as a release that reported success without checking:
    /// inviolable rule 1 broken by code written to keep it.
    /// </remarks>
    public static FaultProof AskedAndFailed(string? faultName) =>
        new(faultName, true, false, false, 0, 0);

    /// <summary>What exit code this proof earns.</summary>
    /// <remarks>
    /// 🔴 ASKED AND NOT PROVEN, whatever the reason. The question is deliberately not
    /// "was it armed" - a run refused BEFORE arming, because there was no writable
    /// range or the fault is one this version cannot inject, has proved just as little
    /// as one where the arming worked and nothing happened.
    ///
    /// A run that was asked for nothing earns Ok. Silence about a fault nobody
    /// requested is not an incomplete result.
    /// </remarks>
    public ExitCode Verdict =>
        AnyFaultRequested && !Provoked ? ExitCode.FaultNotInjected : ExitCode.Ok;
}
