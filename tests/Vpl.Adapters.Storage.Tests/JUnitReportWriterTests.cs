using System.Xml.Linq;
using Vpl.Adapters.Storage.Reports;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// The JUnit report says what the JSON report says, in the shape a CI test tab reads - ADR-63.
/// </summary>
/// <remarks>
/// Read back through an XML parser rather than compared as text, because what counts is what a CI
/// system makes of the document: which element a test case holds, what the message says, whether
/// the whole thing parses at all.
/// </remarks>
public sealed class JUnitReportWriterTests
{
    private const string Scenario = @"C:\Users\someone\scenarios\dying-pendrive.yaml";

    private static readonly FaultCounters NoCounters = new(0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static Verdict VerdictOf(
        string rule,
        VerdictStatus status,
        bool assertion = false,
        string reason = "someReason",
        params VerdictEvidence[] evidence) =>
        new() { RuleName = rule, Status = status, RaisedToAssertion = assertion, ReasonKey = reason, Evidence = evidence };

    private static FaultStepEvidence StepOf(int step, FaultStepFinding finding) =>
        new(step, "write-error", FaultKind.WriteError, 1024, finding == FaultStepFinding.TookEffect ? 2048 : null, NoCounters, finding);

    private static RunReport ReportWith(
        ExitCode code = ExitCode.Ok,
        IReadOnlyList<Verdict>? verdicts = null,
        IReadOnlyList<FaultStepEvidence>? steps = null) =>
        new(
            code,
            new RunOutcome
            {
                FaultsRequested = 1,
                FaultsInjected = 1,
                AssertionsFailed = 0,
                RulesFailed = 0,
                RulesBlocked = 0,
                RulesPassed = 0,
                RulesNotApplicable = 0,
            },
            LaunchStep.Ran(0),
            DeviceHold.None,
            steps ?? [],
            verdicts ?? [],
            new ScenarioMeta("name", "description", 42));

    private static string Written(RunReport report, string scenario = Scenario)
    {
        using var output = new StringWriter();
        JUnitReportWriter.Write(output, scenario, report);
        return output.ToString();
    }

    private static string WrittenRefused(ExitCode code)
    {
        using var output = new StringWriter();
        JUnitReportWriter.WriteRefused(output, Scenario, code);
        return output.ToString();
    }

    private static XElement Case(XDocument document, string name) =>
        document.Descendants("testcase").Single(element => (string?)element.Attribute("name") == name);

    // ----- the mapping ----------------------------------------------------------------------

    /// <summary>The shape each verdict has to take, as a CI system reads it.</summary>
    public enum Shape
    {
        Passing,
        PassingWithWarning,
        Failure,
        SkippedBlocked,
        SkippedNotApplicable,
    }

    /// <summary>Whether a written test case has the expected shape.</summary>
    /// <remarks>
    /// One check for the table and for the canary below, so the canary proves THIS check can fail.
    /// </remarks>
    private static bool HasShape(XElement testCase, Shape shape)
    {
        bool failure = testCase.Element("failure") is not null;
        bool error = testCase.Element("error") is not null;
        string? skipped = (string?)testCase.Element("skipped")?.Attribute("message");
        string output = (string?)testCase.Element("system-out") ?? string.Empty;
        bool warned = output.StartsWith("WARNING", StringComparison.Ordinal);

        return shape switch
        {
            Shape.Passing => !failure && !error && skipped is null && !warned,
            Shape.PassingWithWarning => !failure && !error && skipped is null && warned,
            Shape.Failure => failure && !error && skipped is null,
            Shape.SkippedBlocked => !failure && !error && skipped is not null && skipped.StartsWith("blocked: ", StringComparison.Ordinal),
            Shape.SkippedNotApplicable => !failure && !error && skipped is not null && skipped.StartsWith("notApplicable: ", StringComparison.Ordinal),
            _ => false,
        };
    }

    /// <summary>
    /// The mapping the owner decided 2026-11-30: a warning passes with WARNING in its output, an
    /// assertion that broke fails, and the two results that are not a judgement are skipped with
    /// their own word first.
    /// </summary>
    [Theory]
    [InlineData(VerdictStatus.Passed, false, Shape.Passing)]
    [InlineData(VerdictStatus.Passed, true, Shape.Passing)]
    [InlineData(VerdictStatus.Failed, false, Shape.PassingWithWarning)]
    [InlineData(VerdictStatus.Failed, true, Shape.Failure)]
    [InlineData(VerdictStatus.Blocked, false, Shape.SkippedBlocked)]
    [InlineData(VerdictStatus.Blocked, true, Shape.SkippedBlocked)]
    [InlineData(VerdictStatus.NotApplicable, false, Shape.SkippedNotApplicable)]
    public void EachVerdictTakesTheShapeACiSystemReadsForIt(VerdictStatus status, bool assertion, Shape shape)
    {
        XDocument document = XDocument.Parse(Written(ReportWith(verdicts: [VerdictOf("data-integrity", status, assertion)])));

        XElement testCase = Case(document, "rule data-integrity");

        Assert.True(HasShape(testCase, shape), $"{status} with assertion {assertion} was written as:{Environment.NewLine}{testCase}");
    }

    /// <summary>
    /// 🔴 THE CANARY: the check above must refuse the two mistakes it exists for - a warning turned
    /// red, and blocked written with notApplicable's word.
    /// </summary>
    [Fact]
    public void TheShapeCheckRejectsAWarningWrittenAsAFailureAndBlockedWrittenAsNotApplicable()
    {
        XElement warningAsFailure = XElement.Parse(
            "<testcase name=\"rule x\"><failure message=\"r\">status: failed</failure></testcase>");
        XElement blockedAsNotApplicable = XElement.Parse(
            "<testcase name=\"rule x\"><skipped message=\"notApplicable: r\"/></testcase>");

        Assert.False(HasShape(warningAsFailure, Shape.PassingWithWarning));
        Assert.False(HasShape(blockedAsNotApplicable, Shape.SkippedBlocked));
    }

    [Fact]
    public void AFailedAssertionCarriesItsReasonAndItsEvidence()
    {
        string xml = Written(ReportWith(verdicts:
        [
            VerdictOf("partial-file-left", VerdictStatus.Failed, assertion: true, reason: "partialFileFound",
                evidence: [new VerdictEvidence("path", @"E:\photos\IMG_0001.JPG")]),
        ]));

        XElement failure = Case(XDocument.Parse(xml), "rule partial-file-left").Element("failure")!;

        Assert.Equal("assertion", (string?)failure.Attribute("type"));
        Assert.Equal("partialFileFound", (string?)failure.Attribute("message"));
        Assert.Contains(@"evidence.path: E:\photos\IMG_0001.JPG", failure.Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FaultStepFinding.TookEffect, false)]
    [InlineData(FaultStepFinding.ThresholdNotReached, true)]
    [InlineData(FaultStepFinding.NotArmed, true)]
    [InlineData(FaultStepFinding.SwitchNotCompleted, true)]
    public void AStepThatDidNotTakeEffectIsAnError(FaultStepFinding finding, bool isError)
    {
        XElement testCase = Case(XDocument.Parse(Written(ReportWith(steps: [StepOf(1, finding)]))), "faultStep 1 write-error");
        XElement? error = testCase.Element("error");

        Assert.Equal(isError, error is not null);

        if (error is not null)
        {
            Assert.Equal("faultNotInjected", (string?)error.Attribute("type"));
            Assert.False(string.IsNullOrEmpty((string?)error.Attribute("message")));
        }
    }

    /// <summary>
    /// The run's own test case is an error exactly when the run did not end on its own terms: the
    /// tool, a safety refusal or an interruption. 10, 11 and 12 are told by the rules and the steps.
    /// </summary>
    [Theory]
    [InlineData(ExitCode.Ok, false)]
    [InlineData(ExitCode.AssertionFailed, false)]
    [InlineData(ExitCode.NotEvaluable, false)]
    [InlineData(ExitCode.FaultNotInjected, false)]
    [InlineData(ExitCode.Runtime, true)]
    [InlineData(ExitCode.Io, true)]
    [InlineData(ExitCode.UnsafeTarget, true)]
    [InlineData(ExitCode.LaunchRefused, true)]
    [InlineData(ExitCode.Interrupted, true)]
    [InlineData(ExitCode.Terminated, true)]
    public void TheRunCaseIsAnErrorWhenTheRunDidNotEndOnItsOwnTerms(ExitCode code, bool isError)
    {
        XElement run = Case(XDocument.Parse(Written(ReportWith(code))), JUnitReportWriter.RunCaseName);
        XElement? error = run.Element("error");

        Assert.Equal(isError, error is not null);

        if (error is not null)
        {
            Assert.Equal(ExitCodeNames.Contract(code), (string?)error.Attribute("type"));
        }
    }

    // ----- the document ---------------------------------------------------------------------

    [Fact]
    public void TheCountsAgreeWithTheTestCases()
    {
        XDocument document = XDocument.Parse(Written(ReportWith(
            ExitCode.FaultNotInjected,
            verdicts:
            [
                VerdictOf("a", VerdictStatus.Passed),
                VerdictOf("b", VerdictStatus.Failed, assertion: true),
                VerdictOf("c", VerdictStatus.Failed),
                VerdictOf("d", VerdictStatus.Blocked),
                VerdictOf("e", VerdictStatus.NotApplicable),
            ],
            steps: [StepOf(1, FaultStepFinding.TookEffect), StepOf(2, FaultStepFinding.NoEffect)])));

        foreach (XElement counted in new[] { document.Root!, document.Root!.Element("testsuite")! })
        {
            Assert.Equal("8", (string?)counted.Attribute("tests"));
            Assert.Equal("1", (string?)counted.Attribute("failures"));
            Assert.Equal("1", (string?)counted.Attribute("errors"));
            Assert.Equal("2", (string?)counted.Attribute("skipped"));
        }
    }

    [Fact]
    public void TheSuiteCarriesTheExitCodeAndTheSeed()
    {
        XElement suite = XDocument.Parse(Written(ReportWith(ExitCode.NotEvaluable))).Root!.Element("testsuite")!;
        Dictionary<string, string> properties = suite.Element("properties")!.Elements("property")
            .ToDictionary(element => (string)element.Attribute("name")!, element => (string)element.Attribute("value")!);

        Assert.Equal("11", properties["vpl.exitCode"]);
        Assert.Equal("NOT_EVALUABLE", properties["vpl.exitCodeName"]);
        Assert.Equal("42", properties["vpl.scenarioSeed"]);
    }

    /// <summary>
    /// A refused run still writes a document, so a CI workspace kept between builds cannot show the
    /// last build's results for a run that never happened.
    /// </summary>
    [Fact]
    public void ARefusedRunIsOneErrorNamingItsExitCode()
    {
        XDocument document = XDocument.Parse(WrittenRefused(ExitCode.Config));

        XElement only = Assert.Single(document.Descendants("testcase"));
        XElement error = only.Element("error")!;

        Assert.Equal(JUnitReportWriter.RunCaseName, (string?)only.Attribute("name"));
        Assert.Equal("CONFIG", (string?)error.Attribute("type"));
        Assert.Contains("refusedBeforeStart", (string?)error.Attribute("message"), StringComparison.Ordinal);
        Assert.Equal("1", (string?)document.Root!.Attribute("errors"));
    }

    /// <summary>The scenario is named by its file name alone. The folder carries an account name.</summary>
    [Theory]
    [InlineData(@"C:\Users\someone\scenarios\dying-pendrive.yaml", "vpl.dying-pendrive")]
    [InlineData("scenarios/my.slow.disk.yaml", "vpl.my_slow_disk")]
    [InlineData("", "vpl.scenario")]
    [InlineData("   ", "vpl.scenario")]
    public void TheSuiteIsNamedByTheFileNameWithoutItsFolder(string path, string suite)
    {
        string xml = Written(ReportWith(), path);
        XDocument document = XDocument.Parse(xml);

        Assert.Equal(suite, (string?)document.Root!.Element("testsuite")!.Attribute("name"));
        Assert.All(document.Descendants("testcase"), testCase => Assert.Equal(suite, (string?)testCase.Attribute("classname")));
        Assert.DoesNotContain("someone", xml, StringComparison.Ordinal);
    }

    /// <summary>No times anywhere: two runs of one scenario give one document (D24).</summary>
    [Fact]
    public void TheDocumentHasNoTimesAndIsTheSameEveryTime()
    {
        RunReport report = ReportWith(verdicts: [VerdictOf("a", VerdictStatus.Passed)], steps: [StepOf(1, FaultStepFinding.TookEffect)]);

        string first = Written(report);

        Assert.Equal(first, Written(report));
        Assert.DoesNotContain("time=", first, StringComparison.Ordinal);
        Assert.DoesNotContain("timestamp=", first, StringComparison.Ordinal);
    }

    // ----- escaping -------------------------------------------------------------------------

    /// <summary>
    /// A value that writes markup of its own does not add attributes or elements: it arrives as the
    /// text it was.
    /// </summary>
    [Fact]
    public void MarkupInAValueStaysText()
    {
        const string hostile = "x\" injected=\"yes\"><failure message=\"planted\"/><x a=\"&";

        string xml = Written(ReportWith(verdicts:
            [VerdictOf("a", VerdictStatus.NotApplicable, reason: hostile, evidence: [new VerdictEvidence("label", hostile)])]));
        XElement testCase = Case(XDocument.Parse(xml), "rule a");

        Assert.Null(testCase.Element("failure"));
        Assert.Single(testCase.Element("skipped")!.Attributes());
        Assert.Equal("notApplicable: " + hostile, (string?)testCase.Element("skipped")!.Attribute("message"));
        Assert.Contains("evidence.label: " + hostile, testCase.Element("system-out")!.Value, StringComparison.Ordinal);
    }

    /// <summary>
    /// Everything above ASCII travels as a character reference and comes back as itself, so the
    /// document means the same whatever encoding the channel declares.
    /// </summary>
    [Fact]
    public void TheDocumentIsAsciiAndCharactersAboveItComeBackAsThemselves()
    {
        string polish = new string([(char)0x7A, (char)0x61, (char)0x17C, (char)0xF3, (char)0x142, (char)0x107]);
        string emoji = char.ConvertFromUtf32(0x1F4BE);
        string label = polish + " " + emoji;

        string xml = Written(ReportWith(verdicts: [VerdictOf("a", VerdictStatus.Passed, evidence: [new VerdictEvidence("label", label)])]));

        Assert.All(xml, character => Assert.True(character <= (char)0x7E, $"U+{(int)character:X4} was written as itself."));
        Assert.Contains("evidence.label: " + label, Case(XDocument.Parse(xml), "rule a").Element("system-out")!.Value, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A character XML cannot carry at all is written as visible text rather than dropped or
    /// replaced - a file name with a lone surrogate must not turn into the name of a different file.
    /// </summary>
    [Fact]
    public void ACharacterXmlCannotCarryIsWrittenAsVisibleText()
    {
        string lone = ((char)0xD800).ToString();
        string control = ((char)0x01).ToString();
        string value = "a" + lone + "b" + control + "c";

        string xml = Written(ReportWith(verdicts: [VerdictOf("a", VerdictStatus.Passed, evidence: [new VerdictEvidence("file", value)])]));
        string text = Case(XDocument.Parse(xml), "rule a").Element("system-out")!.Value;

        string visibleLone = "\\" + "u" + "D800";
        string visibleControl = "\\" + "u" + "0001";

        Assert.Contains("evidence.file: a" + visibleLone + "b" + visibleControl + "c", text, StringComparison.Ordinal);
    }

    /// <summary>A line break inside an attribute survives the parser instead of becoming a space.</summary>
    [Fact]
    public void ALineBreakInAMessageSurvives()
    {
        string reason = "first" + "\n" + "second";

        string xml = Written(ReportWith(verdicts: [VerdictOf("a", VerdictStatus.Blocked, reason: reason)]));

        Assert.Equal("blocked: " + reason, (string?)Case(XDocument.Parse(xml), "rule a").Element("skipped")!.Attribute("message"));
    }
}
