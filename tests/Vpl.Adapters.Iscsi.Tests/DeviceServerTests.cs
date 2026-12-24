using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Vpl.Core.Devices;
using Vpl.Tests;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>A failure inside the iSCSI library costs the connection it happened on, and nobody else anything.</summary>
/// <remarks>
/// Over a real connection on this machine, because that is where the library fails. No device is made: nothing
/// asks Windows to log in.
///
/// Left to the library, this process ends in the middle of the first of these tests, which is how the defect
/// was found.
/// </remarks>
public sealed class DeviceServerTests : IDisposable
{
    private const string Name = "iqn.2026-08.dev.vpl.tests:server";

    private const int SectorBytes = 512;

    private const int DiskBytes = 64 * SectorBytes;

    /// <summary>For what takes milliseconds, on a machine that is busy with something else.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>What Windows writes in place of a unit it has taken off its list.</summary>
    private static readonly byte[] NoUnit = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>The unit after ours, the well known one a standard names for listing units, and none at all.</summary>
    public static TheoryData<byte[]> OtherUnits => [new byte[] { 0, 1, 0, 0, 0, 0, 0, 0 }, new byte[] { 0xC1, 0x01, 0, 0, 0, 0, 0, 0 }, NoUnit];

    private readonly int _port = RawInitiator.FreePort();
    private readonly DeviceServer _server;

    public DeviceServerTests()
    {
        _server = new DeviceServer(Name, NewDevice(), new IPEndPoint(IPAddress.Loopback, _port));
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
        ["a message longer than the device takes"] = initiator =>
        {
            byte[] tooLong = RawInitiator.Command(0, [], new byte[16]);
            tooLong[5] = 0xFF;
            initiator.SendTogether(tooLong);
        },
        ["data past the end of what the command announced"] = initiator =>
        {
            initiator.Send(WriteOneSector);
            initiator.Send(RestOfTheWrite(initiator.Answer()!, unit: [], at: 0x1000), new byte[SectorBytes]);
        },
        ["a read whose answer cannot be cut into pieces"] = initiator =>
            initiator.Send(RawInitiator.Command(0, [], [0x28, 0, 0, 0, 0, 0, 0, 0, 1, 0], expectedBytes: SectorBytes, flags: 0xC0)),
    };

    /// <summary>Writes one sector and says that its data come when they are asked for.</summary>
    private static byte[] WriteOneSector => RawInitiator.Command(0, [], [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0], expectedBytes: SectorBytes, flags: 0xA0);

