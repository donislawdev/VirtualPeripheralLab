using System.Net;
using Vpl.Core.Devices;
using Vpl.Tests;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>A failure inside the iSCSI library costs a connection, never the program.</summary>
/// <remarks>
/// Over a real connection on this machine, because the failure happens on a thread of the library and only
/// there. No device is made: nothing asks Windows to log in.
///
/// Without the guard this process ends in the middle of the first of these tests, which is how the defect
/// was found.
/// </remarks>
public sealed class DeviceServerTests : IDisposable
{
    private const string Name = "iqn.2026-08.dev.vpl.tests:server";

    private const int SectorBytes = 512;

    private const int DiskBytes = 64 * SectorBytes;

    /// <summary>The well known unit a storage standard names for listing units. Not a plain number.</summary>
    private static readonly byte[] WellKnownUnit = [0xC1, 0x01, 0, 0, 0, 0, 0, 0];

    private readonly int _port = RawInitiator.FreePort();
    private readonly DeviceServer _server;

    public DeviceServerTests()
    {
        _server = new DeviceServer(new DeviceFront(Name, NewDevice()).Open, new IPEndPoint(IPAddress.Loopback, _port));
        _server.Start();
    }

    public void Dispose() => _server.Dispose();

    public static TheoryData<string> MessagesTheLibraryFailsOn => [.. Failing.Keys];

    /// <summary>
    /// What to send after logging in, by a name for the test list. The last one fails on the thread that carries
    /// the commands out, which the device has only one of.
    /// </summary>
    private static Dictionary<string, Action<RawInitiator>> Failing { get; } = new()
    {
        ["a command to a unit that is not a plain number"] = initiator =>
            initiator.Send(RawInitiator.Command(0, WellKnownUnit, new byte[16])),
        ["data for a unit that is not a plain number"] = initiator =>
        {
            byte[] data = RawInitiator.Command(0, WellKnownUnit, []);
            data[0] = 0x05;
            initiator.Send(data, new byte[512]);
        },
        ["data past the end of what the command announced"] = initiator =>
        {
            initiator.Send(RawInitiator.Command(0, [], [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0], expectedBytes: 512, flags: 0xA0));
            byte[] ready = initiator.Answer()!;
            byte[] data = RawInitiator.Command(1, [], []);
            data[0] = 0x05;
            ready.AsSpan(16, 8).CopyTo(data.AsSpan(16));
            data[42] = 0x10;
            initiator.Send(data, new byte[512]);
        },
        ["a read whose answer cannot be cut into pieces"] = initiator =>
            initiator.Send(RawInitiator.Command(0, [], [0x28, 0, 0, 0, 0, 0, 0, 0, 1, 0], expectedBytes: 512, flags: 0xC0)),
    };

    [Theory]
    [MemberData(nameof(MessagesTheLibraryFailsOn))]
    public void AMessageTheLibraryFailsOnClosesTheConnectionAndTheNextOneIsServed(string message)
    {
        using (var broken = new RawInitiator(_port))
        {
            Assert.True(RawInitiator.LetsIn(broken.LogIn(Name, "MaxRecvDataSegmentLength=-1")));
            Failing[message](broken);
            Assert.Null(broken.Answer());
        }

        Assert.True(_server.WasRebuilt);
        ANewConnectionIsServed();
    }

    /// <summary>
    /// A login that cannot be read is often the first message of a connection, and the library reads that one
    /// while it accepts connections. Several, because whether it does depends on how soon the message comes.
    /// </summary>
    [Fact]
    public void AfterALoginTheLibraryCannotReadTheNextOneIsServed()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            using var broken = new RawInitiator(_port);
            broken.SendLogin(Name, "MaxRecvDataSegmentLength=a lot");

            ANewConnectionIsServed();
        }
    }

    /// <summary>
    /// Asking which devices there are is open to every program on this machine, also while Windows holds the
    /// device. So this one message from any of them used to end the program in the middle of a run.
    /// </summary>
    [Fact]
    public void AStrangersUnreadableQuestionCostsTheUserOfTheDeviceAtMostTheConnection()
    {
        using var user = new RawInitiator(_port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        using var stranger = new RawInitiator(_port);
        stranger.SendLogin(targetName: null, "MaxRecvDataSegmentLength=a lot");

        Assert.True(SpinWait.SpinUntil(() => _server.WasRebuilt, TimeSpan.FromSeconds(10)));
        ANewConnectionIsServed();
    }

    /// <summary>The library waits without end for a write whose data never came. The release does not.</summary>
    [Fact]
    public async Task AWriteCutOffHalfWayDoesNotHoldTheRelease()
    {
        using (var broken = new RawInitiator(_port))
        {
            Assert.True(RawInitiator.LetsIn(broken.LogIn(Name)));
            broken.Send(RawInitiator.Command(0, [], [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0], expectedBytes: 512, flags: 0xA0));
            Assert.NotNull(broken.Answer());
        }

        await Task.Run(_server.Dispose, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AnOrdinaryConnectionIsNotCalledRebuilt()
    {
        ANewConnectionIsServed();

        Assert.False(_server.WasRebuilt);
    }

    [Fact]
    public void ALostConnectionIsSaidWithTheRelease()
    {
        var departure = new DeviceDeparture(NewDevice().Presence, Name, "VPL0000000000000") { ConnectionWasRebuilt = true };

        Assert.True(departure.Answer(diskIsStillThere: false, []).ConnectionWasRebuilt);
        Assert.True(departure.Answer(diskIsStillThere: true, []).ConnectionWasRebuilt);

        departure.ConnectionWasRebuilt = false;
        Assert.False(departure.Answer(diskIsStillThere: false, []).ConnectionWasRebuilt);
    }

    private static VplScsiTarget NewDevice() => new(
        new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties { SizeBytes = DiskBytes, SectorSize = SectorSizeKind.Native512, Removable = true },
        "VPLTESTSERIAL07");

    private void ANewConnectionIsServed() => Assert.True(RawInitiator.IsServed(_port, Name), "Nobody answers at the port any more.");
}
