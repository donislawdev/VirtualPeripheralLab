using System.Globalization;
using System.Text;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;

namespace Vpl.Adapters.Storage.Reports;

/// <summary>Writes a scenario run as a JUnit XML test report, the shape a CI test tab reads - ADR-63.</summary>
/// <remarks>
/// 🔴 DERIVED FROM THE RUN REPORT, NEVER A SECOND SOURCE (rule 15 section 3). The JSON machine report
/// stays the canonical one. This renders the same model in the one shape every CI test tab reads and
/// adds no fact of its own, so the two cannot tell different stories about one run.
///
/// JUnit has no standard, so the shape follows what its readers read, checked in their documentation
/// 2026-11-30. Azure DevOps (PublishTestResults@2) counts failure and error as Failed and skipped as
/// Not Executed, and shows the message attribute. GitLab groups test cases by classname, reads
/// system-out only from a test case, and decides the job by the exit code rather than by the report.
///
/// THE MAPPING, decided by the owner 2026-11-30:
/// - a rule that passed is a passing test,
/// - a rule that broke and was raised to an assertion is a failure (exit code 10),
/// - a rule that broke and was NOT raised is a passing test whose output starts with WARNING. D5 ends a
///   warning in 0, and a red test tab beside a green exit code would teach people to read neither,
/// - blocked and notApplicable are both skipped, with the status word first in the message, so the two
///   results the verdict catalogue keeps apart (section 3) do not merge into one,
/// - a timeline step that did not take effect is an error: exit code 12, the run proved nothing,
/// - the test case "run" carries the exit code, and is an error when the tool, a safety refusal or an
///   interruption ended the run, or when the run was refused before it started.
///
/// NO TIMES, for the reason the JSON report has none (D24): two runs of one scenario give one
/// document. ASCII ONLY: every character above it goes out as a character reference, so the document
/// means the same whatever encoding the channel it travels through declares.
/// </remarks>
public static class JUnitReportWriter
{
    /// <summary>The name of the test case that carries the run's own exit code.</summary>
    public const string RunCaseName = "run";

    /// <summary>Writes a run that produced a report.</summary>
    /// <param name="scenarioPath">The scenario file. Only its name reaches the document, never its folder.</param>
    public static void Write(TextWriter output, string scenarioPath, RunReport report)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(report);

        string suite = SuiteName(scenarioPath);
        var cases = new List<TestCase> { RunCase(report.Code, refused: false) };
        cases.AddRange(report.Steps.Select(StepCase));
        cases.AddRange(report.Verdicts.Select(RuleCase));

        RunOutcome outcome = report.Outcome;
        List<(string Name, string Value)> properties =
        [
            .. CodeProperties(report.Code),
            ("vpl.scenarioSeed", report.Meta is { } meta ? Number(meta.Seed) : "null"),
            ("vpl.faultsRequested", Number(outcome.FaultsRequested)),
            ("vpl.faultsInjected", Number(outcome.FaultsInjected)),
            ("vpl.rulesPassed", Number(outcome.RulesPassed)),
            ("vpl.rulesFailed", Number(outcome.RulesFailed)),
            ("vpl.assertionsFailed", Number(outcome.AssertionsFailed)),
            ("vpl.rulesBlocked", Number(outcome.RulesBlocked)),
            ("vpl.rulesNotApplicable", Number(outcome.RulesNotApplicable)),
            ("vpl.anythingUnexamined", outcome.AnythingUnexamined ? "true" : "false"),
        ];