    /// <summary>The header of the data a write was asked for.</summary>
    private static byte[] RestOfTheWrite(byte[] asked, ReadOnlySpan<byte> unit, ushort at = 0)
    {
        byte[] data = RawInitiator.Command(1, unit, []);
        data[0] = 0x05;
        asked.AsSpan(16, 8).CopyTo(data.AsSpan(16));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(42), at);
        return data;
    }

    [Theory]
    [MemberData(nameof(MessagesTheLibraryFailsOn))]
    public void AMessageTheLibraryFailsOnClosesTheConnectionAndTheNextOneIsServed(string message)
    {
        BreakAConnection(_port, message);

        Assert.True(SpinWait.SpinUntil(() => _server.ConnectionWasRebuilt, Patience));
        ANewConnectionIsServed();
    }

    /// <summary>
    /// 🔴 WHAT WINDOWS DOES WHEN THE DEVICE GOES AWAY IN THE MIDDLE OF A WRITE: the rest of the data comes for a unit
    /// written as eight bytes of FF. It used to end the connection, Windows made another and repeated the write, and
    /// so on for minutes, with the disk of a device that was gone still in the system.
    /// </summary>
    [Theory]
    [InlineData(false, 0x00)]
    [InlineData(true, 0x02)]
    public void TheRestOfAWriteIsAnsweredWhenItNamesNoUnit(bool goneInTheMiddle, byte status)
    {
        var disk = new VirtualDisk(DiskBytes, SectorBytes);
        VplScsiTarget device = NewDevice(disk);
        using DeviceServer server = Serve(device, out int port);
        using var user = new RawInitiator(port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        user.Send(WriteOneSector);
        byte[] asked = user.Answer()!;

        if (goneInTheMiddle)
        {
            device.Presence.Leave();
        }

        byte[] written = [.. Enumerable.Repeat((byte)0x5A, SectorBytes)];
        user.Send(RestOfTheWrite(asked, NoUnit), written);

        Assert.Equal([0x21, status], Kind(user.Answer()));
        Assert.Equal(goneInTheMiddle ? new byte[SectorBytes] : written, disk.ReadSectors(0, 1));
        Assert.False(server.ConnectionWasRebuilt);
    }

    /// <summary>The one unit there is does not carry out what was asked of another, and says there is no such unit.</summary>
    [Theory]
    [MemberData(nameof(OtherUnits))]
    public void ACommandToAnotherUnitIsAnsweredAndTheConnectionStays(byte[] unit)
    {
        using var user = new RawInitiator(_port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        user.Send(RawInitiator.Command(0, unit, new byte[16]));
        Assert.Equal([0x21, 0x02], Kind(user.Answer()));

        user.Send(RawInitiator.Command(1, [], new byte[16]));
        Assert.Equal([0x21, 0x00], Kind(user.Answer()));
        Assert.False(_server.ConnectionWasRebuilt);
    }

    /// <summary>
    /// Asking which devices there are is open to every program on this machine, also while Windows holds the
    /// device. More of them than the failures after which the program gives up.
    /// </summary>
    [Fact]
    public void AStrangersUnreadableQuestionCostsTheUserOfTheDeviceNothing()
    {
        using var user = new RawInitiator(_port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        for (int stranger = 0; stranger < 10; stranger++)
        {
            using var broken = new RawInitiator(_port);
            broken.SendLogin(targetName: null, "MaxRecvDataSegmentLength=a lot");
            Assert.Null(broken.Answer());
        }

        Assert.True(user.IsAnswered());
        Assert.False(_server.ConnectionWasRebuilt);
    }

    /// <summary>
    /// Whoever connects says how long to keep their place after a break, and the library waits that long on a thread
    /// where nothing catches a number it cannot wait for. This process would end here.
    /// </summary>
    [Theory]
    [InlineData("DefaultTime2Wait=2200000")]
    [InlineData("DefaultTime2Retain=-5")]
    public void AWaitNoClockCanMeasureEndsNothing(string setting)
    {
        using (var stranger = new RawInitiator(_port))
        {
            stranger.SendLogin(targetName: null, setting);
            Assert.True(RawInitiator.LetsIn(stranger.Answer()));
        }

        ANewConnectionIsServed();
    }

    /// <summary>
    /// Windows repeats a command it got no answer to. If that is the one the library fails on, there is no end to it,
    /// and the application under test waits.
    /// </summary>
    [Fact]
    public void ADeviceWhoseConnectionKeepsBreakingIsGivenUp()
    {
        Exception? givenUp = null;
        using DeviceServer server = Serve(NewDevice(), out int port, failure => Volatile.Write(ref givenUp, failure));

        for (int broken = 0; broken < 5; broken++)
        {
            BreakAConnection(port, Failing.Keys.Last());
            Assert.True(RawInitiator.IsServed(port, Name));
            Assert.Null(Volatile.Read(ref givenUp));
        }

        BreakAConnection(port, Failing.Keys.Last());
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref givenUp) is not null, Patience));
    }

    /// <summary>The library waits without end for a write whose data never came. The release does not.</summary>
    [Fact]
    public async Task AWriteCutOffHalfWayDoesNotHoldTheRelease()
    {
        using (var broken = new RawInitiator(_port))
        {
            Assert.True(RawInitiator.LetsIn(broken.LogIn(Name)));
            broken.Send(WriteOneSector);
            Assert.NotNull(broken.Answer());
        }

        await Task.Run(_server.Dispose, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The library waits without end here as well, on the thread that reads the connection. Together, because the
    /// library used to be handed everything that had arrived.
    /// </summary>
    [Fact]
    public void AWriteWithoutItsDataDoesNotHoldTheLogoutThatFollows()
    {
        using var user = new RawInitiator(_port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        byte[] logout = RawInitiator.Command(1, [], []);
        logout[0] = 0x46;
        user.SendTogether(WriteOneSector, logout);

        Assert.Equal(0x31, user.Answer()![0]);
        Assert.Equal(0x26, user.Answer()![0]);
    }

    /// <summary>A busy Windows reads the last answer a moment after the connection has been closed behind it.</summary>
    [Fact]
    public async Task TheAnswerToALogoutWaitsForWhoeverReadsItLate()
    {
        using var user = new RawInitiator(_port);
        Assert.True(RawInitiator.LetsIn(user.LogIn(Name)));

        byte[] logout = RawInitiator.Command(0, [], []);
        logout[0] = 0x46;
        user.Send(logout);
        await Task.Delay(60, TestContext.Current.CancellationToken);

        Assert.Equal(0x26, user.Answer()![0]);
        Assert.Null(user.Answer());
    }

    /// <summary>
    /// The window makes one device after another in the same process, each with all its bytes in memory.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADeviceLeavesTheMemoryWithItsServer(bool afterAFailure) => LeavesTheMemory(ServeOnceAndDispose(afterAFailure));

    /// <summary>Somebody who tries again until the port is free would otherwise keep a device for every try.</summary>
    [Fact]
    public void ADeviceLeavesTheMemoryWhenItsPortIsTaken() => LeavesTheMemory(FailToStartAndDispose());

    private static void LeavesTheMemory(WeakReference disk) =>
        Assert.True(
            SpinWait.SpinUntil(
                () =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    return !disk.IsAlive;
                },
                TimeSpan.FromSeconds(20)),
            "The bytes of a released device are still held.");

    /// <summary>Apart from the test, so that no variable of it keeps the device.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ServeOnceAndDispose(bool afterAFailure)
    {
        int port = RawInitiator.FreePort();
        var disk = new VirtualDisk(DiskBytes, SectorBytes);
        using var server = new DeviceServer(Name, NewDevice(disk), new IPEndPoint(IPAddress.Loopback, port));
        server.Start();

        if (afterAFailure)
        {
            BreakAConnection(port, Failing.Keys.Last());
        }

        Assert.True(RawInitiator.IsServed(port, Name));
        return new WeakReference(disk);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference FailToStartAndDispose()
    {
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        var disk = new VirtualDisk(DiskBytes, SectorBytes);
        using var server = new DeviceServer(Name, NewDevice(disk), (IPEndPoint)taken.LocalEndpoint);
        _ = Assert.Throws<SocketException>(server.Start);
        return new WeakReference(disk);
    }

    [Fact]
    public void AnOrdinaryConnectionIsNotCalledRebuilt()
    {
        ANewConnectionIsServed();

        Assert.False(_server.ConnectionWasRebuilt);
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

    /// <summary>A server for one test only, beside the one they all have.</summary>
    private static DeviceServer Serve(VplScsiTarget device, out int port, Action<Exception>? giveUp = null)
    {
        port = RawInitiator.FreePort();
        var server = new DeviceServer(Name, device, new IPEndPoint(IPAddress.Loopback, port), giveUp);
        server.Start();
        return server;
    }

    /// <summary>Logs in, sends what the library fails on, and is cut off.</summary>
    private static void BreakAConnection(int port, string message)
    {
        using RawInitiator broken = RawInitiator.LetIn(port, Name, "MaxRecvDataSegmentLength=-1");
        Failing[message](broken);
        Assert.Null(broken.Answer());
    }

    /// <summary>What an answer is and what it says about the command.</summary>
    private static byte[] Kind(byte[]? answer) => [answer![0], answer[3]];

    private static VplScsiTarget NewDevice(VirtualDisk? disk = null) => new(
        disk ?? new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties { SizeBytes = DiskBytes, SectorSize = SectorSizeKind.Native512, Removable = true },
        "VPLTESTSERIAL07");

    private void ANewConnectionIsServed() => Assert.True(RawInitiator.IsServed(_port, Name), "Nobody answers at the port any more.");
}
