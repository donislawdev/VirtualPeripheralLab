using System.Text.RegularExpressions;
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
    private static readonly string[] ReportSource = ["src", "Vpl.Cli", "Program.cs"];

    /// <summary>
    /// A report line that opens a quoted value by hand: <c>"key": "{something}</c>.
    /// </summary>
    /// <remarks>
    /// The hole is part of the pattern. A literal string sitting in quotation marks is
    /// a constant, which is a different defect with a different guard next door, and
    /// matching it here would report one fault as the other.
    /// </remarks>
    private static readonly Regex HandQuotedValue =
        new(@"\\""[A-Za-z][A-Za-z0-9]*\\"":\s*\\""\{", RegexOptions.Compiled);

    /// <summary>
    /// A line the scan must find, so an empty or misread file cannot pass.
    /// </summary>
    /// <remarks>
    /// Named rather than counted. volumeLabel is the field whose escaping was measured
    /// as missing and then added, which makes it the one line whose disappearance most
    /// certainly means the reader broke rather than the code improved.
    /// </remarks>
    private const string ALineThatIsProperlyEscaped = "Quoted(device.VolumeLabel)";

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

    private static string[] Lines() =>
        File.ReadAllLines(Path.Combine([ProjectGraph.RepositoryRoot(), .. ReportSource]));
}
