using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Core.Tests.Sessions;

/// <summary>What a person may switch on by hand, held against what a scenario may ask for - ADR-78 point 4.</summary>
public sealed class FaultByHandTests
{
    private const long Size = 536870912;

    private static readonly DeviceProperties OnExFat = new() { SizeBytes = Size, FileSystem = "exFAT" };

    private static readonly DeviceProperties Raw = new() { SizeBytes = Size, FileSystem = "RAW" };

    /// <summary>Every fault of the catalogue this version carries.</summary>
    public static TheoryData<string> Faults =>
    [
        FaultNames.WriteError, FaultNames.SilentCorruption, FaultNames.WriteProtect, FaultNames.Latency,
        FaultNames.UnflushedWriteCache, FaultNames.NoSpace, FaultNames.AbruptDisconnect,
    ];

    [Fact]
    public void TheListOfFaultsIsTheWholeCatalogue() =>
        Assert.Equal(Enum.GetValues<FaultKind>().Where(kind => kind != FaultKind.None).Order(),
            Faults.Select(row => Kind(row.Data)).Order());

    /// <summary>
    /// The limits are written once more in the list the window is built from. The scenario reader is asked about
    /// both edges and one past each, so a limit changed in one place only is found here.
    /// </summary>
    [Theory]
    [MemberData(nameof(Faults))]
    public void TheEdgesOfEverySettingAreTheEdgesOfTheFormat(string name)
    {
        foreach (FaultSetting setting in FaultSettings.Of(Kind(name), Size))
        {
            Assert.True(ScenarioTakes(name, setting.Name, setting.Smallest), $"{setting.Name} smallest");
            Assert.True(ScenarioTakes(name, setting.Name, setting.Largest), $"{setting.Name} largest");
            Assert.False(ScenarioTakes(name, setting.Name, setting.Smallest - 1), $"{setting.Name} below");
            Assert.False(ScenarioTakes(name, setting.Name, setting.Largest + 1), $"{setting.Name} above");

            Assert.NotNull(Read(name, With(name, setting.Name, setting.Smallest)).Fault);
            Assert.NotNull(Read(name, With(name, setting.Name, setting.Largest)).Fault);
            Assert.Equal(
                setting.IsBytes ? SessionRefusalKeys.AmountOutOfRange : SessionRefusalKeys.SettingOutOfRange,
                Read(name, With(name, setting.Name, setting.Largest + 1)).Refusal?.MessageKey);
        }
    }

