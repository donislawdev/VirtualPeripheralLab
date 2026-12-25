using System.Runtime.Versioning;
using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>Switching faults on and off by hand, as far as it goes without a disk in Windows - ADR-78.</summary>
/// <remarks>
/// What Windows has a part in - a protected disk, a full volume, a device pulled out and put back - is proven on a
/// real device. Everything here runs on the target itself, with no socket and nothing attached.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class ManualControlTests : IDisposable
{
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private readonly IscsiDevice device = new();

    private readonly VirtualDisk disk = new(DiskBytes, SectorBytes);

    private readonly VplScsiTarget target;

    public ManualControlTests() => this.target = new VplScsiTarget(
        this.disk,
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
            AdvertisesWriteCache = true,
        },
        "VPLTESTSERIAL78");

    public void Dispose() => this.device.Dispose();

    [Fact]
    public void AFaultSwitchedOnNowActsAtOnceAndHealthyEndsIt()
    {
        Assert.True(SwitchOn(FaultKind.WriteError).Succeeded);
        Assert.Equal(FaultKind.WriteError, Reading.Acting);
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(0));

        Assert.True(ManualControl.MakeHealthy(this.device, this.target).Succeeded);
        Assert.Equal(ControlReading.Healthy, Reading);
        Assert.Equal(SCSIStatusCodeName.Good, Write(0));
    }

    /// <summary>The one that acts goes on until the byte the new one waits for, exactly as between two steps of a scenario.</summary>
    [Fact]
    public void WhatActsGoesOnUntilTheOneThatWaitsTakesEffect()
    {
        Assert.Equal(SCSIStatusCodeName.Good, Write(0));
        Assert.True(SwitchOn(FaultKind.UnflushedWriteCache).Succeeded);
        Assert.True(SwitchOn(FaultKind.WriteError, this.target.MediumBytesWritten + (2 * SectorBytes)).Succeeded);

        Assert.Equal((FaultKind.UnflushedWriteCache, FaultKind.WriteError), (Reading.Acting, Reading.Waiting?.Kind));
        Assert.Equal(SCSIStatusCodeName.Good, Write(1));
        Assert.Equal(FaultKind.UnflushedWriteCache, Reading.Acting);
        Assert.Equal(SCSIStatusCodeName.Good, Write(2));

        Assert.Equal((FaultKind.WriteError, null), (Reading.Acting, Reading.Waiting?.Kind));
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Write(3));
    }

    [Fact]
    public void ANewWaitTakesThePlaceOfTheOldOne()
    {
        SwitchOn(FaultKind.WriteError, 2 * SectorBytes);
        SwitchOn(FaultKind.Latency, 4 * SectorBytes);

        Write(0);
        Write(1);
        Assert.Equal((FaultKind.None, FaultKind.Latency), (Reading.Acting, Reading.Waiting?.Kind));

        Write(2);
        Write(3);
        Assert.Equal((FaultKind.Latency, null), (Reading.Acting, Reading.Waiting?.Kind));
    }

    [Fact]
    public void CallingOffKeepsWhatActs()
    {
        SwitchOn(FaultKind.SilentCorruption);
        SwitchOn(FaultKind.WriteError, 1);

        Assert.True(ManualControl.CallOff(this.device, this.target).Succeeded);

        Assert.Equal(new ControlReading(FaultKind.SilentCorruption, null, IsPulledOut: false, null), Reading);
        Assert.Equal(SCSIStatusCodeName.Good, Write(0));
    }

    /// <summary>
    /// Healthy means that nothing the device took is lost any more, so what it was holding reaches the medium. The
    /// register is what a check after plugging in would go by.
    /// </summary>
    [Fact]
    public void HealthyWritesDownWhatTheDeviceWasHolding()
    {
        SwitchOn(FaultKind.UnflushedWriteCache);
        Write(3, 0x5A);
        Assert.Equal(SectorBytes, this.target.UnflushedBytes);

        ManualControl.MakeHealthy(this.device, this.target);
        this.disk.LoseWhatWasGivenUp();

        Assert.Equal(0, this.target.UnflushedBytes);
        Assert.Empty(this.disk.ReadDivergence().Sectors);
        Assert.All(this.disk.ReadSectors(3, 1), read => Assert.Equal(0x5A, read));
    }

    /// <summary>The same without healing: the bytes are gone, which is what makes the test above mean something.</summary>
    [Fact]
    public void WithoutHealingTheSameBytesAreLost()
    {
        SwitchOn(FaultKind.UnflushedWriteCache);
        Write(3, 0x5A);

        this.target.Disarm();
        this.disk.LoseWhatWasGivenUp();

        Assert.Single(this.disk.ReadDivergence().Sectors);
        Assert.All(this.disk.ReadSectors(3, 1), read => Assert.Equal(0, read));
    }

    [Fact]
    public void NothingButHealthyIsAnsweredWhileTheDeviceIsAway()
    {
        SwitchOn(FaultKind.WriteError);
        this.target.Presence.Leave();

        Assert.True(Reading.IsPulledOut);
        Assert.Equal(AdapterMessageKeys.DeviceIsPulledOut, SwitchOn(FaultKind.Latency).MessageKey);
        Assert.Equal(AdapterMessageKeys.DeviceIsPulledOut, ManualControl.CallOff(this.device, this.target).MessageKey);
        Assert.Equal(FaultKind.WriteError, Reading.Acting);
    }

    /// <summary>
    /// There is no disk behind this device, so Windows cannot protect it. What matters is what is left after the
    /// refusal: the fault that acted before, and nothing that claims to be protected.
    /// </summary>
    [Fact]
    public void AFaultThatCouldNotBeSwitchedOnLeavesTheOneBeforeIt()
    {
        SwitchOn(FaultKind.Latency);

        ControlOutcome refused = SwitchOn(FaultKind.WriteProtect);

        Assert.Equal(new ControlOutcome(false, AdapterMessageKeys.MediumCouldNotBeProtected), refused);
        Assert.Equal(new ControlReading(FaultKind.Latency, null, IsPulledOut: false, null), Reading);
    }

    private ControlReading Reading => ManualControl.Read(this.device, this.target);

    private ControlOutcome SwitchOn(FaultKind kind, long threshold = 0) => ManualControl.SwitchOn(
        this.device,
        this.target,
        new FaultScheduleEntry(threshold, kind, kind == FaultKind.Latency ? FaultParameters.ForLatency(1) : FaultParameters.None));

    private SCSIStatusCodeName Write(byte sector, byte value = 0)
    {
        var data = new byte[SectorBytes];
        Array.Fill(data, value);
        return this.target.ExecuteCommand([0x2A, 0, 0, 0, 0, sector, 0, 0, 1, 0], new LUNStructure(0), data, out _);
    }
}
