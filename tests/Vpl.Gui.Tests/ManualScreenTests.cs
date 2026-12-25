using Vpl.Application.Sessions;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>What the manual screen works out before it draws anything: the device, the fault and the card.</summary>
public sealed class ManualScreenTests
{
    private const string English = "en";

    internal static readonly SessionState Healthy = new(
        null, null, false, 'E', 0, 0, new FaultCounters(0, 0, 0, 0, 0, 0, 0, 0, 0), 0, 0, 0, false, [],
        new DeviceUseReading(IsWatching: true, MissedSome: false, string.Empty, [], [], 0), null, []);

    // ----- the device ------------------------------------------------------------------------

    [Fact]
    public void ChangingNothingGivesTheDeviceTheConsoleCreates() =>
        Assert.Equal(SessionDevice.Usual, ManualDeviceChoice.Usual.ToDevice());

    [Fact]
    public void TheChosenDeviceIsTheOneCreated()
    {
        DeviceProperties device = new ManualDeviceChoice(DeviceSort.FixedDisk, 64L << 20, "NTFS", "  ").ToDevice();

        Assert.Equal((64L << 20, "NTFS", (string?)null, (bool?)false), (device.SizeBytes!.Value, device.FileSystem, device.VolumeLabel, device.Removable));
    }

    [Theory]
    [InlineData("exFAT", "ELEVEN CHAR", null)]
    [InlineData("exFAT", "TWELVE CHARS", ManualStrings.LabelTooLong)]
    [InlineData("FAT32", "TWELVE CHARS", ManualStrings.LabelTooLong)]
    [InlineData("NTFS", "THIRTY TWO SIGNS ARE ALLOWED NOW", null)]
    [InlineData("NTFS", "THIRTY THREE SIGNS ARE TOO MANY !", ManualStrings.LabelTooLong)]
    [InlineData("exFAT", "a:b", ManualStrings.LabelHasASign)]
    [InlineData("exFAT", "a\tb", ManualStrings.LabelHasASign)]
    [InlineData("exFAT", "", null)]
    public void ANameWindowsWouldRefuseIsNamedBeforeTheDeviceIsMade(string fileSystem, string label, string? problem) =>
        Assert.Equal(problem, (ManualDeviceChoice.Usual with { FileSystem = fileSystem, Label = label }).LabelProblem?.Key);

