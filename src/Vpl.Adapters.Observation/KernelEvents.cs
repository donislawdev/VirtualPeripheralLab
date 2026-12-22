using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Observation;

/// <summary>What a decoded kernel event is to the monitor.</summary>
internal enum KernelEventKind : byte
{
    /// <summary>A file key got a name (Kernel-File 10).</summary>
    NameCreate,

    /// <summary>A file key lost its name (Kernel-File 11).</summary>
    NameDelete,

    /// <summary>A file was opened (Kernel-File 12). The only event that names the file it opens.</summary>
    Create,

    /// <summary>The last handle of an open file was closed (Kernel-File 13).</summary>
    Cleanup,

    /// <summary>An open file was released by the system (Kernel-File 14). Ends a file object's life.</summary>
    Close,

    /// <summary>Kernel-File 15.</summary>
    Read,

    /// <summary>Kernel-File 16.</summary>
    Write,

    /// <summary>Size, times, attributes and the like were set (Kernel-File 17).</summary>
    SetInformation,

    /// <summary>A file was marked for deletion (Kernel-File 18).</summary>
    SetDelete,

    /// <summary>A rename was asked for (Kernel-File 19).</summary>
    Rename,

    /// <summary>Kernel-File 21.</summary>
    Flush,

    /// <summary>An operation the monitor does not count, read only so that its end is not taken for somebody else's.</summary>
    ReserveOnly,

    /// <summary>An operation ended, with its status and the bytes it moved (Kernel-File 24).</summary>
    OperationEnd,

    /// <summary>A file was deleted, with its path (Kernel-File 26).</summary>
    DeletePath,

    /// <summary>A file was renamed, with its new path (Kernel-File 27).</summary>
    RenamePath,

    /// <summary>Kernel-Process 1.</summary>
    ProcessStart,

    /// <summary>Kernel-Process 2.</summary>
    ProcessEnd,
}

/// <summary>How the fields of a kind of event lie in its data - one shape shared by several events.</summary>
internal enum KernelEventShape : byte
{
    Name,
    Create,
    Handle,
    ReadWrite,
    Information,
    Path,
    DirectoryEnumeration,
    OperationEnd,
    ProcessStart,
    ProcessEnd,
}

/// <summary>One field as the system's own description of the event names it.</summary>
/// <param name="Name">The property's name.</param>
/// <param name="InType">The property's input type, as TDH numbers it.</param>
internal readonly record struct KernelField(string Name, ushort InType);

/// <summary>A kind of event the decoder reads, with the version and the fields it was measured with.</summary>
/// <param name="Id">The event's id.</param>
/// <param name="Version">The only version the decoder reads. Any other is a layout nobody checked.</param>
/// <param name="Kind">What it is to the monitor.</param>
/// <param name="Shape">Where its fields lie.</param>
/// <param name="Fields">The leading fields, in order, as the system describes them.</param>
/// <param name="MoreMayFollow">Whether the system may describe further fields after these, which the decoder never reads.</param>
internal sealed record KernelLayout(
    ushort Id,
    byte Version,
    KernelEventKind Kind,
    KernelEventShape Shape,
    KernelField[] Fields,
    bool MoreMayFollow);

/// <summary>One kernel event, read out of its data. Only the fields the monitor uses.</summary>
/// <remarks>
/// A ref struct because the name points into the copied event, so a name from another volume is
/// looked at and dropped without ever becoming a string (threat model 8.4).
/// </remarks>
internal ref struct KernelRecord
{
    public KernelEventKind Kind;

    /// <summary>The raw counter at the event, the run's own clock (PROCESS_TRACE_MODE_RAW_TIMESTAMP).</summary>
    public long Timestamp;

    /// <summary>The process the event was raised in, from the event's header.</summary>
    public int IssuerProcessId;

    public ulong Irp;
    public ulong FileObject;
    public ulong FileKey;

    /// <summary>For an operation's end, the bytes it moved. Zero elsewhere.</summary>
    public ulong ExtraInformation;

    /// <summary>For a read or a write, the request's flags (IRP_NOCACHE 0x1, IRP_PAGING_IO 0x2). Zero elsewhere.</summary>
    public uint IoFlags;

    /// <summary>For an open, what it asked for - NtCreateFile's options, with the disposition above them. Zero elsewhere.</summary>
    public uint CreateOptions;

    public uint Status;

    /// <summary>The file's name or path, or the program's image for a process start.</summary>
    public ReadOnlySpan<char> Name;

    /// <summary>For a process event, the process it is about.</summary>
    public int ProcessId;

    public long SequenceNumber;
    public int ParentProcessId;
    public long ParentSequenceNumber;
    public int ExitCode;
}

