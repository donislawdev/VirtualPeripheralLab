using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Observation;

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

    /// <summary>For an operation's end, the bytes it moved. For a change to a file's information, the value it sets. Zero elsewhere.</summary>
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

    public int ParentProcessId;
    public int ExitCode;
}

/// <summary>
/// Where the kernel events the monitor reads come from, and the decoding of their data by the layouts
/// of <see cref="KernelLayouts"/>.
/// </summary>
/// <remarks>
/// Decoding reads copied bytes, so it needs no pointer and a test feeds it arrays of its own.
/// Pointers are eight bytes: the product runs on 64-bit Windows only, and an event with a 32-bit
/// header is refused like any other unknown layout.
/// </remarks>
internal static class KernelEvents
{
    /// <summary>Microsoft-Windows-Kernel-File.</summary>
    public static readonly Guid KernelFile = new("EDD08927-9CC4-4E65-B970-C2560FB5C289");

    /// <summary>The System Process Provider, which a session asks for to hear processes start and end.</summary>
    /// <remarks>
    /// 🔴 NOT Microsoft-Windows-Kernel-Process, WHICH CAN LOSE EVERY START AND END ON A MACHINE. Measured
    /// 2026-12-23 on Windows 11 build 26300.10253: no session got one of them, logman's own included, and
    /// each counted them as lost, so every verdict that reads the monitor was blocked. This provider lost
    /// none beside 1.2 million file events in the same session. Documented from build 20348 on, for
    /// sessions in the system logger mode (https://learn.microsoft.com/windows/win32/etw/system-providers).
    /// </remarks>
    public static readonly Guid SystemProcess = new("151F55DC-467D-471F-83B5-5F889D46FF66");

    /// <summary>The class its events of processes arrive under, Process_V4_TypeGroup1 in the system's own description.</summary>
    public static readonly Guid ProcessClass = new("3D6FA8D0-FE05-11D0-9DDA-00C04FD7BA7C");

    /// <summary>Names, creation and closing, reads and writes, information, deletion and paths - the set M1 and A2 measured.</summary>
    public const ulong KernelFileKeywords = 0x1FF0;

    /// <summary>SYSTEM_PROCESS_KW_GENERAL: process starts and ends.</summary>
    public const ulong SystemProcessKeywords = 0x1;

    /// <summary>Informational, the level every event above is raised at.</summary>
    public const byte Level = 4;

    /// <summary>The length of an event header on 64-bit Windows, which the session copies in front of the data.</summary>
    public const int HeaderLength = 80;

    /// <summary>Where the owner of a process lies in its events. The program's name follows it.</summary>
    private const int OwnerAt = 36;

    /// <summary>The header flag that says the event came from a 64-bit context.</summary>
    internal const ushort SixtyFourBitHeader = 0x40;

    /// <summary>Reads a copied event - the header first, its data after it.</summary>
    /// <returns>The event's layout, or null when it is not one the monitor reads.</returns>
    public static KernelLayout? LayoutOf(ReadOnlySpan<byte> copied, out Guid provider, out ushort id, out byte version, out bool sixtyFourBit)
    {
        provider = new Guid(copied.Slice(24, 16));
        id = provider == ProcessClass ? copied[45] : BinaryPrimitives.ReadUInt16LittleEndian(copied[40..]);
        version = copied[42];
        sixtyFourBit = (BinaryPrimitives.ReadUInt16LittleEndian(copied[4..]) & SixtyFourBitHeader) != 0;
        return KernelLayouts.Find(provider, id);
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
                ReadOperation(data, ref record);
                return true;

            case KernelEventShape.Information:
                ReadOperation(data, ref record);
                record.ExtraInformation = U64(data, 24);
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
                record.ProcessId = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
                record.ExitCode = BinaryPrimitives.ReadInt32LittleEndian(data[20..]);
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
        KernelEventShape.ProcessStart => OwnerAt + 4,
        KernelEventShape.ProcessEnd => OwnerAt,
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
        int nameAt = OwnerAt + 4;

        // Four zero bytes when the process has no owner. Otherwise two pointers and a SID: a revision,
        // a count, six bytes of authority and four per sub-authority.
        if (BinaryPrimitives.ReadInt32LittleEndian(data[OwnerAt..]) != 0)
        {
            int sidAt = OwnerAt + 16;
            nameAt = data.Length > sidAt + 1 ? sidAt + 8 + (4 * data[sidAt + 1]) : int.MaxValue;
        }

        if (data.Length < nameAt)
        {
            return false;
        }

        ReadOnlySpan<byte> name = data[nameAt..];
        int end = name.IndexOf((byte)0);
        name = end >= 0 ? name[..end] : name;

        record.ProcessId = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        record.ParentProcessId = BinaryPrimitives.ReadInt32LittleEndian(data[12..]);
        record.Name = WholeName(name, Text(data, nameAt + name.Length + 1));
        return true;
    }

    /// <summary>The program's name with every character it has.</summary>
    /// <remarks>
    /// The system writes one byte per character of the name, the low one, so a name in Polish or Japanese
    /// arrives as other characters (measured 2026-12-23). The command line right after it has the name
    /// whole, so it is looked for there, and nothing else of the command line is ever kept (threat model
    /// 8.4). A name that is not there is given as it came, with a question mark for every byte that is
    /// certainly not the character it stands for.
    /// </remarks>
    private static ReadOnlySpan<char> WholeName(ReadOnlySpan<byte> name, ReadOnlySpan<char> commandLine)
    {
        for (int at = 0; at + name.Length <= commandLine.Length; at++)
        {
            ReadOnlySpan<char> candidate = commandLine.Slice(at, name.Length);

            if (WrittenAs(candidate, name))
            {
                return candidate;
            }
        }

        var shown = new char[name.Length];

        for (int index = 0; index < shown.Length; index++)
        {
            shown[index] = name[index] is >= 0x20 and < 0x7F ? (char)name[index] : '?';
        }

        return shown;
    }

    /// <summary>Whether this text, cut to the low byte of each character, is the name the system wrote.</summary>
    private static bool WrittenAs(ReadOnlySpan<char> text, ReadOnlySpan<byte> name)
    {
        for (int index = 0; index < name.Length; index++)
        {
            if ((byte)text[index] != name[index])
            {
                return false;
            }
        }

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
