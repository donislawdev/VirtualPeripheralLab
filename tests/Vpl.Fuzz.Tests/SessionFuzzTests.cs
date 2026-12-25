using CsCheck;
using Vpl.Adapters.Storage;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Vpl.Core.Sessions;
using Vpl.Gui;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>What reaches a manual session through standard input, and what it writes to a file from that.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class SessionFuzzTests
{
    private static readonly DeviceProperties Device = new()
    {
        SizeBytes = 536870912,
        SectorSize = SectorSizeKind.Native512,
        FileSystem = "exFAT",
        Removable = true,
        DriveLetter = RequestedDriveLetter.Auto,
    };

    private static readonly Gen<string> Name = Gen.OneOf(
        Gen.OneOf("write-error", "silent-corruption", "write-protect", "latency", "unflushed-write-cache", "no-space", "abrupt-disconnect"),
        Gen.OneOf([.. SessionCommand.Words.Keys]),
        Inputs.Text(12));

    private static readonly Gen<string> Value = Gen.OneOf(
        Gen.OneOf("", "0", "1", "2", "5", "-1", "+3", "20000", "20001", "536870912", "536870913", "9223372036854775808", "\u0665", "5MB", "512mb", "1KBB"),
        Gen.Int[0, 40000].Select(number => $"{number}"),
        Inputs.Text(6));

    private static readonly Gen<string> Setting = Gen.Select(
        Gen.OneOf("delayMs", "freeBytes", "oneIn", "seconds", "bytesWritten", "delayms", ""), Gen.OneOf("=", " ", "=="), Value,
        (name, sign, value) => $"{name}{sign}{value}");

    private static readonly Gen<string> Line = Gen.Select(
        Name, Setting.Array[0, 3], Gen.OneOf(" ", "\t", "  "), (name, settings, blank) => string.Join(blank, [name, .. settings]));

    /// <summary>
    /// Whatever is typed is either understood whole or refused with a reason, and a fault it switches on is one a
    /// scenario can hold. A line half understood would break the device in a way nobody asked for.
    /// </summary>
    [Fact]
    public void ALineIsUnderstoodWholeOrRefusedWithAReason() =>
        Gen.OneOf(Line, Inputs.Text(80)).Holds(
            10_000,
            line =>
            {
                SessionCommand command = SessionCommand.Parse(line, Device);

                Assert.Equal(command.Request == SessionRequest.Refused, command.Refusal is { MessageKey.Length: > 0 });
                Assert.Equal(command.Request == SessionRequest.SwitchOn, command.Fault is not null);
                Assert.Equal(command.Request == SessionRequest.Save, command.Path is { Length: > 0 });

                if (command.Fault is { } fault)
                {
                    // No free space at all is what no-space means without the setting, so typing it leaves no trace.
                    int typed = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length - 1;
                    int unseen = fault is { Kind: FaultKind.NoSpace, Parameters.FreeBytes: 0 } ? 1 : 0;
                    Assert.InRange(typed - Settings(fault), 0, unseen);
                    TimelineStep read = Assert.Single(Reopened([new SessionStep(fault, 0)], "a", "b").Steps);
                    Assert.True(read.IsCarriable, string.Join(", ", read.RefusalKeys));
                    Assert.Equal((fault.Kind, fault.Parameters, fault.Frequency), (read.Kind, read.Parameters, read.Frequency));
                }
            },
            Inputs.Show);

    /// <summary>A name and a description are a person's own words, and any of them come back from the file.</summary>
    [Fact]
    public void AnyWordsSurviveTheFile() =>
        Gen.Select(Inputs.WholeText(30), Inputs.WholeText(60)).Where((name, about) => Said(name) && Said(about)).Holds(
            3_000,
            words => Assert.Equal((words.Item1, words.Item2), Reopened([], words.Item1, words.Item2).Words),
            words => $"{Inputs.Show(words.Item1)} {Inputs.Show(words.Item2)}");

    /// <summary>
    /// The argument that carries the chosen device into a window with administrator rights gives a device on offer
    /// whatever stands in it, and what the window wrote itself comes back whole.
    /// </summary>
    [Fact]
    public void AnyArgumentGivesADeviceThatIsOnOffer() =>
        Gen.OneOf(
            Inputs.Text(60),
            Gen.Select(
                Gen.OneOf("UsbDrive", "FixedDisk", "FromScenario", "0", ""),
                Gen.OneOf("67108864", "536870912", "-1", "9999999999999999999", ""),
                Gen.OneOf("exFAT", "NTFS", "RAW", ""),
                Inputs.Text(40),
                (sort, size, fileSystem, label) => $"{sort}:{size}:{fileSystem}:{label}")).Holds(
            10_000,
            text =>
            {
                ManualDeviceChoice choice = ManualDeviceChoice.Read(text);

                Assert.Contains(choice.SizeBytes, ManualDeviceChoice.Sizes);
                Assert.Contains(choice.FileSystem, ManualDeviceChoice.FileSystems);
                Assert.Null(choice.LabelProblem);
                Assert.Equal(choice, ManualDeviceChoice.Read(choice.ToArgument()[ManualDeviceChoice.ArgumentPrefix.Length..]));
            },
            Inputs.Show);

    private static bool Said(string text) => !string.IsNullOrWhiteSpace(text);

    /// <summary>How many settings the fault holds, so that none of those typed is dropped in silence.</summary>
    private static int Settings(FaultByHand fault) =>
        (fault.Kind == FaultKind.Latency ? 1 : 0)
        + (fault.Parameters.FreeBytes > 0 ? 1 : 0)
        + (fault.Frequency.IsAlways ? 0 : 1)
        + (fault.Moment == FaultMoment.Now ? 0 : 1);

    private static (IReadOnlyList<TimelineStep> Steps, (string, string) Words) Reopened(
        IReadOnlyList<SessionStep> steps, string name, string description)
    {
        string text = SessionScenario.Compose(Device, steps, name, description);
        ScenarioLoadResult read = ScenarioFile.AsScenario(ScenarioFile.DocumentIn(text, text.Length));

        Assert.True(read.IsLoaded, $"{read.Failure}{Environment.NewLine}{Inputs.Show(text)}");
        ScenarioMeta meta = MetaSection.Read(read.Document!).Meta!;
        return (Timeline.Read(read.Document!), (meta.Name, meta.Description));
    }
}
