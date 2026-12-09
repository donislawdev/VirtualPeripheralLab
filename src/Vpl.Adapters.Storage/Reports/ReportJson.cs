using System.Globalization;
using System.Text;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Storage.Reports;

/// <summary>The few pieces of JSON every machine report is written with.</summary>
/// <remarks>
/// Hand written rather than serialized, and that decision is untouched by the move here in A4a:
/// the report format is a public contract with its own schema version, and inventing one as a
/// side effect of a serializer would freeze a shape nobody designed.
/// </remarks>
internal static class ReportJson
{
    public static string Number(long? value) => value?.ToString(null as IFormatProvider) ?? "null";

    public static string Flag(bool? value) => value is null ? "null" : Lower(value.Value);

    public static string Lower(bool value) => value ? "true" : "false";

    /// <summary>An instant as seconds from the run's start, or null when either is missing - ADR-67 point 3.</summary>
    /// <remarks>
    /// Six decimal places, a microsecond, and the invariant culture: the report is read by machines in
    /// every locale, and a Polish decimal comma would end the number in the middle.
    /// </remarks>
    public static string Seconds(RunClockAnchor? clock, RunInstant? at) =>
        clock is { } anchor && at is { } instant
            ? anchor.SecondsTo(instant).ToString("0.000000", CultureInfo.InvariantCulture)
            : "null";

    /// <summary>The count each switch fired at, as a JSON array, in schedule order.</summary>
    /// <remarks>
    /// 🔴 null FOR A SWITCH THAT DID NOT FIRE, NEVER THE SENTINEL. Minus one is how an
    /// array allocated before anything has happened says "not yet", and it is an
    /// implementation detail of the executor. A reader given it in the report would have
    /// to be told that one particular negative number means never - and a reader who was
    /// not told would take it for a byte count and average it in.
    ///
    /// Order is the timeline's, so the n-th entry here is the n-th step the run could
    /// carry out. That is what makes a null readable: it says WHICH step did not happen.
    /// </remarks>
    public static string FiredAt(IReadOnlyList<long> firedAt) =>
        $"[{string.Join(", ", firedAt.Select(at => at < 0 ? "null" : $"{at}"))}]";

    /// <summary>One value in the machine readable report, quoted and escaped.</summary>
    /// <remarks>
    /// 🔴 THE ESCAPING IS THE POINT AND ITS ABSENCE WAS MEASURED. Until 2026-09-03 this
    /// wrapped the value in quotation marks and nothing else, while two of the values
    /// reaching it come straight out of somebody else's scenario file: the volume label
    /// and the name of a fault that failed validation.
    ///
    /// A scenario carrying volumeLabel: a", "created": true, "x": "b produced a report
    /// that PARSED CLEANLY and carried eighteen fields instead of sixteen. Two of them
    /// were written by the input file rather than by any code here, and one was called
    /// "created" - a field name from this tool's own vocabulary, holding a value nobody
    /// measured. That is worse than a broken document, because a broken document gets
    /// rejected: this one is accepted and believed.
    ///
    /// The report is written by hand rather than through a serialiser, and that decision
    /// is untouched here - the schema contract does not exist yet. Writing it by hand
    /// has never meant writing it wrongly.
    /// </remarks>
    public static string Quoted(string? value) =>
        value is null ? "null" : $"\"{Escaped(value)}\"";

    /// <summary>Makes a string safe to sit inside a JSON string literal.</summary>
    /// <remarks>
    /// Handles exactly what the format requires: the two characters that would end or
    /// continue the literal, the five with short forms, and every other control
    /// character as a numeric escape. Anything above the control range is left alone -
    /// it is already legal, and rewriting it would change labels people chose on
    /// purpose.
    ///
    /// ⚠️ WHAT THIS DOES NOT DO, said plainly so nobody reads more into it: it makes the
    /// value safe as DATA, not safe to look at. A right to left override survives here
    /// intact, because it is legal JSON and the report is read by machines. Making
    /// values safe to display is a different job on a different channel, and it belongs
    /// to VerbatimDisplay.
    /// </remarks>
    private static string Escaped(string value)
    {
        // The common case allocates nothing: almost every value written here is a serial
        // number, an enumeration name or a drive letter.
        if (!value.Any(NeedsEscaping))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 8);

        foreach (char character in value)
        {
            switch (character)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (char.IsControl(character))
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", null));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    private static bool NeedsEscaping(char character) =>
        character is '"' or '\\' || char.IsControl(character);
}