        WriteDocument(output, suite, properties, cases);
    }

    /// <summary>Writes a run that was refused before anything was created, so there is no report.</summary>
    /// <remarks>
    /// 🔴 A DOCUMENT RATHER THAN NOTHING, decided by the owner 2026-11-30. A CI workspace kept between
    /// builds still holds the last run's file, and a refused run that wrote nothing would leave that
    /// file - green, perhaps - in the test tab of a build that never ran. One error that names the exit
    /// code is a complete answer about this run (rule 09 section 1: a description, not a product).
    /// </remarks>
    public static void WriteRefused(TextWriter output, string scenarioPath, ExitCode code)
    {
        ArgumentNullException.ThrowIfNull(output);

        WriteDocument(output, SuiteName(scenarioPath), CodeProperties(code), [RunCase(code, refused: true)]);
    }

    /// <summary>The suite and class name: "vpl." and the scenario's file name without its extension.</summary>
    /// <remarks>
    /// 🔴 THE NAME ONLY, NEVER THE FOLDER. A full path carries the account name of whoever ran it, and
    /// this document is uploaded to a CI server and shown to everyone with access to it.
    ///
    /// Dots become underscores, because Jenkins and GitLab split a class name at its dots into a
    /// package and a class, and "my.disk.yaml" would land in a package nobody made.
    /// </remarks>
    internal static string SuiteName(string scenarioPath)
    {
        string name = string.IsNullOrWhiteSpace(scenarioPath)
            ? string.Empty
            : Path.GetFileNameWithoutExtension(scenarioPath);

        return "vpl." + (name.Length == 0 ? "scenario" : name.Replace('.', '_'));
    }

    private static List<(string Name, string Value)> CodeProperties(ExitCode code) =>
    [
        ("vpl.exitCode", Number((int)code)),
        ("vpl.exitCodeName", ExitCodeNames.Contract(code)),
    ];

    /// <summary>The test case for the run itself: passing, or an error when the run did not end on its own terms.</summary>
    private static TestCase RunCase(ExitCode code, bool refused)
    {
        int value = (int)code;
        string name = ExitCodeNames.Contract(code);
        string[] lines = [$"exitCode: {Number(value)}", $"exitCodeName: {name}"];

        // Bands rather than a list of members, as ExitCodePrecedence reads them: a code added inside
        // a band later is judged with its band instead of quietly passing.
        bool toolFailed = value is >= 1 and <= 9;
        bool refusedForSafety = value is >= 20 and <= 29;
        bool interrupted = code is ExitCode.Interrupted or ExitCode.Terminated;

        if (refused || toolFailed || refusedForSafety || interrupted)
        {
            string message = refused ? $"{Number(value)} {name} refusedBeforeStart" : $"{Number(value)} {name}";
            return new TestCase(RunCaseName, Outcome.Error, name, message, lines);
        }

        return new TestCase(RunCaseName, Outcome.Passed, null, null, lines);
    }

    /// <summary>One timeline step: passing when it took effect on its own period, an error when it did not.</summary>
    private static TestCase StepCase(FaultStepEvidence step)
    {
        string finding = RunReportWriter.FindingName(step.Finding);
        string fault = step.FaultName ?? "null";
        FaultCounters counters = step.Counters;

        string[] lines =
        [
            $"fault: {fault}",
            $"thresholdBytes: {Number(step.ThresholdBytes)}",
            $"firedAtBytes: {Number(step.FiredAtBytes)}",
            $"tookEffect: {(step.TookEffect ? "true" : "false")}",
            $"reason: {finding}",
            $"servedOperations: {Number(counters.ServedOperations)}",
            $"refusedOperations: {Number(counters.RefusedOperations)}",
            $"alteredBytes: {Number(counters.AlteredBytes)}",
            $"delayedOperations: {Number(counters.DelayedOperations)}",
            $"unflushedBytes: {Number(counters.UnflushedBytes)}",
            $"flushedBytes: {Number(counters.FlushedBytes)}",
            $"flushRequests: {Number(counters.FlushRequests)}",
        ];

        string name = $"faultStep {Number(step.Step)} {fault}";

        return step.TookEffect
            ? new TestCase(name, Outcome.Passed, null, null, lines)
            : new TestCase(name, Outcome.Error, "faultNotInjected", finding, lines);
    }

    /// <summary>One verdict rule, in the mapping the remarks on this type describe.</summary>
    private static TestCase RuleCase(Verdict verdict)
    {
        string status = RunReportWriter.StatusName(verdict.Status);

        List<string> lines =
        [
            $"status: {status}",
            $"assertion: {(verdict.RaisedToAssertion ? "true" : "false")}",
            $"reason: {verdict.ReasonKey}",
            .. verdict.Evidence.Select(fact => $"evidence.{fact.Name}: {fact.Value}"),
        ];

        string name = $"rule {verdict.RuleName}";

        return verdict.Status switch
        {
            VerdictStatus.Passed => new TestCase(name, Outcome.Passed, null, null, lines),
            VerdictStatus.Failed when verdict.RaisedToAssertion =>
                new TestCase(name, Outcome.Failed, "assertion", verdict.ReasonKey, lines),
            VerdictStatus.Failed => new TestCase(name, Outcome.Passed, null, null, ["WARNING", .. lines]),
            VerdictStatus.NotApplicable =>
                new TestCase(name, Outcome.Skipped, null, $"{status}: {verdict.ReasonKey}", lines),

            // Blocked, and anything a later status would add: skipped with its own word in front,
            // never folded into passing - a status nobody mapped is not a success.
            _ => new TestCase(name, Outcome.Skipped, null, $"{status}: {verdict.ReasonKey}", lines),
        };
    }

    private static void WriteDocument(
        TextWriter output,
        string suite,
        IReadOnlyList<(string Name, string Value)> properties,
        IReadOnlyList<TestCase> cases)
    {
        string counts =
            $"tests={Attribute(Number(cases.Count))} "
            + $"failures={Attribute(Number(cases.Count(c => c.Outcome == Outcome.Failed)))} "
            + $"errors={Attribute(Number(cases.Count(c => c.Outcome == Outcome.Error)))} "
            + $"skipped={Attribute(Number(cases.Count(c => c.Outcome == Outcome.Skipped)))}";

        output.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        output.WriteLine($"<testsuites name={Attribute("vpl")} {counts}>");
        output.WriteLine($"  <testsuite name={Attribute(suite)} {counts}>");
        output.WriteLine("    <properties>");

        foreach ((string name, string value) in properties)
        {
            output.WriteLine($"      <property name={Attribute(name)} value={Attribute(value)}/>");
        }

        output.WriteLine("    </properties>");

        foreach (TestCase testCase in cases)
        {
            WriteCase(output, suite, testCase);
        }

        output.WriteLine("  </testsuite>");
        output.WriteLine("</testsuites>");
    }

    private static void WriteCase(TextWriter output, string suite, TestCase testCase)
    {
        output.WriteLine($"    <testcase classname={Attribute(suite)} name={Attribute(testCase.Name)}>");

        // The lines go inside the element a reader shows for this outcome: the failure or error text
        // for a test that did not pass (Azure shows it as the stack trace), system-out otherwise.
        string body = Text(string.Join(output.NewLine, testCase.Lines));

        switch (testCase.Outcome)
        {
            case Outcome.Failed:
                output.WriteLine(
                    $"      <failure type={Attribute(testCase.Type ?? string.Empty)} message={Attribute(testCase.Message ?? string.Empty)}>{body}</failure>");
                break;
            case Outcome.Error:
                output.WriteLine(
                    $"      <error type={Attribute(testCase.Type ?? string.Empty)} message={Attribute(testCase.Message ?? string.Empty)}>{body}</error>");
                break;
            case Outcome.Skipped:
                output.WriteLine($"      <skipped message={Attribute(testCase.Message ?? string.Empty)}/>");
                output.WriteLine($"      <system-out>{body}</system-out>");
                break;
            default:
                output.WriteLine($"      <system-out>{body}</system-out>");
                break;
        }

        output.WriteLine("    </testcase>");
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(long? value) => value is { } known ? Number(known) : "null";

    /// <summary>An attribute value, quoted and escaped. This method owns the quotation marks.</summary>
    /// <remarks>
    /// The same arrangement as ReportJson.Quoted, for the reason measured there: a value that writes
    /// its own quotation marks can close them and add attributes of its own.
    /// </remarks>
    internal static string Attribute(string value) => $"\"{Escaped(value, inAttribute: true)}\"";

    /// <summary>Element text, escaped.</summary>
    internal static string Text(string value) => Escaped(value, inAttribute: false);

    /// <summary>Makes a string safe inside an XML 1.0 document, in ASCII.</summary>
    /// <remarks>
    /// Markup characters become entities and everything above ASCII becomes a character reference,
    /// a surrogate pair as the one code point it stands for.
    ///
    /// 🔴 A CHARACTER XML 1.0 CANNOT CARRY AT ALL - a control character other than tab, line feed and
    /// carriage return, a surrogate without its pair, U+FFFE, U+FFFF - is written as visible text, a
    /// backslash, the letter u and four hexadecimal digits, rather than dropped or replaced. A file
    /// name on NTFS can hold a lone surrogate, and a report that quietly turned it into a question
    /// mark would name a file that does not exist. ⚠️ The visible form cannot be told apart from the
    /// same six characters typed in the original, which is the price of keeping backslashes in Windows
    /// paths readable.
    ///
    /// Inside an attribute, tab, line feed and carriage return become references too, because a parser
    /// turns them into spaces there.
    /// </remarks>
    private static string Escaped(string value, bool inAttribute)
    {
        var builder = new StringBuilder(value.Length + 16);

        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];

            if (char.IsHighSurrogate(character) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                AppendReference(builder, char.ConvertToUtf32(character, value[index + 1]));
                index++;
            }
            else
            {
                AppendEscaped(builder, character, inAttribute);
            }
        }

        return builder.ToString();
    }

    /// <summary>One character that is not half of a pair, in the form its place needs.</summary>
    private static void AppendEscaped(StringBuilder builder, char character, bool inAttribute)
    {
        switch (character)
        {
            case '&':
                builder.Append("&amp;");
                break;

            case '<':
                builder.Append("&lt;");
                break;

            case '>':
                builder.Append("&gt;");
                break;

            case '"':
                builder.Append("&quot;");
                break;

            case '\t' or '\n' when !inAttribute:
                builder.Append(character);
                break;

            // A bare carriage return in text is turned into a line feed by every parser, so it
            // travels as a reference to arrive as itself.
            case '\t' or '\n' or '\r':
                AppendReference(builder, character);
                break;

            case < (char)0x20 or (>= (char)0xD800 and <= (char)0xDFFF) or (char)0xFFFE or (char)0xFFFF:
                builder.Append('\\').Append('u').Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
                break;

            case > (char)0x7E:
                AppendReference(builder, character);
                break;

            default:
                builder.Append(character);
                break;
        }
    }

    private static void AppendReference(StringBuilder builder, int codePoint) =>
        builder.Append("&#x").Append(codePoint.ToString("X", CultureInfo.InvariantCulture)).Append(';');

    private enum Outcome
    {
        Passed,
        Failed,
        Error,
        Skipped,
    }

    /// <summary>One test case as it will be written.</summary>
    /// <param name="Type">The type attribute of a failure or an error, null otherwise.</param>
    /// <param name="Message">The message attribute of a failure, an error or a skip, null otherwise.</param>
    /// <param name="Lines">What was measured, one fact per line, in the shape of the JSON report's keys.</param>
    private sealed record TestCase(string Name, Outcome Outcome, string? Type, string? Message, IReadOnlyList<string> Lines);
}
