namespace Vpl.Core.Runs;

/// <summary>
/// What a person typed when asked whether a program may be started.
/// </summary>
/// <remarks>
/// 🔴 A PURE DECISION IN THE CORE, for the same reason LaunchConsent is one: the answer
/// that matters most is the one nobody can produce by hand. End of input, an empty line,
/// a stray space - each of those is what actually arrives when the question is asked in
/// a place where nobody is looking, and each has to mean NO. Left beside the prompt this
/// would be three branches no test could reach.
///
/// D19 point 4 and ADR-30 both say consent comes from a PERSON. A prompt that treats
/// silence as agreement collects consent from the absence of one.
///
/// ⚠️ ENGLISH ONLY, and that is not an oversight in a product with a translated screen.
/// Inviolable rule 8 makes the command line English, so the words accepted here are part
/// of that surface. A Polish answer typed into an English question would be a person
/// guessing at what the tool understands, and the safe reading of a guess is no.
/// </remarks>
public static class LaunchAnswer
{
    /// <summary>The only two words that mean yes.</summary>
    /// <remarks>
    /// Short and long, nothing else. "ok", "sure" and "1" are deliberately not here: this
    /// is the last gate before somebody else's program runs with our privileges, so the
    /// set of ways to agree stays small enough to read in one glance.
    /// </remarks>
    private static readonly string[] Yes = ["y", "yes"];

    /// <summary>Whether what was typed means yes. Anything unrecognised means no.</summary>
    /// <param name="typed">
    /// The line that was read, or null when the input ended without one. Null is the
    /// shape a redirected pipeline produces and it is answered like every other value
    /// that is not a yes.
    /// </param>
    public static bool MeansYes(string? typed)
    {
        if (typed is null)
        {
            return false;
        }

        string trimmed = typed.Trim();

        // Ordinal, case insensitive, and never culture aware. D24 pins invariant
        // globalization, so a culture aware comparison here would be asking a question
        // of a table this build does not carry.
        foreach (string word in Yes)
        {
            if (string.Equals(trimmed, word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
