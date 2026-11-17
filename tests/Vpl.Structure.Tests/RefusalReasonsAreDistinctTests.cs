using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Each arm that refuses to prove a fault says something different.
/// </summary>
/// <remarks>
/// 🔴 THE DEFECT THIS WATCHES FOR WAS REAL AND IT WAS SHIPPED. Until 2026-09-06 three
/// separate reasons for abandoning a proof printed one message, and that message
/// described the third of them: a device whose file system covers the medium. The
/// scenario written to prove faults carries NO file system, so on the two arms that
/// actually fired, the sentence a person read was true about a situation that was
/// certainly not theirs. OBS-49 recorded what it cost - the diagnosis went looking at
/// volumes and formatting while the run had stopped on a failed write.
///
/// ⚠️ A TRUE SENTENCE ABOUT THE WRONG CAUSE IS WORSE THAN NO SENTENCE. It carries the
/// authority of a measurement and spends the reader's time in the wrong place. That is
/// the mild form of the first untouchable rule, and it is the form that survives review
/// because nothing in it is false.
///
/// WHAT THIS CANNOT SEE, said plainly: whether each sentence describes the arm it sits
/// on. Knowing that would mean holding a second copy of every message, which is the
/// trap recorded at OBS-16 - the guard would have to know what each arm should say, and
/// a guard that knows the answer is the answer written twice. What it does guarantee is
/// that the three arms cannot be collapsed back onto one key without an edit here.
/// </remarks>
public sealed class RefusalReasonsAreDistinctTests
{
    /// <summary>The file the refusals are said in, since A4a the proof instruments of the application layer.</summary>
    private static readonly string[] RefusalSource =
        ["src", "Vpl.Application", "Devices", "FaultProofInstruments.cs"];

    /// <summary>
    /// One key per reason a fault proof can be abandoned before it starts.
    /// </summary>
    /// <remarks>
    /// Held as a list of names rather than a count of distinct keys. A count is
    /// satisfied by any three keys, including three that describe the same thing, and
    /// it says nothing about which arm lost its own voice.
    /// </remarks>
    private static readonly string[] ReasonsThatMustStaySeparate =
    [
        // The proving write did not succeed, so no address here is known to be writable.
        "ApplicationMessageKeys.FaultNeedsAProvenWritableRange",

        // The device carries a file system, so it has no range that can be written twice.
        "ApplicationMessageKeys.FaultCannotBeProvenHere",

        // The device is smaller than one whole sector, so there is nothing to corrupt.
        "ApplicationMessageKeys.FaultHasNoWholeSectorToAlter",
    ];

    [Fact]
    public void EveryReasonToAbandonAProofHasItsOwnMessage()
    {
        string source = File.ReadAllText(
            Path.Combine([ProjectGraph.RepositoryRoot(), .. RefusalSource]));

        var offences = new List<string>();

        foreach (string reason in ReasonsThatMustStaySeparate)
        {
            // Counted rather than merely found. Two uses of one key means two arms share
            // a sentence again, which is exactly the state this repaired, and no use at
            // all means an arm was silenced or the key was renamed.
            int uses = Uses(source, reason);

            if (uses != 1)
            {
                offences.Add(
                    $"{reason} is rendered {uses} times and has to be rendered exactly "
                    + "once. Two arms sharing one sentence is the defect OBS-49 measured; "
                    + "none means the arm no longer says anything.");
            }
        }

        Assert.True(offences.Count == 0, string.Join(Environment.NewLine, offences));
    }

    /// <summary>How many times a message key is handed to the renderer.</summary>
    /// <remarks>
    /// The rendering call is part of the pattern on purpose. Without it the declaration
    /// of the constant and any remark naming it would be counted as uses, and a key
    /// declared but never printed would look like a key in service.
    /// </remarks>
    private static int Uses(string source, string reason)
    {
        string call = $"NarratorLine.Of({reason})";
        int count = 0;

        for (int at = source.IndexOf(call, StringComparison.Ordinal);
             at >= 0;
             at = source.IndexOf(call, at + call.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
