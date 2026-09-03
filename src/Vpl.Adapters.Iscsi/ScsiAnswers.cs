using System.Text;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Turns the core's device record into the bytes a SCSI initiator reads back.
/// </summary>
/// <remarks>
/// PURE ON PURPOSE, and the purity is forced by two independent constraints that
/// happen to draw the same line.
///
/// The first is the architecture: identity lives in ONE record in the core and the
/// adapter DERIVES the protocol answer from it, never the other way round and never
/// in parallel. This type is that derivation and nothing else.
///
/// The second is where the tests run. Creating a device is not allowed on the
/// owner's machine, so anything that needs a live target can only be exercised on
/// the measurement machine by hand. Everything in this file needs no socket, no
/// service and no disk, which is why it can be held by unit tests and by mutations
/// instead of by a run somebody remembers to do.
///
/// EVERY LAYOUT HERE WAS MEASURED AGAINST A REAL WINDOWS INITIATOR, not read off a
/// specification and hoped for. Where a byte matters, the comment says what happens
/// when it is wrong, because "wrong" here means a device that looks correct.
/// </remarks>
public static class ScsiAnswers
{
    /// <summary>SCSI opcode for INQUIRY.</summary>
    public const byte InquiryOpcode = 0x12;

    /// <summary>SCSI opcode for READ CAPACITY(10).</summary>
    public const byte ReadCapacity10Opcode = 0x25;

    /// <summary>SCSI opcode for SERVICE ACTION IN(16), which carries READ CAPACITY(16).</summary>
    public const byte ServiceActionIn16Opcode = 0x9E;

    /// <summary>Service action selecting READ CAPACITY(16) inside SERVICE ACTION IN(16).</summary>
    public const byte ReadCapacity16ServiceAction = 0x10;

    /// <summary>SCSI opcode for WRITE(6).</summary>
    public const byte Write6Opcode = 0x0A;

    /// <summary>SCSI opcode for WRITE(10).</summary>
    public const byte Write10Opcode = 0x2A;

    /// <summary>SCSI opcode for WRITE(12).</summary>
    public const byte Write12Opcode = 0xAA;

    /// <summary>SCSI opcode for WRITE(16).</summary>
    public const byte Write16Opcode = 0x8A;

    /// <summary>Whether an opcode is one that puts bytes on the medium.</summary>
    /// <remarks>
    /// 🔴 ALL FOUR WIDTHS, and listing only the common one would be a fault that
    /// works most of the time. Windows issues WRITE(10) for ordinary volumes and
    /// WRITE(16) once addressing needs 64 bits, so a write-error recognising one of
    /// them would refuse writes on small devices and let them through on large ones -
    /// a difference nobody would connect back to this line.
    ///
    /// ⚠️ WRITE SAME, WRITE AND VERIFY and UNMAP are deliberately NOT here. They put
    /// bytes on the medium too, so a complete write-error would have to name them -
    /// and that completeness has to be MEASURED against a real initiator rather than
    /// assumed from a specification. Named as a gap instead of quietly pretended.
    ///
    /// This is on the HOT PATH (architecture 15b): it runs once per operation, so it
    /// stays a switch over a byte with no allocation and no lookup.
    /// </remarks>
    public static bool IsWrite(byte opcode) =>
        opcode is Write6Opcode or Write10Opcode or Write12Opcode or Write16Opcode;

    /// <summary>VPD page listing the pages this device supports.</summary>
    public const byte SupportedPagesPage = 0x00;

    /// <summary>VPD page carrying the unit serial number.</summary>
    public const byte UnitSerialNumberPage = 0x80;

    /// <summary>Peripheral device type: direct access block device.</summary>
    private const byte DirectAccessBlockDevice = 0x00;

    /// <summary>
    /// The list of VPD pages this device advertises.
    /// </summary>
    /// <remarks>
    /// 🔴 ADVERTISING 0x80 HERE IS NOT OPTIONAL AND IT WAS MEASURED. Windows asks for
    /// the standard inquiry, then for this page, and it asks for the serial number
    /// page ONLY IF THIS LIST NAMES IT. Drop 0x80 from here and the serial never
    /// leaves the device - the identity the whole guard stands on simply never
    /// arrives, and nothing anywhere reports an error. The device works. It just has
    /// no identity.
    ///
    /// Layout: peripheral device type, page code, two byte page length, then one byte
    /// per supported page in ascending order.
    /// </remarks>
    public static byte[] SupportedVpdPages() =>
    [
        DirectAccessBlockDevice,
        SupportedPagesPage,
        0x00,
        0x02,
        SupportedPagesPage,
        UnitSerialNumberPage,
    ];

    /// <summary>
    /// The unit serial number page, which is where device identity actually travels.
    /// </summary>
    /// <remarks>
    /// Measured to arrive intact through three independent Windows APIs, and measured
    /// to be re-read on every query rather than cached against the device - which is
    /// what makes a per run serial usable as identity at all.
    ///
    /// ASCII rather than UTF-8, because the field is defined as ASCII and a byte above
    /// 0x7F would be delivered as something else without any error being raised.
    /// </remarks>
    /// <summary>Most characters a unit serial number page can describe.</summary>
    /// <remarks>The page carries its length in a single byte, so this is that byte.</remarks>
    private const int MostCharactersInASerial = 255;

