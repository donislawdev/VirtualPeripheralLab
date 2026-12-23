using System.Text.Json;
using Vpl.Adapters.Storage.Reports;
using Vpl.Core;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>The machine report carries what the input-output monitor saw, in the keys ADR-67 decided.</summary>
/// <remarks>
/// Read back through a JSON parser rather than compared as text, because what counts is what a
/// pipeline makes of the document: that it parses, which key holds which value, and that a missing
/// monitor is null rather than an object of zeroes.
/// </remarks>
public sealed class RunReportMonitorTests
{
    /// <summary>One tick a microsecond, so a number of ticks reads as microseconds in the report.</summary>
    private static readonly RunClockAnchor Clock =
        new(new RunInstant(1_000_000), 1_000_000, new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

    private static RunInstant At(double seconds) => new(1_000_000 + (long)(seconds * 1_000_000));

    private static RunReport ReportWith(MonitorEvidence? monitor) =>
        new(
            ExitCode.Ok,
            new RunOutcome
            {
                FaultsRequested = 0,
                FaultsInjected = 0,
                AssertionsFailed = 0,
                RulesFailed = 0,
                RulesBlocked = 0,
                RulesPassed = 0,
                RulesNotApplicable = 0,
            },
            LaunchStep.Ran(0),
            DeviceHold.None with { Files = new FilesOnDevice(monitor, null) },
            [],
            [],
            new ScenarioMeta("name", "description", 42))
        {
            Clock = Clock,
        };

    private static JsonElement Monitor(RunReport report)
    {
        using var output = new StringWriter();
        RunReportWriter.WriteMachineReport(output, report);
        using JsonDocument document = JsonDocument.Parse(output.ToString());
        return document.RootElement.GetProperty("monitor").Clone();
    }

    [Fact]
    public void ARunWithoutTheMonitorSaysNullRatherThanZeroes()
    {
        Assert.Equal(JsonValueKind.Null, Monitor(ReportWith(null)).ValueKind);
    }

    [Fact]
    public void EveryKeyCarriesWhatTheEvidenceSays()
    {
        var evidence = new MonitorEvidence(
            MonitorCoverage.Incomplete,
            [MonitorCoverageReason.EventsLost, MonitorCoverageReason.RootNotSeen],
            3,
            1,
            At(1.5),
            At(12.25),
            [
                new MonitoredProcess(4321, 1200, "cmd.exe", true, At(2), At(9.5), 0, false, false),
                new MonitoredProcess(4400, 4321, "writer.exe", false, At(2.5), null, null, true, true),
            ],
            [
                new MonitoredFile(@"logs\out.txt", 4096, 512, 2, 0xC000007F, 1, 300, 1000, false),
                new MonitoredFile(@"\", 0, 0, 0, null, 0, 0, null, true),
            ],
            7,
            new OutsideDeviceActivity(11, 22, 33));

        JsonElement monitor = Monitor(ReportWith(evidence));

        Assert.Equal("incomplete", monitor.GetProperty("coverage").GetString());
        Assert.Equal(
            ["eventsLost", "rootNotSeen"],
            monitor.GetProperty("coverageReasons").EnumerateArray().Select(reason => reason.GetString()));
        Assert.Equal(3, monitor.GetProperty("eventsLost").GetInt64());
        Assert.Equal(1, monitor.GetProperty("buffersLost").GetInt64());
        Assert.Equal(1.5, monitor.GetProperty("startedAtSeconds").GetDouble());
        Assert.Equal(12.25, monitor.GetProperty("stoppedAtSeconds").GetDouble());
        Assert.Equal(7, monitor.GetProperty("filesOmitted").GetInt32());

        JsonElement[] processes = [.. monitor.GetProperty("processes").EnumerateArray()];
        Assert.Equal(2, processes.Length);
        Assert.Equal(4321, processes[0].GetProperty("processId").GetInt32());
        Assert.Equal(1200, processes[0].GetProperty("parentProcessId").GetInt32());
        Assert.Equal("cmd.exe", processes[0].GetProperty("image").GetString());
        Assert.True(processes[0].GetProperty("root").GetBoolean());
        Assert.Equal(2, processes[0].GetProperty("startedAtSeconds").GetDouble());
        Assert.Equal(9.5, processes[0].GetProperty("endedAtSeconds").GetDouble());
        Assert.Equal(0, processes[0].GetProperty("exitCode").GetInt32());
        Assert.False(processes[0].GetProperty("aliveAtEvidenceClose").GetBoolean());
        Assert.False(processes[0].GetProperty("aliveAtRelease").GetBoolean());
        Assert.Equal(JsonValueKind.Null, processes[1].GetProperty("endedAtSeconds").ValueKind);
        Assert.Equal(JsonValueKind.Null, processes[1].GetProperty("exitCode").ValueKind);
        Assert.True(processes[1].GetProperty("aliveAtEvidenceClose").GetBoolean());
        Assert.True(processes[1].GetProperty("aliveAtRelease").GetBoolean());

        JsonElement[] files = [.. monitor.GetProperty("files").EnumerateArray()];
        Assert.Equal(2, files.Length);
        Assert.Equal(@"logs\out.txt", files[0].GetProperty("path").GetString());
        Assert.Equal(4096, files[0].GetProperty("bytesWrittenByApplication").GetInt64());
        Assert.Equal(512, files[0].GetProperty("bytesReadByApplication").GetInt64());
        Assert.Equal(2, files[0].GetProperty("failedOperationsOfApplication").GetInt32());
        Assert.Equal("0xC000007F", files[0].GetProperty("firstFailureStatus").GetString());
        Assert.Equal(1, files[0].GetProperty("flushesByApplication").GetInt32());
        Assert.Equal(300, files[0].GetProperty("bytesWrittenByOthers").GetInt64());
        Assert.Equal(1000, files[0].GetProperty("bytesWrittenAfterApplicationEnded").GetInt64());
        Assert.False(files[0].GetProperty("deleted").GetBoolean());
        Assert.Equal(@"\", files[1].GetProperty("path").GetString());
        Assert.Equal(JsonValueKind.Null, files[1].GetProperty("firstFailureStatus").ValueKind);
        Assert.Equal(JsonValueKind.Null, files[1].GetProperty("bytesWrittenAfterApplicationEnded").ValueKind);
        Assert.True(files[1].GetProperty("deleted").GetBoolean());

        JsonElement outside = monitor.GetProperty("outsideDevice");
        Assert.Equal(11, outside.GetProperty("filesOpened").GetInt64());
        Assert.Equal(22, outside.GetProperty("bytesWritten").GetInt64());
        Assert.Equal(33, outside.GetProperty("bytesRead").GetInt64());
    }

    /// <summary>Each file says how much of what the application wrote nobody in it flushed - ADR-71.</summary>
    [Fact]
    public void AFileSaysHowManyBytesWereWrittenAfterTheLastFlush()
    {
        var evidence = new MonitorEvidence(
            MonitorCoverage.Complete, [], 0, 0, At(0), At(9), [],
            [new MonitoredFile("a.bin", 4096, 0, 0, null, 1, 0, 0, false) { BytesWrittenAfterLastFlush = 96 }],
            0,
            new OutsideDeviceActivity(0, 0, 0));

        JsonElement file = Assert.Single(Monitor(ReportWith(evidence)).GetProperty("files").EnumerateArray());

        Assert.Equal(96, file.GetProperty("bytesWrittenAfterLastFlush").GetInt64());
    }

    /// <summary>A monitor that saw nothing still writes a document a parser takes: empty lists, not missing ones.</summary>
    [Fact]
    public void AMonitorThatDidNotStartWritesEmptyListsAndNullInstants()
    {
        var evidence = new MonitorEvidence(
            MonitorCoverage.NotStarted, [MonitorCoverageReason.AccessDenied], 0, 0, null, null, [], [], 0,
            new OutsideDeviceActivity(0, 0, 0));

        JsonElement monitor = Monitor(ReportWith(evidence));

        Assert.Equal("notStarted", monitor.GetProperty("coverage").GetString());
        Assert.Equal("accessDenied", monitor.GetProperty("coverageReasons")[0].GetString());
        Assert.Equal(JsonValueKind.Null, monitor.GetProperty("startedAtSeconds").ValueKind);
        Assert.Equal(0, monitor.GetProperty("processes").GetArrayLength());
        Assert.Equal(0, monitor.GetProperty("files").GetArrayLength());
    }

    /// <summary>Every coverage word and every reason word has its own spelling, none taken from the enum by accident.</summary>
    [Fact]
    public void EveryMonitorWordIsSpelledOnceAndDistinctly()
    {
        string[] coverage = [.. Enum.GetValues<MonitorCoverage>().Select(MonitorWords.Of)];
        string[] reasons = [.. Enum.GetValues<MonitorCoverageReason>().Select(MonitorWords.Of)];

        Assert.Equal(coverage.Length, coverage.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(reasons.Length, reasons.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            ["accessDenied", "sessionNotStarted", "eventsLost", "unknownEventLayout", "clockMismatch",
             "outOfOrder", "rootNotSeen", "sessionEndedEarly"],
            reasons);
    }
}
