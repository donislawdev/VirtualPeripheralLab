using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// No machine report field puts a value inside quotation marks the code typed itself.
/// </summary>
/// <remarks>
/// 🔴 THE ESCAPER OWNS THE QUOTATION MARKS, AND THAT IS THE WHOLE RULE. Quoted adds
/// them around an escaped value, so a line writing its own pair around an
/// interpolation hole has gone around the escaper - the value lands in the document
/// unescaped and can close the string and open fields of its own.
///
/// 🔴 MEASURED, NOT FEARED. On 2026-09-03 this report wrapped values in quotation
/// marks with no escaping at all, and a scenario carrying a hostile volumeLabel
/// produced a report that PARSED CLEANLY and carried eighteen fields instead of
/// sixteen. Two were written by the input file and one was called "created", a field
/// name from this tool's own vocabulary holding a value nobody measured. The escaper
/// arrived that day and three fields kept their hand written quotation marks until
/// 2026-09-06 - vendor, product and revision, recorded as OBS-50.
///
/// ⚠️ WHY NOTHING CAUGHT THOSE THREE FOR THREE DAYS, said plainly because it is the
/// reason this guard reads source instead of output. Those properties are init only
/// with constant defaults and NO scenario path assigns them, so no hostile value can
/// reach them today and no behavioural test could redden. The hole was real and
/// unreachable, and it would have gone live in the slice that adds device identity to
/// the scenario format - a slice with every reason to be looking somewhere else.
///
/// The same trade as ADR-43 and the same price: this sees the SHAPE of a line, never
/// what it produces at run time. It is worth having because the shape IS the defect
/// here - hand written quotation marks around a hole are the bug, not a symptom of it.
/// </remarks>
public sealed class ReportTextIsEscapedTests
{
    /// <summary>Where the machine reports are written since A4a: the storage adapter's report writers.</summary>
    private static readonly string[] ReportSource = ["src", "Vpl.Adapters.Storage", "Reports"];

    /// <summary>
    /// A report line that opens a quoted value by hand: <c>"key": "{something}</c>.
    /// </summary>
    /// <remarks>
    /// The hole is part of the pattern. A literal string sitting in quotation marks is
    /// a constant, which is a different defect with a different guard next door, and
    /// matching it here would report one fault as the other.
    /// </remarks>
    private static readonly Regex HandQuotedValue =
        new(@"\\""[A-Za-z][A-Za-z0-9]*\\"":\s*\\""\{", RegexOptions.Compiled, RegexLimit.Time);

    /// <summary>
    /// A line the scan must find, so an empty or misread file cannot pass.
    /// </summary>
    /// <remarks>
    /// Named rather than counted. Until 2026-10-15 this was Quoted(device.VolumeLabel), the
    /// field whose escaping was measured as missing and then added. The preview now writes
    /// every plan field in one loop over the core's DevicePlan (OBS-69), so the line that
    /// escapes volumeLabel is the line that escapes EVERY word of the plan - which makes
    /// its disappearance the surest sign the reader broke rather than the code improved.
    ///
    /// ⚠️ WHAT THIS SCAN STOPPED SEEING THAT DAY, said rather than left to be found. The
    /// pattern below needs a key spelled out before the hand written quotation mark, and
    /// the plan's keys come from a variable now - so a hand quoted word inside PlanValue
    /// would pass here. ReportEscapingTests catches exactly that through the built tool,
    /// with a hostile volumeLabel, and the mutation register points its OBS-50 entry there.
    /// </remarks>
    private const string ALineThatIsProperlyEscaped = "DevicePlanValueKind.Text => Quoted(field.Value)";

    [Fact]
    public void NoReportFieldWritesItsOwnQuotationMarksAroundAValue()
    {
        string[] lines = Lines();
        var offences = new List<string>();

        for (int index = 0; index < lines.Length; index++)
        {
            if (lines[index].TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (HandQuotedValue.IsMatch(lines[index]))
            {
                offences.Add($"line {index + 1}: {lines[index].Trim()}");
            }
        }

        Assert.True(
            offences.Count == 0,
            "These report lines put a value inside quotation marks they wrote themselves, "
            + "which goes around Quoted and lets the value close the string and add fields "
            + "of its own. Pass the value to Quoted instead - it owns the quotation marks:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offences));
    }

    [Fact]
    public void TheScanReallyReadTheReport()
    {
        // Without this the assertion above runs over nothing, finds no hand written
        // quotation marks because it found no lines, and passes. Three of this project's
        // guards have been measured failing in exactly that shape.
        string[] lines = Lines();

        Assert.True(
            lines.Length > 500,
            $"The scan read {lines.Length} lines, which is not the file it is aimed at.");

        Assert.Contains(
            lines,
            line => line.Contains(ALineThatIsProperlyEscaped, StringComparison.Ordinal));
    }

    /// <summary>Every line of every file in the report directory, in a stable order.</summary>
    /// <remarks>
    /// The whole directory rather than named files, because the defect this hunts can be written
    /// in any of them - the escaper's own file included - and a report line in a new file must
    /// not escape the scan by not being on a list.
    /// </remarks>
    private static string[] Lines() =>
        Directory.GetFiles(Path.Combine([ProjectGraph.RepositoryRoot(), .. ReportSource]), "*.cs")
            .OrderBy(file => file, StringComparer.Ordinal)
            .SelectMany(File.ReadAllLines)
            .ToArray();
}
