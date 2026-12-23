using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// No field of a machine report is a constant. Every one of them prints a value the
/// run measured.
/// </summary>
/// <remarks>
/// 🔴 THIS GUARDS THE ONE REPORT NOTHING ELSE CAN SEE. The device plan is checked by
/// running the built tool, because a preview creates nothing. The creation report
/// cannot be reached that way at all: it is printed only after a real device exists,
/// which needs the measurement machine. Measured 2026-09-06 - the string
/// "layoutCleared" appeared in no test source anywhere in the tree, so every field of
/// that report was unguarded, and a value could be dropped from it without a single
/// test noticing. One had been.
///
/// 🔴 THE FAILURE MODE IS A LINE THAT LOOKS LIKE EVIDENCE AND IS A DECISION SOMEBODY
/// TYPED. This project has already paid for it twice, and both are recorded beside the
/// lines they broke: "released" printed true unconditionally while the device was still
/// attached, and the fault fields were nearly collapsed into one boolean. A field that
/// cannot say anything but one value reports nothing and reads like proof.
///
/// 🔴 IT READS SOURCE TEXT, AND THAT PRICE IS PAID KNOWINGLY. Asserting on rendered
/// output would be stronger, and it would mean lifting report rendering out of the
/// command line into a unit something may call. ADR-43 chose this and wrote down what it
/// buys and what it does not: this sees the SHAPE of a report line, never the value it
/// produces at runtime. A line taking its value from the wrong variable passes here.
///
/// ⚠️ THE LIFT HAPPENED IN A4a: the writers are public units of Vpl.Adapters.Storage now,
/// taking a model from the core and a TextWriter. A behavioural test of every field is
/// therefore possible and not yet written - this scan is still the guard, pointed at the
/// writers where they live.
///
/// It lives in this suite for the reason every source reading guard does: a guard that
/// reads a file must not be compiled into the assembly it reads, and this suite already
/// holds every structural question about the tree.
/// </remarks>
public sealed class ReportFieldsAreMeasuredTests
{
    /// <summary>The files the machine reports are written in, since A4a in the storage adapter.</summary>
    /// <remarks>
    /// Named rather than globbed, so a report writer appearing in a new file cannot be skipped
    /// by a pattern that does not happen to match it - FieldsTheScanMustFind would redden for
    /// the fields it pins, and the next writer has to be added here on purpose.
    /// </remarks>
    private static readonly string[][] ReportSources =
    [
        ["src", "Vpl.Adapters.Storage", "Reports", "RunReportWriter.cs"],
        ["src", "Vpl.Adapters.Storage", "Reports", "CreationReportWriter.cs"],
        ["src", "Vpl.Adapters.Storage", "Reports", "DevicePlanWriter.cs"],
    ];

    /// <summary>
    /// Where a report line must NOT appear: the surfaces and the use cases that hand the writers
    /// their model.
    /// </summary>
    /// <remarks>
    /// 🔴 READ WHOLE, SO A LINE PRINTED THERE COMES BACK AS AN ORPHAN. Until A4a this scan read
    /// the one file that held the writers AND the code around them, so a field printed in the
    /// middle of a use case was caught as a line outside every writer (OBS-49). With the writers
    /// moved, scanning only their files would have stopped seeing exactly that - a use case or a
    /// command writing to the data channel on its own.
    /// </remarks>
    private static readonly string[][] SourcesThatMustPrintNoReportLine =
    [
        ["src", "Vpl.Cli"],
        ["src", "Vpl.Application"],
    ];

    /// <summary>
    /// The methods that print a machine report, named rather than discovered.
    /// </summary>
    /// <remarks>
    /// Named so that a report line appearing OUTSIDE all of them reddens instead of
    /// being skipped. A scan that quietly ignores what it does not recognise is the
    /// failure this project keeps meeting: it reports success over the part of the tree
    /// it managed to read.
    /// </remarks>
    private static readonly string[] ReportWriters =
    [
        "WriteCreateReport",
        "WriteDevicePreview",
        "WriteMachineReport",
        "WriteVerdicts",
        "WriteFaultSteps",
        "WriteApplicationPeriod",
        "WriteMonitor",
        "WriteMedium",
        "WriteMonitorProcesses",
        "WriteMonitorFiles",
    ];

