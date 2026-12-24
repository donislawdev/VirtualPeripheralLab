using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>What the device answers once the release has pulled it out - ADR-68.</summary>
/// <remarks>
/// The bytes are the ones Windows removed a held disk on, 6 times out of 6 on 2026-12-22. That Windows
/// still reacts to them is something only a real device can show.
/// </remarks>
public sealed class AbsentTargetTests
{
    private const long DiskBytes = 1024 * 1024;

    private static readonly byte[] ReportLuns = [0xA0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0];
    private static readonly byte[] Inquiry = [0x12, 0, 0, 0, 36, 0];

    /// <summary>The serial number page, which is how this run would find its disk again.</summary>
    private static readonly byte[] SerialPage = [0x12, 1, 0x80, 0, 255, 0];

    public static IEnumerable<TheoryDataRow<byte[]>> OrdinaryCommands =>
    [
        new([]),
        new([0x00, 0, 0, 0, 0, 0]),
        new([0x28, 0, 0, 0, 0, 0, 0, 0, 1, 0]),
        new([0x25, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        new([0x9E, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 32, 0, 0]),
        new([0x1A, 0, 0x3F, 0, 192, 0]),
        new([0x35, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
    ];

    [Fact]
    public void TheListOfUnitsIsEmpty()
    {
        Assert.Equal(SCSIStatusCodeName.Good, Send(Gone(), ReportLuns, out byte[] response));
        Assert.Equal(new byte[8], response);

        // The check can fail: the same question to a device that is there names a unit.
        Send(NewTarget(), ReportLuns, out byte[] present);
        Assert.NotEqual(new byte[8], present);
    }

    [Fact]
    public void EveryInquirySaysThereIsNoSuchUnit()
    {
        PullableTarget gone = Gone();

        foreach (byte[] question in new[] { Inquiry, SerialPage })
        {
            Assert.Equal(SCSIStatusCodeName.Good, Send(gone, question, out byte[] response));
            Assert.Equal(36, response.Length);
            Assert.Equal(0x7F, response[0]);
            Assert.All(response[5..], value => Assert.Equal(0, value));
        }
    }

    [Theory]
    [MemberData(nameof(OrdinaryCommands))]
    public void EverythingElseIsRefusedAsAUnitThatIsNotThere(byte[] command)
    {
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Send(Gone(), command, out byte[] sense));

        // ILLEGAL REQUEST, LOGICAL UNIT NOT SUPPORTED: 05h, 25h, 00h.
        Assert.Equal(0x05, sense[2] & 0x0F);
        Assert.Equal(0x25, sense[12]);
        Assert.Equal(0x00, sense[13]);
    }

    /// <summary>A write after the pull changes nothing and is not counted as taken.</summary>
    [Fact]
    public void AWriteAfterThePullIsNotTaken()
    {
        VplScsiTarget device = NewDevice();
        var target = new PullableTarget(device, device.Presence);
        byte[] write = [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0];

        Assert.Equal(SCSIStatusCodeName.Good, target.ExecuteCommand(write, new LUNStructure(0), new byte[512], out _));
        device.Presence.Leave();
        Assert.Equal(SCSIStatusCodeName.CheckCondition, target.ExecuteCommand(write, new LUNStructure(0), new byte[512], out _));

        Assert.Equal(512, device.MediumBytesWritten);
    }

    /// <summary>
    /// The unit here does not answer in the name of another. It gives its identity and refuses writes itself,
    /// before the library looks at the number, so the library cannot be left to say this.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(255)]
    public void AUnitThatIsNotHereAnswersAsOneThatIsGone(byte number)
    {
        VplScsiTarget device = NewDevice();
        device.Arm(FaultKind.WriteError, FaultParameters.None);
        var target = new PullableTarget(device, device.Presence);
        var another = new LUNStructure(number);

        Assert.Equal(SCSIStatusCodeName.Good, target.ExecuteCommand(Inquiry, another, [], out byte[] identity));
        Assert.Equal(0x7F, identity[0]);

        byte[] write = [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0];
        Assert.Equal(SCSIStatusCodeName.CheckCondition, target.ExecuteCommand(write, another, new byte[512], out byte[] sense));
        Assert.Equal(0x25, sense[12]);
        Assert.Equal(0, device.RefusedOperations);
    }

    /// <summary>It is a question about the whole device, and an empty list would say that there is no disk.</summary>
    [Fact]
    public void TheListOfUnitsIsTheSameWhicheverUnitIsAsked()
    {
        PullableTarget target = NewTarget();
        Send(target, ReportLuns, out byte[] asked);

        Assert.Equal(SCSIStatusCodeName.Good, target.ExecuteCommand(ReportLuns, new LUNStructure(255), [], out byte[] askedOfAnother));
        Assert.Equal(asked, askedOfAnother);
    }

    private static PullableTarget Gone()
    {
        VplScsiTarget device = NewDevice();
        device.Presence.Leave();
        return new PullableTarget(device, device.Presence);
    }

    private static PullableTarget NewTarget() => new(NewDevice(), new DevicePresence());

    private static VplScsiTarget NewDevice() => new(
        new VirtualDisk(DiskBytes, 512),
        new DeviceProperties { SizeBytes = DiskBytes, SectorSize = SectorSizeKind.Native512, Removable = true },
        "VPLTESTSERIAL01");

    private static SCSIStatusCodeName Send(PullableTarget target, byte[] command, out byte[] response) =>
        target.ExecuteCommand(command, new LUNStructure(0), [], out response);
}