    [Fact]
    public void EveryChoiceSurvivesTheRestartAsAdministrator()
    {
        foreach (DeviceSort sort in Enum.GetValues<DeviceSort>())
        {
            foreach (string fileSystem in ManualDeviceChoice.FileSystems)
            {
                var choice = new ManualDeviceChoice(sort, ManualDeviceChoice.Sizes[0], fileSystem, "My drive");

                Assert.Equal(choice, ManualDeviceChoice.Read(choice.ToArgument()[ManualDeviceChoice.ArgumentPrefix.Length..]));
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("UsbDrive:1:exFAT:VPL")]
    [InlineData("0:67108864:exFAT:VPL")]
    [InlineData("UsbDrive:67108864:RAW:VPL")]
    [InlineData("UsbDrive:67108864:exFAT:A NAME TOO LONG")]
    [InlineData("UsbDrive:67108864:exFAT:VPL:more")]
    public void AnArgumentThisWindowDidNotWriteGivesTheUsualDevice(string text) =>
        Assert.Equal(ManualDeviceChoice.Usual, ManualDeviceChoice.Read(text));

    // ----- the fault -------------------------------------------------------------------------

    /// <summary>Switching a fault on never begins with a refusal: every one of them works as it is offered.</summary>
    [Fact]
    public void EveryFaultCanBeSwitchedOnWithoutTypingAnything()
    {
        var form = new ManualFaultForm(English);

        foreach (string fault in FaultNames.All)
        {
            foreach (FaultStart start in Enum.GetValues<FaultStart>())
            {
                form.Fault = fault;
                form.Start = start;
                FaultByHandReading read = form.Read(SessionDevice.Usual);

                Assert.True(read.Fault is not null, $"{fault} {start}: {read.Refusal?.MessageKey}");
                Assert.Equal(fault, read.Fault.Name);
                Assert.Equal(start == FaultStart.Now, read.Fault.Moment == FaultMoment.Now);
            }
        }
    }

    [Fact]
    public void WhatIsTypedReachesTheFaultAndStaysWhenAnotherIsChosen()
    {
        var form = new ManualFaultForm(English) { Fault = FaultNames.Latency };
        form.FieldsFor(SessionDevice.Usual).Single(field => field.Id == FaultSettings.DelayMs).Text = " 250 ";
        form.Fault = FaultNames.WriteError;
        _ = form.FieldsFor(SessionDevice.Usual);
        form.Fault = FaultNames.Latency;

        Assert.Equal(250, form.Read(SessionDevice.Usual).Fault!.Parameters.DelayMs);
    }

    [Fact]
    public void AnEmptyMomentIsRefusedRatherThanTakenForNow()
    {
        var form = new ManualFaultForm(English) { Start = FaultStart.InSeconds };
        form.Seconds.Text = " ";

        Assert.Equal(SessionRefusalKeys.SettingOutOfRange, form.Read(SessionDevice.Usual).Refusal!.MessageKey);
    }

    /// <summary>A fault added to the catalogue has to say on the screen what it does and what its fields take.</summary>
    [Fact]
    public void EveryFaultSaysWhatItDoesInEveryLanguage()
    {
        foreach (string language in UiStrings.Languages.Keys)
        {
            foreach (string fault in FaultNames.All)
            {
                Assert.DoesNotContain(ManualStrings.EffectOf(fault), UiStrings.Render(ManualStrings.EffectOf(fault), language), StringComparison.Ordinal);
                Assert.All(
                    new ManualFaultForm(language) { Fault = fault }.FieldsFor(SessionDevice.Usual),
                    field => Assert.DoesNotContain("gui.manual", field.Hint, StringComparison.Ordinal));
            }
        }
    }

    // ----- the card --------------------------------------------------------------------------

    [Fact]
    public void WhileTheDeviceIsMadeItCanOnlyBeGivenUp()
    {
        ManualStatus card = Card(null, RunPhase.CreatingDevice);

        Assert.Equal((DeviceTone.Changing, false, false, true), (card.Tone, card.CanSwitchOn, card.CanRepair, card.CanRelease));
    }

    [Fact]
    public void AHealthyDeviceTakesAFaultAndHasNothingToRepair()
    {
        ManualStatus card = Card(Healthy);

        Assert.Equal((DeviceTone.Healthy, true, false), (card.Tone, card.CanSwitchOn, card.CanRepair));
        Assert.Contains("E:", card.Drive, StringComparison.Ordinal);
    }

    [Fact]
    public void AFaultThatActsIsNamedWithItsSettingsAndCanBeRepaired()
    {
        ManualStatus card = Card(Healthy with { Acting = Latency });

        Assert.Equal((DeviceTone.Faulty, true, true), (card.Tone, card.CanSwitchOn, card.CanRepair));
        Assert.Contains("latency delayMs=1500", card.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public void ADevicePulledOutTakesNoFaultAndHasNoDrive()
    {
        ManualStatus card = Card(Healthy with { IsPulledOut = true });

        Assert.Equal((DeviceTone.Faulty, false, true, true), (card.Tone, card.CanSwitchOn, card.CanRepair, card.IsPulledOut));
        Assert.Null(card.Drive);
    }

    [Fact]
    public void AFaultThatWaitsSaysWhatIsLeft()
    {
        string bytes = Card(Healthy with { Waiting = new SessionWait(Latency, 3L << 20, null) }).Waiting!;
        string seconds = Card(Healthy with { Waiting = new SessionWait(Latency, null, 4) }).Waiting!;

        Assert.Contains("3 MB", bytes, StringComparison.Ordinal);
        Assert.Contains("4", seconds, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsTakenWhileARequestIsUnderWayOrTheDeviceGoes()
    {
        SessionState acting = Healthy with { Acting = Latency };
        ManualStatus busy = Card(acting, isBusy: true);
        ManualStatus going = Card(acting, releaseAsked: true);

        Assert.Equal((false, false, true), (busy.CanSwitchOn, busy.CanRepair, busy.CanRelease));
        Assert.Equal((false, false, false), (going.CanSwitchOn, going.CanRepair, going.CanRelease));
        Assert.Equal(DeviceTone.Changing, going.Tone);
    }

    private static FaultByHand Latency { get; } =
        FaultByHand.Read(FaultNames.Latency, [KeyValuePair.Create(FaultSettings.DelayMs, "1500")], SessionDevice.Usual).Fault!;

    private static ManualStatus Card(
        SessionState? state, RunPhase phase = RunPhase.HoldingDevice, bool isBusy = false, bool releaseAsked = false) =>
        ManualStatus.Of(state, phase, isBusy, releaseAsked, English);
}