    /// <summary>
    /// Keys whose line legitimately carries no measured value, with the reason.
    /// </summary>
    /// <remarks>
    /// 🔴 A NAMED LIST RATHER THAN A RULE ABOUT BRACKETS, so that a second exemption
    /// costs an edit here and a sentence explaining itself. "verdicts" opens a JSON
    /// array and the measured part is every element after it, which makes it structural
    /// like the braces around the whole document rather than a field with a value.
    ///
    /// ⚠️ This list is also the way somebody could silence this guard: adding a real
    /// field to it passes. That is deliberate and it is why it is a list - the edit is
    /// visible in a diff, which a rule about bracket characters would not have been.
    ///
    /// "faultSteps" joined on 2026-10-28 (W14, ADR-59) for the reason "verdicts" stands here:
    /// it opens the array of timeline steps, and every field of every step is judged below
    /// under its own writer, WriteFaultSteps.
    ///
    /// "applicationPeriod" (ADR-66) opens an object when an application ran and is null when
    /// none did - which of the two is the run's own answer, taken by a branch on the period, not a
    /// value typed into the line. The three numbers inside are judged below under
    /// WriteApplicationPeriod like any other field.
    ///
    /// "monitor" (ADR-67) is "applicationPeriod" again: an object when the run started the monitor,
    /// null when it did not, decided by a branch on the evidence. "processes", "files" and
    /// "outsideDevice" open what sits inside it, and every field in them is judged below under
    /// WriteMonitorProcesses, WriteMonitorFiles and WriteMonitor.
    ///
    /// "medium" (ADR-75) is the same again: an object when an application ran on a device, null when none
    /// did, and its fields are judged below under WriteMedium.
    /// </remarks>
    private static readonly string[] KeysThatOpenAContainer =
        ["verdicts", "faultSteps", "applicationPeriod", "monitor", "medium", "processes", "files", "outsideDevice"];

    /// <summary>
    /// Fields this scan must find, each pinned to the report it belongs to.
    /// </summary>
    /// <remarks>
    /// 🔴 PAIRS RATHER THAN NAMES, AND THE PAIR IS THE POINT. deviceServedOperations
    /// stands in two reports, so a floor holding only the name would still be satisfied
    /// after somebody deleted it from one of them - which is exactly the state this
    /// slice repaired. It was on the run report and missing from the creation report,
    /// where the field it disambiguates lives.
    ///
    /// A list rather than a count, because a count drifts upward with every field added
    /// and stops proving that any particular thing was read.
    /// </remarks>
    private static readonly (string Writer, string Key)[] FieldsTheScanMustFind =
    [
        // Added 2026-09-06 by OBS-49, and reachable in this one report only. It was
        // measured by the executor, carried on WriteOutcome and dropped unprinted, which
        // cost six failed runs of two minutes each to diagnose.
        ("WriteCreateReport", "layoutClearErrorCode"),

        // The neighbour mediumReportedProtected cannot be read without, absent from this
        // report until 2026-09-06 while standing on the run report all along.
        ("WriteCreateReport", "deviceServedOperations"),
        ("WriteMachineReport", "deviceServedOperations"),

        // The field that once printed true unconditionally. If any name in this list
        // earns its place by history, it is this one.
        ("WriteCreateReport", "released"),

        // 🔴 ADDED TO BOTH REPORTS IN ONE EDIT (ADR-51) AND PINNED HERE IN THE SAME ONE,
        // because this list exists for exactly the shape it would otherwise take. It is
        // the only number that says WHERE a switch landed rather than how many landed,
        // and for a switch armed off the serving path the distance from its threshold is
        // the whole visible cost of deferring it.
        ("WriteCreateReport", "faultFiredAtBytes"),
        ("WriteMachineReport", "faultFiredAtBytes"),

        // The seed, pinned on both for the same reason (ADR-52). It is the one input a
        // run cannot be repeated without, so a report carrying it on one command and not
        // the other would make reproducibility depend on which command somebody used.
        ("WriteCreateReport", "scenarioSeed"),
        ("WriteMachineReport", "scenarioSeed"),

        // The evidence for no-space, on both reports by decision (ADR-65 point 7) and pinned
        // on both in the same edit, for the reason deviceServedOperations above gives.
        ("WriteCreateReport", "faultFreeBytes"),
        ("WriteMachineReport", "faultFreeBytes"),

        // ⚠️ THE PREVIEW'S PLAN FIELDS LEFT THIS SCAN ON 2026-10-15, and that is a hand
        // over rather than a hole. They are written in a loop over the core's DevicePlan
        // now (OBS-69), so their keys are no longer spelled in this file for a source scan
        // to read. What this scan promised about them - no field is a constant - is held
        // more strongly by DevicePlanTests, which pins every VALUE for three devices, where
        // this could only ever see the shape of a line (ADR-43, its own stated price). The
        // pin moved to the one preview line still spelled out here.
        ("WriteDevicePreview", "unspecified"),
        ("WriteVerdicts", "status"),

        // 🔴 THE DATA BEHIND faultsInjected (W14, ADR-59). The reason and the switch position
        // are the two fields a pipeline reads to learn which step did not work and where the
        // others took hold - a report keeping the count and dropping these would say "12"
        // and nothing a person can act on.
        ("WriteFaultSteps", "reason"),
        ("WriteFaultSteps", "firedAtBytes"),

        // 🔴 THE APPLICATION'S PERIOD (ADR-66). The whole run's served operations hold the
        // formatting, so these are the only numbers that can come down to zero for an application
        // saving somewhere else - the finding the run says in a sentence.
        ("WriteApplicationPeriod", "deviceServedOperations"),
        ("WriteApplicationPeriod", "deviceBytesWritten"),
        // 🔴 THE MONITOR (ADR-67). The coverage is what keeps an empty list from reading as "the
        // application wrote nothing", the path is what acceptance criterion 5 stands on, and the
        // bytes after the end are what M2c measured the system writing once the application left.
        ("WriteMonitor", "coverage"),
        ("WriteMonitorProcesses", "image"),
        ("WriteMonitorFiles", "path"),
        ("WriteMonitorFiles", "bytesWrittenAfterApplicationEnded"),
    ];

