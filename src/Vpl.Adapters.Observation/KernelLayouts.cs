using System.Buffers.Binary;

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

    /// <summary>A process started (operation 1 of the process class).</summary>
    ProcessStart,

    /// <summary>A process ended (operation 2 of the process class).</summary>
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
/// <param name="Id">The event's id, or its operation code when it is of the process class, whose events have no ids.</param>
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

/// <summary>The layout of every kernel event the monitor reads, as measured on Windows 11.</summary>
/// <remarks>
/// 🔴 THE LAYOUTS ARE MEASUREMENTS, AND EACH IS CHECKED AGAINST THE SYSTEM BEFORE IT IS TRUSTED. The
/// names and input types below are the system's own description of each event, read on the test
/// machine by probe A2 (2026-11-03, the "#POLA" lines), where decoding by this table and by TDH
/// agreed on 585 thousand events. The session asks TDH once per kind of event and run whether the
/// description still matches, and a kind that does not match - or arrives in another version - is
/// not decoded at all and makes the view incomplete (unknownEventLayout). A guessed layout reads as
/// plausible numbers, which is worse than none.
///
/// Rename (19) and RenamePath (27) were not seen in A2, which renamed nothing. Probe zmiany-nazw read them
/// on 2026-12-23, together with refused renames and deletions and a deletion taken back.
///
/// The process events were measured on 2026-12-23 (probe zdarzenia-procesow): the start and the end of
/// twenty processes matched their real parent and exit code, a program with a long name, a 32-bit one
/// and a grandchild through a parent that had ended included.
/// </remarks>
internal static class KernelLayouts
{
    private const ushort Unicode = 1;
    private const ushort Ansi = 2;
    private const ushort Int32 = 7;
    private const ushort UInt32 = 8;
    private const ushort UInt64 = 10;
    private const ushort Pointer = 16;
    private const ushort OwnerSid = 310;

    /// <summary>The header flag of an event that names its kind by a class and an operation code instead of an id.</summary>
    private const ushort ClassicHeader = 0x100;

    // The fields several events share, each written down once.
    private static readonly KernelField Irp = new("Irp", Pointer);
    private static readonly KernelField FileObject = new("FileObject", Pointer);
    private static readonly KernelField FileKey = new("FileKey", Pointer);
    private static readonly KernelField IssuingThread = new("IssuingThreadId", UInt32);
    private static readonly KernelField ExtraInformation = new("ExtraInformation", Pointer);
    private static readonly KernelField InfoClass = new("InfoClass", UInt32);
    private static readonly KernelField FileName = new("FileName", Unicode);

    private static readonly KernelField[] NameFields = [FileKey, FileName];

    private static readonly KernelField[] CreateFields =
    [
        Irp, FileObject, IssuingThread, new("CreateOptions", UInt32),
        new("CreateAttributes", UInt32), new("ShareAccess", UInt32), FileName,
    ];

    private static readonly KernelField[] HandleFields =
        [Irp, FileObject, FileKey, IssuingThread];

    private static readonly KernelField[] ReadWriteFields =
    [
        new("ByteOffset", UInt64), Irp, FileObject, FileKey, IssuingThread,
        new("IOSize", UInt32), new("IOFlags", UInt32), new("ExtraFlags", UInt32),
    ];

    private static readonly KernelField[] InformationFields =
    [
        Irp, FileObject, FileKey, ExtraInformation,
        IssuingThread, InfoClass,
    ];

    private static readonly KernelField[] PathFields = [.. InformationFields, new("FilePath", Unicode)];

    private static readonly KernelField[] DirectoryFields =
    [
        Irp, FileObject, FileKey, IssuingThread,
        new("Length", UInt32), InfoClass, new("FileIndex", UInt32), FileName,
    ];

    private static readonly KernelField[] OperationEndFields =
        [Irp, ExtraInformation, new("Status", UInt32)];

    private static readonly KernelField[] ProcessFields =
    [
        new("UniqueProcessKey", Pointer), new("ProcessId", UInt32), new("ParentId", UInt32), new("SessionId", UInt32),
        new("ExitStatus", Int32), new("DirectoryTableBase", Pointer), new("Flags", UInt32), new("UserSID", OwnerSid),
        new("ImageFileName", Ansi), new("CommandLine", Unicode),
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
        new(1, 4, KernelEventKind.ProcessStart, KernelEventShape.ProcessStart, ProcessFields, true),
        new(2, 4, KernelEventKind.ProcessEnd, KernelEventShape.ProcessEnd, ProcessFields, true),
    }.ToDictionary(layout => layout.Id);

    /// <summary>The layout the decoder reads for this event, or null when the monitor has no use for it.</summary>
    /// <remarks>
    /// Kernel-File 30 (CreateNewFile) is left out on purpose: it shares the Irp of the create before
    /// it and arrives after that create's end with none of its own (M1), so reading it would only
    /// turn the next use of the Irp into a false orphan.
    /// </remarks>
    public static KernelLayout? Find(Guid provider, ushort id)
    {
        if (provider == KernelEvents.KernelFile)
        {
            return FileLayouts.GetValueOrDefault(id);
        }

        return provider == KernelEvents.ProcessClass ? ProcessLayouts.GetValueOrDefault(id) : null;
    }

    /// <summary>One event of each source with nothing behind its header, enough to ask the system how it describes them.</summary>
    public static IEnumerable<(byte[] Blank, KernelLayout Layout)> OneOfEachSource()
    {
        KernelLayout open = FileLayouts[12];
        KernelLayout start = ProcessLayouts[1];
        byte[] file = BlankHeader(KernelEvents.KernelFile, open.Version, KernelEvents.SixtyFourBitHeader);
        byte[] process = BlankHeader(KernelEvents.ProcessClass, start.Version, KernelEvents.SixtyFourBitHeader | ClassicHeader);

        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(40), open.Id);
        process[45] = (byte)start.Id;
        return [(file, open), (process, start)];
    }

    private static byte[] BlankHeader(Guid provider, byte version, ushort flags)
    {
        byte[] header = new byte[KernelEvents.HeaderLength];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), flags);
        _ = provider.TryWriteBytes(header.AsSpan(24));
        header[42] = version;
        return header;
    }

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
}
