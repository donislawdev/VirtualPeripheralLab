using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>A saved session, read back by the reader every scenario goes through - ADR-78 point 9.</summary>
public sealed class SessionScenarioTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("vpl-session-");

    private static readonly DeviceProperties Device = new()
    {
        SizeBytes = 536870912,
        SectorSize = SectorSizeKind.Native512,
        FileSystem = "exFAT",
        Removable = true,
        VolumeLabel = "VPL",
        DriveLetter = RequestedDriveLetter.Auto,
    };

    private static readonly SessionStep[] Steps =
    [
        new(Fault("write-error", new KeyValuePair<string, string>("oneIn", "5")), 0),
        new(Fault("latency", new KeyValuePair<string, string>("delayMs", "250")), 1048576),
        new(Fault("no-space", new KeyValuePair<string, string>("freeBytes", "4096")), 2097152),
    ];

    public void Dispose() => this.folder.Delete(recursive: true);

    [Fact]
    public void TheFaultsComeBackAsTheyWere()
    {
        IReadOnlyList<TimelineStep> read = Timeline.Read(Reopened(Device, Steps, "a", "b"));

        Assert.All(read, step => Assert.True(step.IsCarriable, string.Join(", ", step.RefusalKeys)));
        Assert.Equal(
            Steps.Select(step => (step.Fault.Name, step.Fault.Kind, step.Fault.Parameters, step.Fault.Frequency, step.ThresholdBytes)),
            read.Select(step => (step.FaultName!, step.Kind, step.Parameters, step.Frequency, step.Trigger!.Value.ThresholdBytes)));
    }

    /// <summary>Whole, so a property added to the device and forgotten in the file is found here.</summary>
    [Theory]
    [InlineData(SectorSizeKind.Native512, true, 'E')]
    [InlineData(SectorSizeKind.Native4K, false, null)]
    public void TheDeviceComesBackWhole(SectorSizeKind sectors, bool removable, char? letter)
    {
        DeviceProperties device = Device with
        {
            SectorSize = sectors,
            Removable = removable,
            DeclaredSizeBytes = 1073741824,
            DriveLetter = letter is { } wanted ? RequestedDriveLetter.Exactly(wanted) : RequestedDriveLetter.None,
        };

        DeviceReadResult read = DeviceSection.Read(Reopened(device, [], "a", "b"));

        Assert.Equal(device, read.Properties);
    }

    [Theory]
    [InlineData("a: b # c")]
    [InlineData("quote \" and backslash \\ and 'single'")]
    [InlineData("two\nlines\tand a tab")]
    [InlineData("za\u017C\u00F3\u0142\u0107 \U0001F389 \u2028 \u0007")]
    [InlineData("- {[&*!|>%@`")]
    public void AnyWordsOfAPersonComeBackAsTheyWere(string words)
    {
        MetaReadResult read = MetaSection.Read(Reopened(Device with { VolumeLabel = words }, Steps, words, words));

        Assert.Equal(new ScenarioMeta(words, words, SessionScenario.Seed), read.Meta);
        Assert.Equal(words, DeviceSection.Read(Reopened(Device with { VolumeLabel = words }, Steps, words, words)).Properties?.VolumeLabel);
    }

    /// <summary>Not a scenario with nothing in it by accident: it makes a healthy device, as plain-pendrive does.</summary>
    [Fact]
    public void ASessionWithoutFaultsMakesAHealthyDevice() => Assert.Empty(Timeline.Read(Reopened(Device, [], "a", "b")));

    private static FaultByHand Fault(string name, params KeyValuePair<string, string>[] settings) =>
        FaultByHand.Read(name, settings, Device).Fault!;

    /// <summary>Through a real file, because that is where an encoding could still go wrong.</summary>
    private DocumentNode Reopened(DeviceProperties device, IReadOnlyList<SessionStep> steps, string name, string description)
    {
        string text = SessionScenario.Compose(device, steps, name, description);
        string path = Path.Combine(this.folder.FullName, $"{Guid.NewGuid():N}.yaml");
        AtomicFile.WriteText(path, writer => writer.Write(text), replace: false);
        ScenarioLoadResult read = ScenarioFile.Load(path);

        Assert.True(read.IsLoaded, $"{read.Failure}{Environment.NewLine}{text}");
        return read.Document!;
    }
}
