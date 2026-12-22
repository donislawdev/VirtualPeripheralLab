using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Text;
using Xunit;

namespace Vpl.Adapters.Observation.Tests;

/// <summary>
/// Decoding kernel events from copied bytes, and the check that the system still describes each
/// kind of event the way the decoder was measured on.
/// </summary>
/// <remarks>
/// The bytes are written here in the layout probe A2 read on the test machine. What these tests
/// cannot show is that Windows still sends that layout - the session's check against TDH says that
/// on every run, and its refusal is tested here as a pure comparison.
/// </remarks>
public sealed class KernelEventsTests
{
    [Fact]
    public void AWriteGivesItsRequestFileObjectAndKeyFromTheirMeasuredOffsets()
    {
        byte[] copied = Event(KernelEvents.KernelFile, id: 16, version: 1, data =>
        {
            data.Write(4096UL);         // ByteOffset
            data.Write(0x1111UL);       // Irp
            data.Write(0x2222UL);       // FileObject
            data.Write(0x3333UL);       // FileKey
            data.Write(77U);            // IssuingThreadId
            data.Write(65536U);         // IOSize
            data.Write(0x00060A43U);    // IOFlags
            data.Write(0U);             // ExtraFlags
        });

        KernelLayout layout = Assert.IsType<KernelLayout>(KernelEvents.LayoutOf(copied, out _, out _, out _, out bool wide));

        Assert.True(wide);
        Assert.True(KernelEvents.TryDecode(layout, copied, out KernelRecord record));
        Assert.Equal(KernelEventKind.Write, record.Kind);
        Assert.Equal(0x1111UL, record.Irp);
        Assert.Equal(0x2222UL, record.FileObject);
        Assert.Equal(0x3333UL, record.FileKey);
        Assert.Equal(0x00060A43U, record.IoFlags);
        Assert.Equal(1234, record.IssuerProcessId);
        Assert.Equal(987_654_321L, record.Timestamp);
    }

    [Fact]
    public void ACreateGivesTheNameUpToItsTerminatingZero()
    {
        byte[] copied = Event(KernelEvents.KernelFile, id: 12, version: 1, data =>
        {
            data.Write(0x10UL);
            data.Write(0x20UL);
            data.Write(1U);                     // IssuingThreadId
            data.Write(0x03000021U);            // CreateOptions, the disposition in the top byte
            data.Write(0U);
            data.Write(0U);
            data.Write(Encoding.Unicode.GetBytes(@"\Device\HarddiskVolume7\out.bin" + "\0" + "garbage"));
        });

        KernelLayout layout = KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!;

        Assert.True(KernelEvents.TryDecode(layout, copied, out KernelRecord record));
        Assert.Equal(@"\Device\HarddiskVolume7\out.bin", record.Name.ToString());
        Assert.Equal(0x20UL, record.FileObject);
        Assert.Equal(0x03000021U, record.CreateOptions);
    }

