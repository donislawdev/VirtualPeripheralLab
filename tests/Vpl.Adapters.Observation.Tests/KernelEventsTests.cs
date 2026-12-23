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

    /// <summary>A deletion and its taking back are the same event, and only this value tells one from the other.</summary>
    [Theory]
    [InlineData(1UL)]
    [InlineData(0UL)]
    public void AChangeToAFilesInformationGivesTheValueItSets(ulong value)
    {
        byte[] copied = Event(KernelEvents.KernelFile, id: 18, version: 1, data =>
        {
            data.Write(0x1111UL);
            data.Write(0x20UL);
            data.Write(0xF00UL);
            data.Write(value);
            data.Write(77);
            data.Write(13);
        });

        Assert.True(KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out KernelRecord record));
        Assert.Equal(KernelEventKind.SetDelete, record.Kind);
        Assert.Equal((0x1111UL, 0x20UL, 0xF00UL, value), (record.Irp, record.FileObject, record.FileKey, record.ExtraInformation));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void AProcessStartReadsTheNameAfterAnOwnerOfAnyLength(int subAuthorities)
    {
        KernelRecord record = Decoded(Process(operation: 1, exitCode: 259, subAuthorities, "a-program-with-quite-a-long-name.exe", "whatever"));

        Assert.Equal(KernelEventKind.ProcessStart, record.Kind);
        Assert.Equal(5120, record.ProcessId);
        Assert.Equal(900, record.ParentProcessId);
        Assert.Equal("a-program-with-quite-a-long-name.exe", record.Name.ToString());
    }

    /// <summary>
    /// The system writes only the low byte of each character of a program's name, measured 2026-12-23 with a
    /// program named in Polish and Japanese. The command line in the same event has the name whole.
    /// </summary>
    [Fact]
    public void ANameCutToOneBytePerCharacterIsReadWholeFromTheCommandLine()
    {
        const string Name = "za\u017C\u00F3\u0142\u0107-\u65E5\u672C.exe";

        Assert.Equal(Name, Decoded(Process(1, 0, 5, Name, $"\"C:\\Tools\\{Name}\" /quiet")).Name.ToString());
        Assert.Equal("za|?B?-?,.exe", Decoded(Process(1, 0, 5, Name, "tool /quiet")).Name.ToString());
    }

    [Fact]
    public void AProcessEndGivesTheCodeItEndedWith()
    {
        KernelRecord record = Decoded(Process(operation: 2, exitCode: -5, subAuthorities: 5, "writer.exe", "writer"));

        Assert.Equal(KernelEventKind.ProcessEnd, record.Kind);
        Assert.Equal(5120, record.ProcessId);
        Assert.Equal(-5, record.ExitCode);
    }

    [Fact]
    public void AProcessStartThatEndsInsideItsOwnerIsRefused()
    {
        byte[] whole = Process(1, 0, 5, "writer.exe", "writer");

        Assert.False(TryDecode(whole[..(KernelEvents.HeaderLength + 52)]));
        Assert.False(TryDecode(whole[..(KernelEvents.HeaderLength + 60)]));
        Assert.True(TryDecode(whole));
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

    /// <summary>A blank the decoder itself would not recognise would teach the system about another kind of event.</summary>
    [Fact]
    public void TheEventsTheSystemIsAskedAboutBeforehandAreOnesTheDecoderReads()
    {
        var asked = KernelLayouts.OneOfEachSource().ToList();

        Assert.Equal([KernelEvents.KernelFile, KernelEvents.ProcessClass], asked.Select(one => new Guid(one.Blank.AsSpan(24, 16))));
        Assert.All(asked, one =>
        {
            Assert.Same(one.Layout, KernelEvents.LayoutOf(one.Blank, out _, out _, out byte version, out bool wide));
            Assert.Equal(one.Layout.Version, version);
            Assert.True(wide);
        });
    }

    [Fact]
    public void EventsTheMonitorHasNoUseForHaveNoLayout()
    {
        Assert.Null(KernelLayouts.Find(KernelEvents.KernelFile, 30));

        // The processes already running when the session starts, and the last mark of one that ended.
        Assert.Null(KernelLayouts.Find(KernelEvents.ProcessClass, 3));
        Assert.Null(KernelLayouts.Find(KernelEvents.ProcessClass, 39));
        Assert.Null(KernelLayouts.Find(Guid.NewGuid(), 12));
    }

    [Fact]
    public void ADescriptionThatDiffersInAnyNameOrTypeIsNotTheMeasuredLayout()
    {
        KernelLayout write = KernelLayouts.Find(KernelEvents.KernelFile, 16)!;
        KernelLayout start = KernelLayouts.Find(KernelEvents.ProcessClass, 1)!;

        Assert.True(KernelLayouts.Matches(write, write.Fields));
        Assert.False(KernelLayouts.Matches(write, [.. write.Fields.Take(7)]));
        Assert.False(KernelLayouts.Matches(write, [.. write.Fields, new KernelField("Extra", 8)]));
        Assert.False(KernelLayouts.Matches(write, [.. write.Fields.Select((field, index) => index == 5 ? field with { InType = 10 } : field)]));
        Assert.False(KernelLayouts.Matches(write, [.. write.Fields.Select((field, index) => index == 1 ? field with { Name = "Request" } : field)]));

        // The process events carry more fields than the decoder reads, and that is allowed.
        Assert.True(KernelLayouts.Matches(start, [.. start.Fields, new KernelField("PackageFullName", 1)]));
    }

    /// <summary>An event of the process class: no id, and the operation says what happened.</summary>
    private static byte[] Process(byte operation, int exitCode, int subAuthorities, string name, string commandLine)
    {
        byte[] copied = Event(KernelEvents.ProcessClass, id: 0, version: 4, data =>
        {
            data.Write(0xFFFF_8289_3EFA_8080UL);    // UniqueProcessKey
            data.Write(5120U);                      // ProcessId
            data.Write(900U);                       // ParentId
            data.Write(1U);                         // SessionId
            data.Write(exitCode);                   // ExitStatus
            data.Write(0x5E65_A000UL);              // DirectoryTableBase
            data.Write(0U);                         // Flags

            if (subAuthorities == 0)
            {
                data.Write(0U);                     // no owner
            }
            else
            {
                data.Write(0xFFFF_B289_B593_88A0UL);
                data.Write(0UL);
                data.Write((byte)1);                // SID revision
                data.Write((byte)subAuthorities);
                data.Write(new byte[6 + (4 * subAuthorities)]);
            }

            data.Write(name.Select(character => (byte)character).Append((byte)0).ToArray());
            data.Write(Encoding.Unicode.GetBytes(commandLine + "\0\0\0"));
        });

        copied[45] = operation;
        return copied;
    }

    private static KernelRecord Decoded(byte[] copied)
    {
        Assert.True(KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out KernelRecord record));
        return record;
    }

    private static bool TryDecode(byte[] copied) =>
        KernelEvents.TryDecode(KernelEvents.LayoutOf(copied, out _, out _, out _, out _)!, copied, out _);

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
