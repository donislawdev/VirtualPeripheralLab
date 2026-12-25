using System.Diagnostics;
using System.Runtime.Versioning;
using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>The device's half of abrupt-disconnect: gone on the write that crosses the threshold - ADR-76.</summary>
/// <remarks>
/// That Windows then takes the disk away, and what an application meets, only a real device can show.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class AbruptDisconnectTargetTests
{
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    /// <summary>
    /// 🔴 The same bytes on every machine: the write that crosses the threshold is taken, and nothing after
    /// it is, although Windows has not been asked about its disks yet.
    /// </summary>
    [Theory]
    [InlineData(FaultKind.AbruptDisconnect, 4 * SectorBytes)]
    [InlineData(FaultKind.WriteProtect, 6 * SectorBytes)]
    public void NothingPastTheThresholdIsTaken(FaultKind fault, long expectedOnTheMedium)
    {
        VplScsiTarget device = DeviceWith(fault, thresholdBytes: 3 * SectorBytes);
        var target = new PullableTarget(device, device.Presence);

        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 2));
        Assert.False(device.Presence.IsGone, "The device went before the threshold.");
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 2, blocks: 2));

        // The other fault is the control: its device goes on taking bytes until the system call is back.
        SCSIStatusCodeName next = Write(target, sector: 4, blocks: 2);

        Assert.Equal(expectedOnTheMedium, device.MediumBytesWritten);
        Assert.Equal(fault == FaultKind.AbruptDisconnect, device.Presence.IsGone);
        Assert.Equal(
            fault == FaultKind.AbruptDisconnect ? SCSIStatusCodeName.CheckCondition : SCSIStatusCodeName.Good, next);
    }

    /// <summary>
    /// The step counts once Windows has let the disk go, and its place and time are those of the moment
    /// the device went, not of the answer.
    /// </summary>
    [Fact]
    public void TheStepIsRecordedWhereTheDeviceWent()
    {
        VplScsiTarget device = DeviceWith(FaultKind.AbruptDisconnect, thresholdBytes: SectorBytes);
        Write(new PullableTarget(device, device.Presence), sector: 0, blocks: 2);

        Assert.Equal(-1, device.FiredAtBytes.Single());
        Assert.Equal(FaultKind.AbruptDisconnect, device.Schedule.PendingDeferredFault);

        long answered = Stopwatch.GetTimestamp();
        device.Schedule.CompleteDeferredArming(armed: true);

        SwitchboardRecord record = device.CloseSchedule();
        Assert.Equal(2 * SectorBytes, record.FiredAtBytes.Single());
        Assert.InRange(record.FiredAtTicks.Single(), 1, answered);
    }

    /// <summary>Windows kept the disk, so the step did not happen, whatever the device answers.</summary>
    [Fact]
    public void ADiskThatStayedLeavesTheStepUnfired()
    {
        VplScsiTarget device = DeviceWith(FaultKind.AbruptDisconnect, thresholdBytes: SectorBytes);
        Write(new PullableTarget(device, device.Presence), sector: 0, blocks: 1);

        device.Schedule.CompleteDeferredArming(armed: false);

        Assert.Equal(-1, device.CloseSchedule().FiredAtBytes.Single());
        Assert.True(device.Presence.IsGone);
    }

    /// <summary>Put back, the device answers again with what it had taken, and takes writes - the fault is over.</summary>
    [Fact]
    public void ADevicePutBackHoldsWhatItTookBeforeItWent()
    {
        VplScsiTarget device = DeviceWith(FaultKind.AbruptDisconnect, thresholdBytes: 2 * SectorBytes);
        var target = new PullableTarget(device, device.Presence);
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 0, blocks: 1, fill: 0xA5));
        Write(target, sector: 1, blocks: 1, fill: 0xA5);
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Read(target, sector: 0, out _));

        device.CloseSchedule();
        device.Presence.Return();

        Assert.Equal(SCSIStatusCodeName.Good, Read(target, sector: 0, out byte[] held));
        Assert.Equal(Enumerable.Repeat((byte)0xA5, SectorBytes), held);
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 5, blocks: 1));
    }

    /// <summary>
    /// The evidence waits for the answer about a device that has gone, and for no other system call: an
    /// application that ends on its first error would otherwise decide whether the step counts.
    /// </summary>
    [Theory]
    [InlineData(FaultKind.AbruptDisconnect, true)]
    [InlineData(FaultKind.WriteProtect, false)]
    public async Task TheEvidenceWaitsOnlyForTheAnswerAboutADeviceThatHasGone(FaultKind fault, bool waits)
    {
        VplScsiTarget device = DeviceWith(fault, thresholdBytes: SectorBytes);
        Write(new PullableTarget(device, device.Presence), sector: 0, blocks: 1);

        Task waiting = Task.Run(() => FaultArming.WaitForTheRemoval(device), TestContext.Current.CancellationToken);

        if (waits)
        {
            Task first = await Task.WhenAny(
                waiting, Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));
            Assert.NotSame(waiting, first);
            device.Schedule.CompleteDeferredArming(armed: true);
        }

        await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(waits ? FaultKind.None : fault, device.Schedule.PendingDeferredFault);
    }

    private static VplScsiTarget DeviceWith(FaultKind fault, long thresholdBytes)
    {
        var device = new VplScsiTarget(
            new VirtualDisk(DiskBytes, SectorBytes),
            new DeviceProperties { SizeBytes = DiskBytes, SectorSize = SectorSizeKind.Native512, Removable = true },
            "VPLTESTSERIAL06");
        device.LoadSchedule(FaultSchedule.Of([new FaultScheduleEntry(thresholdBytes, fault, FaultParameters.None)]));
        return device;
    }

    private static SCSIStatusCodeName Write(PullableTarget target, byte sector, byte blocks, byte fill = 0) =>
        target.ExecuteCommand(
            [0x2A, 0, 0, 0, 0, sector, 0, 0, blocks, 0],
            new LUNStructure(0),
            [.. Enumerable.Repeat(fill, blocks * SectorBytes)],
            out _);

    private static SCSIStatusCodeName Read(PullableTarget target, byte sector, out byte[] data) =>
        target.ExecuteCommand([0x28, 0, 0, 0, 0, sector, 0, 0, 1, 0], new LUNStructure(0), [], out data);
}
