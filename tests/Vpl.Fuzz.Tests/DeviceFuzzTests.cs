using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CsCheck;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Vpl.Tests;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>The virtual device, whose commands arrive over a local connection from whoever opens one.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class DeviceFuzzTests
{
    private const int Sector = 512;

    private const int Sectors = 256;

    /// <summary>The operations the device answers itself or counts. Any other byte is drawn too.</summary>
    private static readonly byte[] KnownOperations =
        [0x00, 0x03, 0x08, 0x0A, 0x12, 0x1A, 0x1B, 0x25, 0x28, 0x2A, 0x35, 0x5A, 0x88, 0x8A, 0x91, 0x9E, 0xA0, 0xA8, 0xAA];

    [Fact]
    public void AnyCommandIsAnsweredAndTheDeviceStillWorksAfterIt() =>
        Gen.Select(Gen.OneOf(Gen.OneOf(KnownOperations), Gen.Byte), Gen.Byte.Array[15], Gen.Byte.Array[0, 2 * Sector], Gen.Int[0, 3])
            .Holds(
                500,
                drawn =>
                {
                    VplScsiTarget target = NewTarget();
                    byte[] command = [drawn.Item1, .. drawn.Item2];

                    target.ExecuteCommand(command, new LUNStructure((ushort)drawn.Item4), drawn.Item3, out byte[] answer);
                    Assert.NotNull(answer);

                    byte[] written = [.. Enumerable.Repeat((byte)0xA5, Sector)];
                    Assert.Equal(SCSIStatusCodeName.Good, target.ExecuteCommand(Block(0x2A, 7), new LUNStructure(0), written, out _));
                    Assert.Equal(SCSIStatusCodeName.Good, target.ExecuteCommand(Block(0x28, 7), new LUNStructure(0), [], out byte[] read));
                    Assert.Equal(written, read);
                },
                drawn => $"command {drawn.Item1:X2}{Inputs.Show(drawn.Item2)} with {drawn.Item3.Length} bytes to unit {drawn.Item4}");

    /// <summary>
    /// Whatever another program on this machine sends to the port, whoever uses the device goes on using it over the
    /// same connection. The library reads these messages, and one it failed on used to end the program.
    /// </summary>
    /// <remarks>The other program may ask to be let in first. It is refused, because the device admits one at a time.</remarks>
    [Fact]
    public void AnyMessageAtThePortLeavesTheDeviceToWhoeverUsesIt()
    {
        VplScsiTarget device = NewTarget();

        Gen.Select(Gen.Bool, Messages)
            .Holds(
                60,
                drawn =>
                {
                    using DeviceServer server = Serve(device, out int port);
                    using var user = new RawInitiator(port);
                    Assert.True(RawInitiator.LetsIn(user.LogIn(ServedName)));

                    Send(port, drawn.Item1, drawn.Item2);

                    Assert.True(user.IsAnswered(), "Whoever uses the device was cut off by somebody else's message.");
                },
                drawn => $"asked to be let in {drawn.Item1}: {Show(drawn.Item2)}");
    }

    /// <summary>
    /// Whatever the user of the device sends, which is Windows, the next connection is served. Windows does send
    /// messages the library cannot read: the rest of a write to a device that has just gone.
    /// </summary>
    [Fact]
    public void AnyMessageFromWhoeverUsesTheDeviceCostsAtMostTheConnection()
    {
        VplScsiTarget device = NewTarget();

        Messages.Holds(
            60,
            drawn =>
            {
                using DeviceServer server = Serve(device, out int port);
                Send(port, asksToBeLetIn: true, drawn);
                Assert.True(RawInitiator.IsServed(port, ServedName), "The device answers nobody any more.");
            },
            Show);
    }

    /// <summary>The kinds of message an initiator sends: ping, command, task, login, text, data, logout.</summary>
    private static readonly byte[] KnownMessages = [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x40, 0x41, 0x43, 0x44, 0x46];

    /// <summary>One to four messages, half of them of a kind that means something.</summary>
    /// <remarks>
    /// The length a command announces stays small. The library sets that much memory aside at once, so a
    /// random length would measure the memory of this machine.
    /// </remarks>
    private static Gen<(byte Kind, byte[] Fields, byte[] Data, uint Announced)[]> Messages { get; } =
        Gen.Select(Gen.OneOf(Gen.OneOf(KnownMessages), Gen.Byte), Gen.Byte.Array[RawInitiator.HeaderBytes - 1], Gen.Byte.Array[0, 64], Gen.UInt[0, 1 << 16]).Array[1, 4];

    private static string Show((byte Kind, byte[] Fields, byte[] Data, uint Announced)[] messages) =>
        string.Join(" then ", messages.Select(sent => $"{sent.Kind:X2}{Inputs.Show(sent.Fields)} announcing {sent.Announced} with {Inputs.Show(sent.Data)}"));

    /// <summary>Serves on a port that was free, and takes another when somebody was faster. The long search does this on every core.</summary>
    private static DeviceServer Serve(VplScsiTarget device, out int port)
    {
        for (int left = 20; ; left--)
        {
            port = RawInitiator.FreePort();
            var server = new DeviceServer(ServedName, device, new IPEndPoint(IPAddress.Loopback, port));

            try
            {
                server.Start();
                return server;
            }
            catch (SocketException taken) when (left > 0 && taken.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                server.Dispose();
            }
        }
    }

    private const string ServedName = "iqn.2026-08.dev.vpl.tests:fuzz";

    private static void Send(int port, bool asksToBeLetIn, (byte Kind, byte[] Fields, byte[] Data, uint Announced)[] messages)
    {
        try
        {
            using var initiator = new RawInitiator(port);

            if (asksToBeLetIn)
            {
                _ = initiator.LogIn(ServedName);
            }

            for (int index = 0; index < messages.Length; index++)
            {
                byte[] header = [messages[index].Kind, .. messages[index].Fields];
                header[4] = 0;
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20), messages[index].Announced);
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(24), (uint)index);
                initiator.Send(header, messages[index].Data);
            }

            initiator.Finish(milliseconds: 100);
        }
        catch (Exception closed) when (closed is IOException or SocketException)
        {
            // Closed by the server in the middle, which is one of the right answers.
        }
    }

    /// <summary>The device against the simplest thing it could be: an array, and a list of what was held back.</summary>
    [Fact]
    public void TheDiskHoldsExactlyWhatWasWrittenToIt() =>
        DiskStep.Array[1, 30].Holds(1_000, steps => new DiskAndModel().Follow(steps), steps => string.Join(", ", steps));

    /// <summary>Which bytes a read returns wrong does not depend on how the read was split.</summary>
    [Fact]
    public void CorruptionTouchesTheSameBytesHoweverTheReadIsSplit() =>
        Gen.Select(Gen.Long[0, 100_000], Gen.Int[1, 400], Gen.Int[1, 60], Gen.Long[0, 101_000], Gen.Long[0, 101_000])
            .Holds(
                2_000,
                drawn =>
                {
                    (long at, int length, int piece, long offset, long reach) = drawn;
                    var whole = new byte[length];
                    long altered = SectorCorruption.Apply(whole, at, offset, reach);

                    var joined = new List<byte>();
                    long alteredInPieces = 0;

                    foreach (byte[] part in new byte[length].Chunk(piece))
                    {
                        alteredInPieces += SectorCorruption.Apply(part, at + joined.Count, offset, reach);
                        joined.AddRange(part);
                    }

                    Assert.Equal(whole, joined);
                    Assert.Equal(altered, alteredInPieces);
                    Assert.Equal(Enumerable.Range(0, length).Count(index => at + index >= offset && at + index - offset < reach), altered);
                },
                drawn => $"{drawn.Item2} bytes at {drawn.Item1} in pieces of {drawn.Item3}, corrupted from {drawn.Item4} for {drawn.Item5}");

    [Fact]
    public void MarkingAnAnswerChangesOneBitOrNothing() =>
        Gen.Select(Gen.Byte.Array[0, 64], Gen.OneOf(ScsiAnswers.ModeSense6Opcode, ScsiAnswers.ModeSense10Opcode))
            .Holds(
                5_000,
                drawn =>
                {
                    foreach (Action<byte[]> mark in (Action<byte[]>[])
                        [answer => ScsiAnswers.MarkWriteProtected(answer, drawn.Item2), answer => ScsiAnswers.MarkWriteCacheEnabled(answer, drawn.Item2)])
                    {
                        byte[] marked = [.. drawn.Item1];
                        mark(marked);
                        Assert.True(drawn.Item1.Zip(marked, (before, after) => int.PopCount(before ^ after)).Sum() <= 1);
                    }
                },
                drawn => $"{Inputs.Show(drawn.Item1)} to {drawn.Item2:X2}");

    /// <summary>Which disk is ours is read out of an answer Windows fills in, so any answer has to be safe to read.</summary>
    [Fact]
    public void TheSerialNumberIsReadFromWhereverTheAnswerPutsIt() =>
        Gen.Select(Gen.Byte.Array[0, 120], Gen.Int[-10, 200], Gen.Int[28, 100], Gen.Char['0', 'Z'].Array[1, 16])
            .Holds(
                5_000,
                drawn =>
                {
                    (byte[] noise, int length, int at, char[] serial) = drawn;
                    _ = DriveIdentity.SerialFrom(noise, length);

                    var answer = new byte[at + serial.Length + 1];
                    BitConverter.TryWriteBytes(answer.AsSpan(24), at);
                    Encoding.ASCII.GetBytes(serial, 0, serial.Length, answer, at);
                    Assert.Equal(new string(serial), DriveIdentity.SerialFrom(answer, answer.Length));
                },
                drawn => $"{Inputs.Show(drawn.Item1)} of {drawn.Item2}, {new string(drawn.Item4)} at {drawn.Item3}");

    /// <summary>
    /// Where a file lies is read out of answers Windows fills in, on a volume a fault may have damaged. Any
    /// answer has to be safe to read, and the asking has to end: an answer taken moves on, any other is refused.
    /// </summary>
    [Fact]
    public void WhereAFileLiesIsReadFromAnyAnswerAndTheAskingEnds() =>
        Gen.Select(Gen.OneOf(Gen.Byte.Array[0, 90], ExtentAnswer).Array[1, 6], Gen.Long[0, 1L << 44], Gen.OneOf(512, 4096), Gen.OneOf(512L, 4096L, 2L << 20))
            .Holds(
                5_000,
                drawn =>
                {
                    (byte[][] answers, long size, int sectorBytes, long clusterBytes) = drawn;
                    var extents = new FileExtents(new ClusterPlacement(1L << 20, clusterBytes, sectorBytes));

                    foreach (byte[] answer in answers)
                    {
                        long from = extents.NextCluster;
                        Assert.Equal(extents.Take(answer), extents.NextCluster > from);
                    }

                    IReadOnlyList<SectorRun> runs = extents.Covering(size);
                    Assert.True(
                        runs.Where(run => run.Count > 0).Sum(run => (decimal)run.Count) <= (size + sectorBytes - 1) / sectorBytes,
                        "The file takes more of the device than it is long.");
                },
                drawn => $"{string.Join(" then ", drawn.Item1.Select(Inputs.Show))}, {drawn.Item2} bytes, sector {drawn.Item3}, cluster {drawn.Item4}");

    /// <summary>An answer shaped as Windows shapes it, with numbers no healthy volume gives among the ordinary ones.</summary>
    private static readonly Gen<byte[]> ExtentAnswer =
        Gen.Select(Gen.Int[-1, 8], Gen.Select(Gen.OneOf(Gen.Long[0, 40], Gen.Long), Gen.OneOf(Gen.Long[-1, 4_000], Gen.Long)).Array[0, 6])
            .Select((count, pieces) => new List<byte>(
                [.. BitConverter.GetBytes((long)count), .. new byte[8], .. pieces.SelectMany(piece => BitConverter.GetBytes(piece.Item1).Concat(BitConverter.GetBytes(piece.Item2)))]).ToArray());

    /// <summary>Logging out goes by this answer, so a session of somebody else's target must never be in it.</summary>
    [Fact]
    public void OnlySessionsOfOurTargetsAreEverNamed() =>
        Gen.Select(Gen.Bool, Gen.UInt, Gen.Int[0, 3]).Array[0, 6].Holds(
            3_000,
            sessions =>
            {
                const string Ours = "iqn.2026-08.dev.vpl:";
                var listing = new StringBuilder("Microsoft iSCSI Initiator\r\n\r\n");
                var expected = new List<string>();

                for (int index = 0; index < sessions.Length; index++)
                {
                    (bool ours, uint number, int otherLines) = sessions[index];
                    string session = $"ffff{number:x12}-{index:x16}";
                    listing.Append("Session Id : ").Append(session).Append("\r\n");
                    listing.Insert(listing.Length, "Something else : 40 00 01 37\r\n", otherLines);
                    listing.Append("Target Name : ").Append(ours ? Ours : "iqn.1991-05.com.example:").Append("disk").Append(index).Append("\r\n\r\n");

                    if (ours)
                    {
                        expected.Add(session);
                        Assert.Equal(session, InitiatorSessionList.SessionIdFor(listing.ToString(), $"{Ours}disk{index}"));
                    }
                }

                Assert.Equal(expected, InitiatorSessionList.SessionIdsUnder(listing.ToString(), Ours));
            },
            sessions => string.Join(", ", sessions));

    private static VplScsiTarget NewTarget() => new(
        new VirtualDisk(Sectors * Sector, Sector),
        new DeviceProperties { SizeBytes = Sectors * Sector, SectorSize = SectorSizeKind.Native512, Removable = true },
        "VPLFUZZSERIAL01");

    private static byte[] Block(byte operation, byte sector) => [operation, 0, 0, 0, 0, sector, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0];

    private static readonly Gen<DiskAction> DiskStep = Gen.Select(
        Gen.Int[0, 6],
        Gen.Frequency((8, Gen.Long[0, Sectors + 2]), (1, Gen.Long[-3, -1]), (2, Gen.Long[long.MaxValue / 1024, long.MaxValue]), (1, Gen.Int[52, 62].Select(power => 1L << power))),
        Gen.Int[1, 5],
        Gen.Byte,
        (kind, sector, count, value) => new DiskAction(kind, sector, count, value));

    private readonly record struct DiskAction(int Kind, long At, int Count, byte Value)
    {
        public override string ToString() => this.Kind switch
        {
            0 or 1 => $"write {this.Count} x {this.Value:X2} at {this.At}",
            2 => $"read {this.Count} at {this.At}",
            3 => this.Count % 2 == 0 ? "hold back" : "stop holding back",
            4 => "commit",
            5 => "pull out",
            _ => $"refuse {this.Count} x {this.Value:X2} at {this.At}",
        };
    }

    private sealed class DiskAndModel
    {
        private readonly VirtualDisk disk = new(Sectors * Sector, Sector);
        private readonly byte[] medium = new byte[Sectors * Sector];
        private readonly Dictionary<long, byte> heldBack = [];

        /// <summary>The last value every sector was sent, whether or not it got anywhere.</summary>
        private readonly Dictionary<long, byte> sent = [];
        private bool holding;

        public void Follow(DiskAction[] steps)
        {
            Assert.True(this.disk.TryPrepareWriteBackCache());

            foreach (DiskAction step in steps)
            {
                this.Take(step);
            }

            Assert.Equal(this.Expected(new DiskAction(2, 0, Sectors, 0)), this.disk.ReadSectors(0, Sectors));
            Assert.Equal(this.holding && this.heldBack.Count > 0, this.disk.CommitWriteBackCache() > 0);
            this.Committed();

            if (this.holding)
            {
                this.disk.EndWithholding();
            }

            this.disk.LoseWhatWasGivenUp();
            Assert.Equal(this.medium, this.disk.ReadSectors(0, Sectors));

            MediumDivergence divergence = this.disk.ReadDivergence();
            Assert.True(divergence.Complete);
            Assert.Equal(this.NotOnTheMedium(), divergence.Sectors);
        }

        private void Take(DiskAction step)
        {
            switch (step.Kind)
            {
                case 0 or 1:
                    this.disk.WriteSectors(step.At, [.. Enumerable.Repeat(step.Value, step.Count * Sector)]);
                    this.Wrote(step);
                    break;
                case 2:
                    Assert.Equal(this.Expected(step), this.disk.ReadSectors(step.At, step.Count));
                    break;
                case 3:
                    this.Switch(step.Count % 2 == 0);
                    break;
                case 4:
                    this.disk.CommitWriteBackCache();
                    this.Committed();
                    break;
                case 5:
                    this.disk.LoseWhatWasGivenUp();
                    this.PulledOut();
                    break;
                case 6 when this.heldBack.Count == 0:
                    // A device never refuses writes while it still holds some back: the cache is lost first.
                    this.disk.NoteRefusedWrite(step.At, [.. Enumerable.Repeat(step.Value, step.Count * Sector)]);
                    this.Sent(step);
                    break;
                default:
                    break;
            }
        }

        private void Switch(bool hold)
        {
            if (hold)
            {
                this.disk.BeginWithholding();
                this.PulledOut();
            }
            else
            {
                this.disk.EndWithholding();
            }

            this.holding = hold;
        }

        /// <summary>What a period lost is shown until now. A period still running keeps what it holds.</summary>
        private void PulledOut()
        {
            if (!this.holding)
            {
                this.heldBack.Clear();
            }
        }

        private void Sent(DiskAction step)
        {
            for (int index = 0; index < step.Count && step.At >= 0 && step.At <= long.MaxValue - index; index++)
            {
                this.sent[step.At + index] = step.Value;
            }
        }

        /// <summary>Every sector whose last value is not what a read gives, and past the end a read gives zeros.</summary>
        private IEnumerable<DivergentSector> NotOnTheMedium() =>
            from sector in this.sent
            where sector.Value != (sector.Key < Sectors ? this.medium[sector.Key * Sector] : 0)
            orderby sector.Key
            select new DivergentSector(sector.Key, 0);

        private void Wrote(DiskAction step)
        {
            this.Sent(step);

            for (long sector = 0; sector < step.Count; sector++)
            {
                if (step.At < 0 || step.At >= Sectors - sector)
                {
                    continue;
                }

                if (this.holding)
                {
                    this.heldBack[step.At + sector] = step.Value;
                }
                else
                {
                    this.heldBack.Remove(step.At + sector);
                    Array.Fill(this.medium, step.Value, (int)(step.At + sector) * Sector, Sector);
                }
            }
        }

        private void Committed()
        {
            if (!this.holding)
            {
                return;
            }

            foreach ((long sector, byte value) in this.heldBack)
            {
                Array.Fill(this.medium, value, (int)sector * Sector, Sector);
            }

            this.heldBack.Clear();
        }

        /// <summary>Nothing for a sector below zero, and zeros past the end, which is what the device answers.</summary>
        private byte[] Expected(DiskAction step)
        {
            if (step.At < 0)
            {
                return [];
            }

            var expected = new byte[step.Count * Sector];

            for (int index = 0; index < expected.Length; index++)
            {
                long sector = step.At + (index / Sector);

                if (step.At < Sectors && sector < Sectors)
                {
                    expected[index] = this.heldBack.TryGetValue(sector, out byte held) ? held : this.medium[(step.At * Sector) + index];
                }
            }

            return expected;
        }
    }
}