    /// <summary>A setting the list forgot would be one the window never shows.</summary>
    [Theory]
    [MemberData(nameof(Faults))]
    public void NoSettingOfTheFormatIsMissingFromTheList(string name)
    {
        string[] listed = [.. FaultSettings.Of(Kind(name), Size).Select(setting => setting.Name)];

        foreach (string setting in (string[])[FaultSettings.DelayMs, FaultSettings.FreeBytes, FaultSettings.OneIn])
        {
            Assert.Equal(ScenarioTakes(name, setting, 5), listed.Contains(setting));
        }
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public void AFaultWithoutARequiredSettingIsRefusedByNameAndTheRestAreTaken(string name)
    {
        FaultByHandReading read = Read(name);

        if (FaultSettings.Of(Kind(name), Size).FirstOrDefault(setting => setting.IsRequired) is { } required)
        {
            Assert.Equal(SessionRefusalKeys.SettingMissing, read.Refusal?.MessageKey);
            Assert.Equal([name, required.Name], read.Refusal!.Arguments);
            return;
        }

        Assert.Equal(Kind(name), read.Fault!.Kind);
        Assert.Equal(FaultMoment.Now, read.Fault.Moment);
        Assert.True(read.Fault.Frequency.IsAlways);
    }

    [Fact]
    public void EverySettingLandsInItsOwnField()
    {
        FaultByHand latency = Read(FaultNames.Latency, ("delayMs", "250"), ("oneIn", "4"), ("bytesWritten", "1048576")).Fault!;
        FaultByHand noSpace = Read(FaultNames.NoSpace, ("freeBytes", "4096"), ("seconds", "5")).Fault!;

        Assert.Equal(250, latency.Parameters.DelayMs);
        Assert.Equal(4, latency.Frequency.OneIn);
        Assert.Equal(new FaultMoment(1048576, 0), latency.Moment);
        Assert.Equal(4096, noSpace.Parameters.FreeBytes);
        Assert.Equal(new FaultMoment(0, 5), noSpace.Moment);
    }

    [Theory]
    [InlineData("write-error", "delayMs", "5", SessionRefusalKeys.SettingUnknown)]
    [InlineData("write-error", "OneIn", "5", SessionRefusalKeys.SettingUnknown)]
    [InlineData("write-error", "oneIn", "1", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "oneIn", "", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "oneIn", "+5", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "oneIn", "5.0", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "oneIn", "99999999999999999999", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "seconds", "0", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "seconds", "3601", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "seconds", "5MB", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("write-error", "bytesWritten", "0", SessionRefusalKeys.AmountOutOfRange)]
    [InlineData("write-error", "bytesWritten", "0MB", SessionRefusalKeys.AmountOutOfRange)]
    [InlineData("write-error", "bytesWritten", "2000GB", SessionRefusalKeys.AmountOutOfRange)]
    [InlineData("no-space", "freeBytes", "1.5MB", SessionRefusalKeys.AmountOutOfRange)]
    [InlineData("Write-Error", "oneIn", "5", SessionRefusalKeys.UnknownWord)]
    [InlineData("fake-capacity", "oneIn", "5", SessionRefusalKeys.UnknownWord)]
    public void AWrongValueIsRefusedForWhatIsWrongWithIt(string name, string setting, string value, string expected) =>
        Assert.Equal(expected, Read(name, (setting, value)).Refusal?.MessageKey);

    /// <summary>A person thinks in megabytes, and the device counts bytes.</summary>
    [Fact]
    public void AnAmountOfBytesMayCarryAUnit()
    {
        FaultByHand fault = Read(FaultNames.NoSpace, ("freeBytes", "500KB"), ("bytesWritten", "5 MB")).Fault!;

        Assert.Equal(512_000, fault.Parameters.FreeBytes);
        Assert.Equal(5_242_880, fault.Moment.BytesLater);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("4096", 4096)]
    [InlineData("4096 B", 4096)]
    [InlineData(" 7 kb ", 7168)]
    [InlineData("1gb", 1073741824)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("8589934591GB", 9223372035781033984)]
    public void AnAmountIsReadTheWayAPersonWritesIt(string text, long bytes)
    {
        Assert.True(ByteAmount.TryRead(text, out long read));
        Assert.Equal(bytes, read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MB")]
    [InlineData("-5MB")]
    [InlineData("+5MB")]
    [InlineData("5 M")]
    [InlineData("5 MB MB")]
    [InlineData("5,5 MB")]
    [InlineData("1 000")]
    [InlineData("8589934592GB")]
    [InlineData("9223372036854775808")]
    [InlineData("\u0665 MB")]
    public void WhatIsNotAnAmountIsNotGuessedAt(string text) => Assert.False(ByteAmount.TryRead(text, out _));

    [Fact]
    public void TheSameSettingTwiceIsRefused() =>
        Assert.Equal(SessionRefusalKeys.SettingTwice, Read(FaultNames.WriteError, ("oneIn", "5"), ("oneIn", "6")).Refusal?.MessageKey);

    [Fact]
    public void WaitingForBytesAndForTheClockAtOnceIsRefused() =>
        Assert.Equal(
            SessionRefusalKeys.TwoMoments,
            Read(FaultNames.WriteError, ("seconds", "5"), ("bytesWritten", "5")).Refusal?.MessageKey);

    [Fact]
    public void FillingADeviceWithoutAFileSystemIsRefused() =>
        Assert.Equal(SessionRefusalKeys.NeedsAFileSystem, FaultByHand.Read(FaultNames.NoSpace, [], Raw).Refusal?.MessageKey);

    private static FaultKind Kind(string name)
    {
        Assert.True(FaultNames.TryResolve(name, out FaultKind kind));
        return kind;
    }

    private static FaultByHandReading Read(string name, params (string Name, string Value)[] settings) =>
        FaultByHand.Read(name, [.. settings.Select(one => KeyValuePair.Create(one.Name, one.Value))], OnExFat);

    /// <summary>One setting under test, with whatever else the fault cannot do without.</summary>
    private static (string Name, string Value)[] With(string fault, string setting, long value) =>
    [
        (setting, value.ToString(CultureInfo.InvariantCulture)),
        .. FaultSettings.Of(Kind(fault), Size)
            .Where(other => other.IsRequired && other.Name != setting)
            .Select(other => (other.Name, other.Smallest.ToString(CultureInfo.InvariantCulture))),
    ];

    /// <summary>What the reader of scenarios says about the same setting.</summary>
    private static bool ScenarioTakes(string fault, string setting, long value)
    {
        var fields = new List<DocumentField>
        {
            new("on", DocumentMap.Of(DocumentField.Of("start", "true"))),
            DocumentField.Of("apply", fault),
        };
        var parameters = new List<DocumentField>();

        foreach ((string name, string text) in With(fault, setting, value))
        {
            if (name == FaultSettings.OneIn)
            {
                fields.Add(new("modifiers", DocumentMap.Of(new DocumentField("frequency", DocumentMap.Of(DocumentField.Of(name, text))))));
                continue;
            }

            parameters.Add(DocumentField.Of(name, text));
        }

        if (parameters.Count > 0)
        {
            fields.Add(new("with", DocumentMap.Of([.. parameters])));
        }

        return Assert.Single(Timeline.Read(DocumentMap.Of(
            new DocumentField("device", DocumentMap.Of(
                DocumentField.Of("sizeBytes", Size.ToString(CultureInfo.InvariantCulture)), DocumentField.Of("fileSystem", "exFAT"))),
            new DocumentField("timeline", DocumentSequence.Of(DocumentMap.Of([.. fields])))))).IsCarriable;
    }
}
