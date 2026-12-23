using System.Text.Json;
using System.Xml.Linq;
using CsCheck;
using Vpl.Adapters.Storage.Reports;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>Both reports stay readable whatever text the scenario carried into them.</summary>
/// <remarks>The reader is not ours on purpose: a pipeline opens these files with its own.</remarks>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class ReportFuzzTests
{
    [Fact]
    public void TheRunReportIsJsonThatCarriesTheTextUnchanged() =>
        Texts.Holds(
            2_000,
            text =>
            {
                using var output = new StringWriter();
                RunReportWriter.WriteMachineReport(output, ReportWith(text));
                using JsonDocument read = JsonDocument.Parse(output.ToString());
                Assert.Contains(text, StringsIn(read.RootElement));
            },
            Inputs.Show);

    [Fact]
    public void TheJUnitReportIsXmlInPlainAscii() =>
        Inputs.Text(40).Holds(
            2_000,
            text =>
            {
                using var output = new StringWriter();
                JUnitReportWriter.Write(output, text, ReportWith(text));
                string written = output.ToString();
                Assert.True(written.All(char.IsAscii), "a character outside ASCII reached the file");
                Assert.NotEmpty(XDocument.Parse(written).Descendants("testcase"));
            },
            Inputs.Show);

    /// <summary>Whole text only: half of a surrogate pair is not text a JSON reader can give back.</summary>
    private static Gen<string> Texts => Inputs.WholeText(40).Where(text => text.Length > 0);

    private static IEnumerable<string> StringsIn(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(field => StringsIn(field.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(StringsIn),
        JsonValueKind.String => [element.GetString()!],
        _ => [],
    };

    private static RunReport ReportWith(string text) =>
        new(
            ExitCode.AssertionFailed,
            new RunOutcome
            {
                FaultsRequested = 1,
                FaultsInjected = 1,
                AssertionsFailed = 1,
                RulesFailed = 1,
                RulesBlocked = 0,
                RulesPassed = 0,
                RulesNotApplicable = 0,
            },
            LaunchStep.Ran(0),
            DeviceHold.None with
            {
                Files = new FilesOnDevice(
                    null, new MediumEvidence(MediumCheck.Complete, [], 1, [new MediumFile(text, MediumFileState.Missing, null, true, false)])),
            },
            [new FaultStepEvidence(1, text, FaultKind.WriteError, 0, 0, new FaultCounters(0, 0, 0, 0, 0, 0, 0, 0, 0), FaultStepFinding.TookEffect)],
            [new Verdict { RuleName = text, Status = VerdictStatus.Failed, RaisedToAssertion = true, ReasonKey = text, Evidence = [] }],
            new ScenarioMeta(text, text, 42));
}