/// <summary>
/// The kernel events the monitor reads, the layout of each as measured on Windows 11, and the
/// decoding of their data.
/// </summary>
/// <remarks>
/// 🔴 THE LAYOUTS ARE MEASUREMENTS, AND EACH IS CHECKED AGAINST THE SYSTEM BEFORE IT IS TRUSTED. The
/// names and input types below are the system's own description of each event, read on the test
/// machine by probe A2 (2026-11-03, the "#POLA" lines), where decoding by this table and by TDH
/// agreed on 585 thousand events. The session asks TDH once per kind of event and run whether the
/// description still matches, and a kind that does not match - or arrives in another version - is
/// not decoded at all and makes the view incomplete (unknownEventLayout). A guessed layout reads as
/// plausible numbers, which is worse than none.
///
/// ⚠️ Rename (19) and RenamePath (27) were not seen in A2 - no renames in its workload. Their entries
/// follow the events of the same shape, and the check against TDH is what stands behind them.
///
/// Decoding reads copied bytes, so it needs no pointer and a test feeds it arrays of its own.
/// Pointers are eight bytes: the product runs on 64-bit Windows only, and an event with a 32-bit
/// header is refused like any other unknown layout.
/// </remarks>
internal static class KernelEvents
{
    /// <summary>Microsoft-Windows-Kernel-File.</summary>
    public static readonly Guid KernelFile = new("EDD08927-9CC4-4E65-B970-C2560FB5C289");

    /// <summary>Microsoft-Windows-Kernel-Process.</summary>
    public static readonly Guid KernelProcess = new("22FB2CD6-0E7B-422B-A0C7-2FAD1FD0E716");

    /// <summary>Names, creation and closing, reads and writes, information, deletion and paths - the set M1 and A2 measured.</summary>
    public const ulong KernelFileKeywords = 0x1FF0;

    /// <summary>Process starts and ends.</summary>
    public const ulong KernelProcessKeywords = 0x10;

    /// <summary>Informational, the level every event above is raised at.</summary>
    public const byte Level = 4;

    /// <summary>The length of an event header on 64-bit Windows, which the session copies in front of the data.</summary>
    public const int HeaderLength = 80;

    private const ushort Unicode = 1;
    private const ushort UInt32 = 8;
    private const ushort UInt64 = 10;
    private const ushort Pointer = 16;
    private const ushort FileTime = 17;
    private const ushort Sid = 19;

    /// <summary>The header flag that says the event came from a 64-bit context.</summary>
    private const ushort SixtyFourBitHeader = 0x40;

    private static readonly KernelField[] NameFields = [new("FileKey", Pointer), new("FileName", Unicode)];

    private static readonly KernelField[] CreateFields =
    [
        new("Irp", Pointer), new("FileObject", Pointer), new("IssuingThreadId", UInt32), new("CreateOptions", UInt32),
        new("CreateAttributes", UInt32), new("ShareAccess", UInt32), new("FileName", Unicode),
    ];

    private static readonly KernelField[] HandleFields =
        [new("Irp", Pointer), new("FileObject", Pointer), new("FileKey", Pointer), new("IssuingThreadId", UInt32)];