    /// <summary>A report key as it appears in the source of an interpolated string.</summary>
    private static readonly Regex ReportKey =
        new(@"\\""([A-Za-z][A-Za-z0-9]*)\\"":", RegexOptions.Compiled, RegexLimit.Time);

    [Fact]
    public void EveryReportFieldPrintsAValueTheRunMeasured()
    {
        var offences = new List<string>();

        foreach (ReportLine line in ReportLines())
        {
            if (KeysThatOpenAContainer.Contains(line.Key, StringComparer.Ordinal))
            {
                continue;
            }

            if (!line.Value.Contains('{', StringComparison.Ordinal))
            {
                offences.Add(
                    $"{line.Writer} line {line.Number}: \"{line.Key}\" prints the constant "
                    + $"{line.Value.Trim()} instead of something the run measured.");
            }
        }

        // Assert.True with a joined message rather than Assert.Empty, which prints the
        // collection elided and leaves somebody with a verdict and no field name.
        Assert.True(offences.Count == 0, string.Join(Environment.NewLine, offences));
    }

    [Fact]
    public void EveryReportLineBelongsToAReportWriter()
    {
        // Without this, a report printed from a method nobody listed is simply not
        // judged, and the suite says so by staying green.
        var orphans = ReportLines()
            .Where(line => line.Writer is null)
            .Select(line => $"line {line.Number}: \"{line.Key}\"")
            .ToList();

        Assert.True(
            orphans.Count == 0,
            "These report lines sit outside every method named in ReportWriters, so "
            + "nothing above judged them: " + string.Join("; ", orphans));
    }

    [Fact]
    public void TheScanReallyFoundTheReports()
    {
        // Without this the assertion above runs over an empty set, finds no constant
        // because it found no line at all, and passes. That hole has been measured in
        // this project's document guards, in its appearance palette and in its message
        // catalogue, which is three times more often than it has been imagined.
        var found = ReportLines()
            .Select(line => (line.Writer, line.Key))
            .ToHashSet();

        var missing = FieldsTheScanMustFind
            .Where(wanted => !found.Contains((wanted.Writer, wanted.Key)))
            .Select(wanted => $"{wanted.Writer}.{wanted.Key}")
            .ToList();

        Assert.True(
            missing.Count == 0,
            $"The scan did not find these report fields: {string.Join(", ", missing)}. "
            + "Either they were removed from the report, or they moved to another writer, "
            + "or this reader stopped understanding the file - and the last one leaves "
            + $"the guards above checking nothing. It found {found.Count} fields.");
    }

    /// <summary>One printed field of one machine report.</summary>
    private readonly record struct ReportLine(
        string? Writer, int Number, string Key, string Value);

    /// <summary>
    /// Every report field printed by the report writers, with the writer it sits in.
    /// </summary>
    /// <remarks>
    /// The writer is decided by position: the last writer declared above this line in the
    /// same file. That holds because every report line sits inside the body of the writer
    /// declared last above it - and a line landing before the first declaration of its file
    /// comes back with no writer, which the orphan test refuses.
    /// </remarks>
    private static List<ReportLine> ReportLines()
    {
        var found = new List<ReportLine>();

        foreach (string[] source in ReportSources)
        {
            ReadInto(found, File.ReadAllLines(Path.Combine([ProjectGraph.RepositoryRoot(), .. source])));
        }

        // No writer is declared in these, so any report line found here has none - and the
        // orphan test names it.
        foreach (string[] area in SourcesThatMustPrintNoReportLine)
        {
            foreach (string file in Directory.GetFiles(
                         Path.Combine([ProjectGraph.RepositoryRoot(), .. area]), "*.cs", SearchOption.AllDirectories)
                     .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .OrderBy(file => file, StringComparer.Ordinal))
            {
                ReadInto(found, File.ReadAllLines(file));
            }
        }

        return found;
    }

    private static void ReadInto(List<ReportLine> found, string[] lines)
    {
        string? writer = null;

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];

            foreach (string candidate in ReportWriters)
            {
                if (line.Contains($"void {candidate}(", StringComparison.Ordinal))
                {
                    writer = candidate;
                }
            }

            // A remark quoting a report field is prose about the code, not the code.
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            Match match = ReportKey.Match(line);
            if (!match.Success)
            {
                continue;
            }

            found.Add(new ReportLine(
                writer,
                index + 1,
                match.Groups[1].Value,
                line[(match.Index + match.Length)..]));
        }
    }
}
