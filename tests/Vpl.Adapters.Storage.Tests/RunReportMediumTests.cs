using System.Text.Json;
using Vpl.Adapters.Storage.Reports;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>The machine report says what the device still held once it was plugged in again, in the keys ADR-75 decided.</summary>
/// <remarks>Read back through a JSON parser, for the reason RunReportMonitorTests gives.</remarks>
public sealed class RunReportMediumTests
{
    private static JsonElement Medium(MediumEvidence? medium)
    {
        var report = new RunReport(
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
            DeviceHold.None with { Files = new FilesOnDevice(null, medium) }, [], [], new ScenarioMeta("name", "description", 42));
        using var output = new StringWriter();
        RunReportWriter.WriteMachineReport(output, report);
        using JsonDocument document = JsonDocument.Parse(output.ToString());
        return document.RootElement.GetProperty("medium").Clone();
    }

    private static string?[] Keys(JsonElement element) => [.. element.EnumerateObject().Select(property => property.Name)];

    [Fact]
    public void ARunWithoutAnApplicationOnADeviceSaysNullRatherThanNothingLost() =>
        Assert.Equal(JsonValueKind.Null, Medium(null).ValueKind);

    [Fact]
    public void ADeviceThatKeptEverythingSaysTheCheckWasNotNeeded()
    {
        JsonElement medium = Medium(new MediumEvidence(MediumCheck.NotNeeded, [], 0, []));

        Assert.Equal(["check", "checkReasons", "bytesNotKept", "files", "filesOmitted"], Keys(medium));
        Assert.Equal("notNeeded", medium.GetProperty("check").GetString());
        Assert.Equal(0, medium.GetProperty("checkReasons").GetArrayLength());
        Assert.Equal(0, medium.GetProperty("files").GetArrayLength());
    }

    [Fact]
    public void EveryKeyCarriesWhatTheEvidenceSays()
    {
        JsonElement medium = Medium(new MediumEvidence(
            MediumCheck.Incomplete, [MediumCheckReason.FilesUnreadable, MediumCheckReason.TooManyPlaces], 73728,
            [
                new MediumFile(@"photos\holiday ""1"".jpg", MediumFileState.Damaged, 65536, true, false),
                new MediumFile("other.txt", MediumFileState.Missing, null, null, null),
            ]));

        Assert.Equal("incomplete", medium.GetProperty("check").GetString());
        Assert.Equal(["filesUnreadable", "tooManyPlaces"], medium.GetProperty("checkReasons").EnumerateArray().Select(reason => reason.GetString()));
        Assert.Equal(73728, medium.GetProperty("bytesNotKept").GetInt64());
        Assert.Equal(0, medium.GetProperty("filesOmitted").GetInt32());

        JsonElement[] files = [.. medium.GetProperty("files").EnumerateArray()];
        Assert.Equal(["path", "state", "firstLostByte", "writtenByApplication", "applicationWasTold"], Keys(files[0]));
        Assert.Equal(@"photos\holiday ""1"".jpg", files[0].GetProperty("path").GetString());
        Assert.Equal("damaged", files[0].GetProperty("state").GetString());
        Assert.Equal(65536, files[0].GetProperty("firstLostByte").GetInt64());
        Assert.True(files[0].GetProperty("writtenByApplication").GetBoolean());
        Assert.False(files[0].GetProperty("applicationWasTold").GetBoolean());

        // Unknown is its own answer in all three: never zero, and never "no".
        Assert.Equal("missing", files[1].GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, files[1].GetProperty("firstLostByte").ValueKind);
        Assert.Equal(JsonValueKind.Null, files[1].GetProperty("writtenByApplication").ValueKind);
        Assert.Equal(JsonValueKind.Null, files[1].GetProperty("applicationWasTold").ValueKind);
    }

    /// <summary>A folder can hold thousands of lost files. The list ends, and says how many it left out.</summary>
    [Fact]
    public void ALongListIsCutAndCountsWhatItLeftOut()
    {
        MediumFile[] files =
            [.. Enumerable.Range(0, MediumEvidence.FileLimit + 7).Select(index => new MediumFile($"{index}.txt", MediumFileState.Missing, null, true, false))];

        JsonElement medium = Medium(new MediumEvidence(MediumCheck.Complete, [], 512, files));

        Assert.Equal(MediumEvidence.FileLimit, medium.GetProperty("files").GetArrayLength());
        Assert.Equal(7, medium.GetProperty("filesOmitted").GetInt32());
    }
}