    private static readonly KernelField[] ReadWriteFields =
    [
        new("ByteOffset", UInt64), new("Irp", Pointer), new("FileObject", Pointer), new("FileKey", Pointer),
        new("IssuingThreadId", UInt32), new("IOSize", UInt32), new("IOFlags", UInt32), new("ExtraFlags", UInt32),
    ];

    private static readonly KernelField[] InformationFields =
    [
        new("Irp", Pointer), new("FileObject", Pointer), new("FileKey", Pointer), new("ExtraInformation", Pointer),
        new("IssuingThreadId", UInt32), new("InfoClass", UInt32),
    ];

    private static readonly KernelField[] PathFields = [.. InformationFields, new("FilePath", Unicode)];

    private static readonly KernelField[] DirectoryFields =
    [
        new("Irp", Pointer), new("FileObject", Pointer), new("FileKey", Pointer), new("IssuingThreadId", UInt32),
        new("Length", UInt32), new("InfoClass", UInt32), new("FileIndex", UInt32), new("FileName", Unicode),
    ];

    private static readonly KernelField[] OperationEndFields =
        [new("Irp", Pointer), new("ExtraInformation", Pointer), new("Status", UInt32)];

    private static readonly KernelField[] ProcessStartFields =
    [
        new("ProcessID", UInt32), new("ProcessSequenceNumber", UInt64), new("CreateTime", FileTime),
        new("ParentProcessID", UInt32), new("ParentProcessSequenceNumber", UInt64), new("SessionID", UInt32),
        new("Flags", UInt32), new("ProcessTokenElevationType", UInt32), new("ProcessTokenIsElevated", UInt32),
        new("MandatoryLabel", Sid), new("ImageName", Unicode),
    ];

    private static readonly KernelField[] ProcessEndFields =
    [
        new("ProcessID", UInt32), new("ProcessSequenceNumber", UInt64), new("CreateTime", FileTime),
        new("ExitTime", FileTime), new("ExitCode", UInt32),
    ];

    private static readonly Dictionary<ushort, KernelLayout> FileLayouts = new KernelLayout[]
    {
        new(10, 0, KernelEventKind.NameCreate, KernelEventShape.Name, NameFields, false),
        new(11, 0, KernelEventKind.NameDelete, KernelEventShape.Name, NameFields, false),
        new(12, 1, KernelEventKind.Create, KernelEventShape.Create, CreateFields, false),
        new(13, 1, KernelEventKind.Cleanup, KernelEventShape.Handle, HandleFields, false),
        new(14, 1, KernelEventKind.Close, KernelEventShape.Handle, HandleFields, false),
        new(15, 1, KernelEventKind.Read, KernelEventShape.ReadWrite, ReadWriteFields, false),
        new(16, 1, KernelEventKind.Write, KernelEventShape.ReadWrite, ReadWriteFields, false),
        new(17, 1, KernelEventKind.SetInformation, KernelEventShape.Information, InformationFields, false),
        new(18, 1, KernelEventKind.SetDelete, KernelEventShape.Information, InformationFields, false),
        new(19, 1, KernelEventKind.Rename, KernelEventShape.Information, InformationFields, false),
        new(20, 1, KernelEventKind.ReserveOnly, KernelEventShape.DirectoryEnumeration, DirectoryFields, false),
        new(21, 1, KernelEventKind.Flush, KernelEventShape.Handle, HandleFields, false),
        new(22, 1, KernelEventKind.ReserveOnly, KernelEventShape.Information, InformationFields, false),
        new(23, 1, KernelEventKind.ReserveOnly, KernelEventShape.Information, InformationFields, false),
        new(24, 0, KernelEventKind.OperationEnd, KernelEventShape.OperationEnd, OperationEndFields, false),
        new(26, 1, KernelEventKind.DeletePath, KernelEventShape.Path, PathFields, false),
        new(27, 1, KernelEventKind.RenamePath, KernelEventShape.Path, PathFields, false),
        new(31, 1, KernelEventKind.ReserveOnly, KernelEventShape.Information, InformationFields, false),
        new(32, 1, KernelEventKind.ReserveOnly, KernelEventShape.Information, InformationFields, false),
        new(34, 1, KernelEventKind.ReserveOnly, KernelEventShape.Information, InformationFields, false),
    }.ToDictionary(layout => layout.Id);

