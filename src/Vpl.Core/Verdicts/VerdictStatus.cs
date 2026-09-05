namespace Vpl.Core.Verdicts;

/// <summary>
/// What judging one rule produced.
/// </summary>
/// <remarks>
/// 🔴 FOUR VALUES, NOT TWO, and the catalogue devotes a whole section to why. A run
/// reporting only pass and fail cannot say "there was nothing here to judge" or "I
/// could not judge this", and those two send the reader to completely different
/// repairs - one to their own application, the other to the environment or to us.
///
/// ⚠️ THE NAMES ARE DELIBERATELY UNALIKE, and that is a decision rather than an
/// accident of translation. The two Polish terms differ by two letters, and a literal
/// rendering would have given notEvaluated and notEvaluable sitting next to each other
/// in an enum - a trap rather than a vocabulary. The glossary entry verdictStatus
/// records the pair that was refused.
/// </remarks>
public enum VerdictStatus
{
    /// <summary>
    /// No fault that feeds this rule was injected, so there was nothing to judge.
    /// </summary>
    /// <remarks>
    /// 🔴 THIS IS NOT A COMPLAINT AND MUST NEVER BE READ AS ONE. A run that injected
    /// one fault leaves most of the catalogue with nothing to say, and that is the
    /// ordinary case rather than a shortcoming.
    /// </remarks>
    NotApplicable = 0,

    /// <summary>Judged, and the application behaved correctly.</summary>
    /// <remarks>
    /// Reported out loud rather than passed over in silence. The specification asks
    /// for "8 of 8 injected faults handled correctly" precisely because an empty
    /// result is otherwise indistinguishable from a run where nothing happened.
    /// </remarks>
    Passed = 1,

    /// <summary>Judged, and the application failed.</summary>
    Failed = 2,

    /// <summary>
    /// Could not be judged at all.
    /// </summary>
    /// <remarks>
    /// 🔴 THE VALUE PEOPLE FORGET, AND ITS ABSENCE IS THE MOST DANGEROUS OF THE FOUR.
    /// Without it a refusal of permission, a missing observation surface or a fault
    /// that was armed and never confirmed all look exactly like success. Rule 14
    /// section 5.2 says it plainly: a refusal is an answer, and swallowing it to show
    /// a result that looks complete is forbidden.
    ///
    /// The repair for this status is in the ENVIRONMENT or in this tool, never in the
    /// application under test - which is why it earns exit code 11 rather than 10.
    /// </remarks>
    Blocked = 3,
}
