namespace Vpl.Core.Devices;

/// <summary>
/// Every random decision this product makes, computed from coordinates rather than
/// taken from a stream.
/// </summary>
/// <remarks>
/// 🔴 THIS IS CONTRACT, NOT IMPLEMENTATION - format section 9b says so in as many
/// words. A run is reproducible because a decision is a function of where it sits:
/// the seed, which step of the timeline asked, and which operation of that step it
/// is. Two consequences are visible to somebody using the tool, and they are the
/// reason the shape was chosen:
///
///   - appending a step to a timeline does not move the results of the others,
///   - editing one place does not shift the outcome somewhere else.
///
/// A stream would give the opposite of both. One extra draw early on displaces every
/// draw after it, so a person comparing against a recorded baseline would get a
/// difference covering the whole file for a one line edit.
///
/// ⚠️ THE MIXING FUNCTION IS PART OF THE PROMISE. Changing it changes every result
/// everywhere, silently, for everybody holding a baseline - so it is a breaking change
/// in the sense of rule 3 and not a detail to be tidied. That is also why nothing here
/// touches the tool's version: format section 9b forbids it, because an upgrade that
/// moved everybody's results would make the promise worthless.
///
/// 🔴 WHY NOT THE RUNTIME'S OWN HASHING. String and object hash codes are randomised
/// per process by design, so two runs of the same scenario on the same machine would
/// disagree. That is the exact failure this type exists to prevent, and it would show
/// up as a flaky product rather than as a wrong hash.
///
/// WHY THIS PARTICULAR MIXER. It is the finaliser of SplitMix64 - published, widely
/// used, and small enough to read in full below. It needs no state, allocates nothing
/// and costs a handful of instructions, which matters because the second half of it
/// runs on the path architecture 15b governs.
/// </remarks>
public static class CoordinateDraw
{
    /// <summary>
    /// The part of a draw that depends on the scenario and the step, computed once.
    /// </summary>
    /// <remarks>
    /// 🔴 SPLIT OFF SO THAT THE EXECUTOR NEVER LEARNS WHAT A SEED IS. The core folds the
    /// seed and the step number into one number and hands that to the schedule. The hot
    /// path mixes it with an operation index and compares. That keeps ADR-48 true here
    /// as well - the executor carries out and does not decide - and it keeps the seed
    /// out of a component that has no business knowing a scenario exists.
    ///
    /// The step number is the one a person reads in a refusal message: its position in
    /// the document, counted from one. Using the position among CARRIABLE steps instead
    /// would make a step that was refused for a typo silently move the draws of every
    /// step after it, so fixing the typo would change results the typo had nothing to do
    /// with.
    /// </remarks>
    /// <param name="seed">The scenario's seed, which is mandatory in every scenario.</param>
    /// <param name="stepNumber">The step's position in the document, counted from one.</param>
    public static ulong KeyFor(long seed, int stepNumber) =>
        Mix(Mix(unchecked((ulong)seed)) ^ unchecked((ulong)(uint)stepNumber));

    /// <summary>Whether this operation is one the fault strikes.</summary>
    /// <remarks>
    /// ⚠️ THE ALWAYS CASE RETURNS BEFORE ANY ARITHMETIC, because most devices carry no
    /// frequency at all and this sits on the path that runs tens of thousands of times
    /// while one file is copied.
    ///
    /// The remainder is taken over the full width of the mixed value, so the bias
    /// towards the low residues is smaller than one part in 2^32 for any N a scenario
    /// can express - far below anything a run of a few thousand operations could show.
    /// </remarks>
    /// <param name="key">The value <see cref="KeyFor"/> produced for this step.</param>
    /// <param name="operationIndex">Which candidate operation of this step it is, from zero.</param>
    /// <param name="frequency">How often the fault is to strike.</param>
    public static bool Hits(ulong key, long operationIndex, FaultFrequency frequency)
    {
        if (frequency.IsAlways)
        {
            return true;
        }

        return Mix(key ^ unchecked((ulong)operationIndex)) % (ulong)frequency.OneIn == 0;
    }

    /// <summary>The SplitMix64 finaliser, written out rather than referenced.</summary>
    /// <remarks>
    /// Spelled out because it is part of a published contract: somebody reimplementing
    /// this product's determinism from the documents needs the constants, and a
    /// reference to a library would put them somewhere that can be upgraded.
    /// </remarks>
    private static ulong Mix(ulong value)
    {
        unchecked
        {
            ulong z = value + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