    private static readonly Dictionary<ushort, KernelLayout> ProcessLayouts = new KernelLayout[]
    {
        new(1, 4, KernelEventKind.ProcessStart, KernelEventShape.ProcessStart, ProcessStartFields, true),
        new(2, 2, KernelEventKind.ProcessEnd, KernelEventShape.ProcessEnd, ProcessEndFields, true),
    }.ToDictionary(layout => layout.Id);

    /// <summary>The layout the decoder reads for this event, or null when the monitor has no use for it.</summary>
    /// <remarks>
    /// Kernel-File 30 (CreateNewFile) is left out on purpose: it shares the Irp of the create before
    /// it and arrives after that create's end with none of its own (M1), so reading it would only
    /// turn the next use of the Irp into a false orphan.
    /// </remarks>
    public static KernelLayout? Find(Guid provider, ushort id) =>
        provider == KernelFile ? FileLayouts.GetValueOrDefault(id)
        : provider == KernelProcess ? ProcessLayouts.GetValueOrDefault(id)
        : null;

    /// <summary>Whether the system's own description of an event still matches the layout the decoder reads.</summary>
    /// <param name="layout">The layout measured in A2.</param>
    /// <param name="described">The top-level properties as TDH describes them, in order.</param>
    public static bool Matches(KernelLayout layout, IReadOnlyList<KernelField> described)
    {
        if (described.Count < layout.Fields.Length || (!layout.MoreMayFollow && described.Count != layout.Fields.Length))
        {
            return false;
        }

        for (int index = 0; index < layout.Fields.Length; index++)
        {
            if (described[index] != layout.Fields[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a copied event - the header first, its data after it.</summary>
    /// <returns>The event's layout, or null when it is not one the monitor reads.</returns>
    public static KernelLayout? LayoutOf(ReadOnlySpan<byte> copied, out Guid provider, out ushort id, out byte version, out bool sixtyFourBit)
    {
        provider = new Guid(copied.Slice(24, 16));
        id = BinaryPrimitives.ReadUInt16LittleEndian(copied[40..]);
        version = copied[42];
        sixtyFourBit = (BinaryPrimitives.ReadUInt16LittleEndian(copied[4..]) & SixtyFourBitHeader) != 0;
        return Find(provider, id);
    }

    /// <summary>Lays one event out the way everything below reads it: the header, then the event's own data.</summary>
    /// <remarks>
    /// 🔴 SPANS, NOT POINTER ARITHMETIC. The destination comes from a pool, and nothing but the pool's
    /// promise says it is as long as asked for. A shorter one makes this throw an ArgumentException
    /// instead of writing past the array, and the caller counts that event as dropped. CodeQL flagged
    /// the pointer version (cs/unvalidated-local-pointer-arithmetic, 2026-12-14).
    /// </remarks>
    [SupportedOSPlatform("windows")]
    public static void CopyInto(in EtwNative.EVENT_HEADER header, ReadOnlySpan<byte> data, Span<byte> destination)
    {
        MemoryMarshal.Write(destination, in header);
        data.CopyTo(destination[HeaderLength..]);
    }

    /// <summary>The counter at the event, from a copied header.</summary>
    public static long TimestampOf(ReadOnlySpan<byte> copied) => BinaryPrimitives.ReadInt64LittleEndian(copied[16..]);

    /// <summary>Reads the fields the monitor uses out of a copied event of this layout.</summary>
    /// <returns>False when the data is shorter than the layout needs, which is a layout nobody measured.</returns>
    public static bool TryDecode(KernelLayout layout, ReadOnlySpan<byte> copied, out KernelRecord record)
    {
        record = default;
        record.Kind = layout.Kind;
        record.Timestamp = TimestampOf(copied);
        record.IssuerProcessId = BinaryPrimitives.ReadInt32LittleEndian(copied[12..]);

        ReadOnlySpan<byte> data = copied[HeaderLength..];

        if (data.Length < ShortestDataOf(layout.Shape))
        {
            return false;
        }

        switch (layout.Shape)
        {
            case KernelEventShape.Name:
                record.FileKey = U64(data, 0);
                record.Name = Text(data, 8);
                return true;

            case KernelEventShape.Create:
                record.Irp = U64(data, 0);
                record.FileObject = U64(data, 8);
                record.CreateOptions = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
                record.Name = Text(data, 32);
                return true;

            case KernelEventShape.Handle:
            case KernelEventShape.DirectoryEnumeration:
            case KernelEventShape.Information:
                ReadOperation(data, ref record);
                return true;

            case KernelEventShape.ReadWrite:
                ReadOperation(data[8..], ref record);
                record.IoFlags = BinaryPrimitives.ReadUInt32LittleEndian(data[40..]);
                return true;

            case KernelEventShape.Path:
                ReadOperation(data, ref record);
                record.Name = Text(data, 40);
                return true;

            case KernelEventShape.OperationEnd:
                record.Irp = U64(data, 0);
                record.ExtraInformation = U64(data, 8);
                record.Status = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
                return true;

            case KernelEventShape.ProcessStart:
                return TryReadProcessStart(data, ref record);

            case KernelEventShape.ProcessEnd:
                record.ProcessId = BinaryPrimitives.ReadInt32LittleEndian(data);
                record.SequenceNumber = BinaryPrimitives.ReadInt64LittleEndian(data[4..]);
                record.ExitCode = BinaryPrimitives.ReadInt32LittleEndian(data[28..]);
                return true;

            default:
                return false;
        }
    }

    /// <summary>The fewest bytes an event of this shape has. Anything shorter is a layout nobody measured.</summary>
    private static int ShortestDataOf(KernelEventShape shape) => shape switch
    {
        KernelEventShape.Name => 8,
        KernelEventShape.Create => 32,
        KernelEventShape.Handle or KernelEventShape.DirectoryEnumeration => 28,
        KernelEventShape.ReadWrite => 48,
        KernelEventShape.Information or KernelEventShape.Path => 40,
        KernelEventShape.OperationEnd => 20,
        KernelEventShape.ProcessStart => 56,
        KernelEventShape.ProcessEnd => 32,
        _ => int.MaxValue,
    };

    /// <summary>The three fields every operation on an open file carries side by side.</summary>
    private static void ReadOperation(ReadOnlySpan<byte> data, ref KernelRecord record)
    {
        record.Irp = U64(data, 0);
        record.FileObject = U64(data, 8);
        record.FileKey = U64(data, 16);
    }

    private static bool TryReadProcessStart(ReadOnlySpan<byte> data, ref KernelRecord record)
    {
        // The label is a SID: a revision, a count, six bytes of authority and four per sub-authority.
        int imageAt = 48 + 8 + (4 * data[49]);

        if (data.Length < imageAt)
        {
            return false;
        }

        record.ProcessId = BinaryPrimitives.ReadInt32LittleEndian(data);
        record.SequenceNumber = BinaryPrimitives.ReadInt64LittleEndian(data[4..]);
        record.ParentProcessId = BinaryPrimitives.ReadInt32LittleEndian(data[20..]);
        record.ParentSequenceNumber = BinaryPrimitives.ReadInt64LittleEndian(data[24..]);
        record.Name = Text(data, imageAt);
        return true;
    }

    private static ulong U64(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt64LittleEndian(data[at..]);

    /// <summary>A string of the event, up to its terminating zero or the end of the data.</summary>
    private static ReadOnlySpan<char> Text(ReadOnlySpan<byte> data, int at)
    {
        if (at >= data.Length)
        {
            return [];
        }

        ReadOnlySpan<char> text = MemoryMarshal.Cast<byte, char>(data[at..]);
        int end = text.IndexOf('\0');
        return end >= 0 ? text[..end] : text;
    }
}