    [Fact]
    public void AnOperationEndGivesItsStatusAndTheBytesItMoved()
    {
        byte[] copied = Event(KernelEvents.KernelFile, id: 24, version: 0, data =>
        {
            data.Write(0x1111UL);
            data.Write(512UL);
            data.Write(0xC00000A2U);
        });

        Assert.True(KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out KernelRecord record));
        Assert.Equal(512UL, record.ExtraInformation);
        Assert.Equal(0xC00000A2U, record.Status);
    }

    [Fact]
    public void AProcessStartReadsTheImageAfterALabelOfAnyLength()
    {
        byte[] copied = Event(KernelEvents.KernelProcess, id: 1, version: 4, data =>
        {
            data.Write(5120U);                  // ProcessID
            data.Write(4242UL);                 // ProcessSequenceNumber
            data.Write(0UL);                    // CreateTime
            data.Write(900U);                   // ParentProcessID
            data.Write(4100UL);                 // ParentProcessSequenceNumber
            data.Write(1U);                     // SessionID
            data.Write(0U);                     // Flags
            data.Write(1U);                     // ProcessTokenElevationType
            data.Write(1U);                     // ProcessTokenIsElevated
            data.Write((byte)1);                // SID revision
            data.Write((byte)2);                // two sub-authorities
            data.Write(new byte[] { 0, 0, 0, 0, 0, 16 });
            data.Write(12288U);
            data.Write(7U);
            data.Write(Encoding.Unicode.GetBytes(@"\Device\HarddiskVolume3\Tools\writer.exe" + "\0"));
        });

        Assert.True(KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out KernelRecord record));
        Assert.Equal(5120, record.ProcessId);
        Assert.Equal(4242L, record.SequenceNumber);
        Assert.Equal(900, record.ParentProcessId);
        Assert.Equal(4100L, record.ParentSequenceNumber);
        Assert.Equal(@"\Device\HarddiskVolume3\Tools\writer.exe", record.Name.ToString());
    }

    [Fact]
    public void DataShorterThanTheLayoutIsRefusedRatherThanReadPastItsEnd()
    {
        byte[] copied = Event(KernelEvents.KernelFile, id: 16, version: 1, data => data.Write(4096UL));

        Assert.False(KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out _));
    }

    /// <summary>What the session copies out of an event is what the reader finds in it.</summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void ACopiedEventReadsBackAsTheHeaderAndDataItWasCopiedFrom()
    {
        EtwNative.EVENT_HEADER header = default;
        header.ProcessId = 5120;
        header.TimeStamp = 123_456_789L;
        header.ProviderId = KernelEvents.KernelFile;
        header.EventDescriptor.Id = 16;
        header.EventDescriptor.Version = 1;
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] copied = new byte[KernelEvents.HeaderLength + data.Length];

        KernelEvents.CopyInto(header, data, copied);

        Assert.NotNull(KernelEvents.LayoutOf(copied, out Guid provider, out ushort id, out byte version, out _));
        Assert.Equal(KernelEvents.KernelFile, provider);
        Assert.Equal((ushort)16, id);
        Assert.Equal((byte)1, version);
        Assert.Equal(123_456_789L, KernelEvents.TimestampOf(copied));
        Assert.Equal(5120, BinaryPrimitives.ReadInt32LittleEndian(copied.AsSpan(12)));
        Assert.Equal(data, copied[KernelEvents.HeaderLength..]);
    }

    /// <summary>
    /// 🔴 A destination shorter than header and data is refused, never written past - the reason the
    /// copy is made of spans (CodeQL cs/unvalidated-local-pointer-arithmetic).
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void ACopyIntoTooShortABufferIsRefusedRatherThanWrittenPastItsEnd()
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];

        _ = Assert.ThrowsAny<ArgumentException>(
            () => KernelEvents.CopyInto(default, data, new byte[KernelEvents.HeaderLength + data.Length - 1]));
        _ = Assert.ThrowsAny<ArgumentException>(
            () => KernelEvents.CopyInto(default, [], new byte[KernelEvents.HeaderLength - 1]));
    }

    [Fact]
    public void EventsTheMonitorHasNoUseForHaveNoLayout()
    {
        Assert.Null(KernelEvents.Find(KernelEvents.KernelFile, 30));
        Assert.Null(KernelEvents.Find(KernelEvents.KernelProcess, 5));
        Assert.Null(KernelEvents.Find(Guid.NewGuid(), 12));
    }

    [Fact]
    public void ADescriptionThatDiffersInAnyNameOrTypeIsNotTheMeasuredLayout()
    {
        KernelLayout write = KernelEvents.Find(KernelEvents.KernelFile, 16)!;
        KernelLayout start = KernelEvents.Find(KernelEvents.KernelProcess, 1)!;

        Assert.True(KernelEvents.Matches(write, write.Fields));
        Assert.False(KernelEvents.Matches(write, [.. write.Fields.Take(7)]));
        Assert.False(KernelEvents.Matches(write, [.. write.Fields, new KernelField("Extra", 8)]));
        Assert.False(KernelEvents.Matches(write, [.. write.Fields.Select((field, index) => index == 5 ? field with { InType = 10 } : field)]));
        Assert.False(KernelEvents.Matches(write, [.. write.Fields.Select((field, index) => index == 1 ? field with { Name = "Request" } : field)]));

        // The process events carry more fields than the decoder reads, and that is allowed.
        Assert.True(KernelEvents.Matches(start, [.. start.Fields, new KernelField("ImageChecksum", 8)]));
    }

    /// <summary>A copied event: the 80 byte header of 64-bit Windows, then the data.</summary>
    private static byte[] Event(Guid provider, ushort id, byte version, Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(new byte[KernelEvents.HeaderLength]);
            write(writer);
        }

        byte[] copied = stream.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(copied.AsSpan(4), 0x40);
        BinaryPrimitives.WriteInt32LittleEndian(copied.AsSpan(12), 1234);
        BinaryPrimitives.WriteInt64LittleEndian(copied.AsSpan(16), 987_654_321L);
        provider.TryWriteBytes(copied.AsSpan(24));
        BinaryPrimitives.WriteUInt16LittleEndian(copied.AsSpan(40), id);
        copied[42] = version;
        return copied;
    }
}