    /// <summary>Highest code point the page's declared encoding can carry.</summary>
    private const char MostAsciiCharacter = (char)0x7F;

    public static byte[] UnitSerialNumber(string serial)
    {
        ArgumentNullException.ThrowIfNull(serial);

        // 🔴 THE INVARIANTS ARE CHECKED HERE RATHER THAN ASSUMED OF THE CALLER. This
        // class is public and described as the pure, testable half of the adapter, so it
        // has to keep its own promises. Today the serial is sixteen characters generated
        // by the tool, which makes both of these defence in depth - and defence in depth
        // is what a page whose length byte disagrees with its contents needs, because the
        // device would keep working and simply report a different identity.
        if (serial.Length > MostCharactersInASerial)
        {
            throw new ArgumentOutOfRangeException(
                nameof(serial),
                serial.Length,
                $"A unit serial number page carries its length in ONE byte, so it cannot "
                + $"describe more than {MostCharactersInASerial} characters.");
        }

        foreach (char character in serial)
        {
            // Encoding.ASCII replaces anything above 0x7F with a question mark and says
            // nothing, so a serial containing one would be reported back as a different
            // serial - and identity is the whole basis of the rule 17 guard.
            if (character > MostAsciiCharacter)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(serial),
                    serial,
                    "The unit serial number page is defined as ASCII, and this carries a "
                    + "character outside it. Encoding would silently replace it.");
            }
        }

        byte[] ascii = Encoding.ASCII.GetBytes(serial);
        var page = new byte[4 + ascii.Length];

        page[0] = DirectAccessBlockDevice;
        page[1] = UnitSerialNumberPage;
        page[2] = 0x00;
        page[3] = (byte)ascii.Length;
        ascii.CopyTo(page, 4);

        return page;
    }

    /// <summary>
    /// READ CAPACITY(10): eight bytes, big endian, last block then block length.
    /// </summary>
    /// <remarks>
    /// There is NO room in this answer for a physical sector size, which is why a 512e
    /// device has to answer the sixteen byte form as well. A device that only answered
    /// this one would be indistinguishable from a plain 512 byte device.
    ///
    /// The last block number saturates at 0xFFFFFFFF rather than wrapping. Wrapping
    /// would report a huge device as a tiny one, and the initiator would believe it.
    /// </remarks>
    public static byte[] ReadCapacity10(long reportedSectors, int logicalBytes)
    {
        long lastBlock = reportedSectors - 1;
        if (lastBlock < 0)
        {
            lastBlock = 0;
        }

        if (lastBlock > uint.MaxValue)
        {
            lastBlock = uint.MaxValue;
        }

        var answer = new byte[8];
        WriteBigEndian32(answer, 0, (uint)lastBlock);
        WriteBigEndian32(answer, 4, (uint)logicalBytes);
        return answer;
    }

    /// <summary>
    /// READ CAPACITY(16): thirty two bytes, and the one field that separates 512 from
    /// 512e sits in a single nibble of it.
    /// </summary>
    /// <remarks>
    /// 🔴 Byte 13, low nibble, is the exponent of logical blocks per physical block.
    /// Zero means one logical block per physical one. Three means eight, which is 512
    /// byte logical sectors over a 4096 byte physical medium. The ENTIRE difference
    /// between a 512 device and a 512e device is this nibble - measured, and Windows
    /// asks for it once per session, so getting it wrong is not something a later
    /// answer can correct.
    /// </remarks>
    public static byte[] ReadCapacity16(long reportedSectors, int logicalBytes, int exponent)
    {
        long lastBlock = reportedSectors - 1;
        if (lastBlock < 0)
        {
            lastBlock = 0;
        }

        var answer = new byte[32];
        WriteBigEndian64(answer, 0, (ulong)lastBlock);
        WriteBigEndian32(answer, 8, (uint)logicalBytes);
        answer[13] = (byte)(exponent & 0x0F);
        return answer;
    }

    /// <summary>
    /// How many logical blocks fit in one physical block, as a power of two.
    /// </summary>
    /// <remarks>
    /// Derived rather than tabulated, so that the closed vocabulary stays the only
    /// place the three sector kinds are defined. A second table would drift.
    /// </remarks>
    public static int LogicalBlocksPerPhysicalExponent(SectorSizeKind kind)
    {
        int logical = kind.LogicalBytes();
        int physical = kind.PhysicalBytes();

        int exponent = 0;
        while (logical << exponent < physical)
        {
            exponent++;
        }

        return exponent;
    }

    /// <summary>How many sectors the device REPORTS, which is not always how many it has.</summary>
    /// <remarks>
    /// Measured and worth stating where somebody will read it: a device reporting more
    /// capacity than it holds loses data in complete silence. The application wrote
    /// 90 MB to a 64 MB device, was told every write succeeded, and flushed without an
    /// error. That is the fault behaving correctly, and it is only correct because the
    /// two numbers come from two different fields of this record.
    /// </remarks>
    public static long ReportedSectors(long reportedSizeBytes, int logicalBytes) =>
        reportedSizeBytes / logicalBytes;

    private static void WriteBigEndian32(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static void WriteBigEndian64(byte[] buffer, int offset, ulong value)
    {
        for (int index = 0; index < 8; index++)
        {
            buffer[offset + index] = (byte)(value >> (56 - (8 * index)));
        }
    }
}
