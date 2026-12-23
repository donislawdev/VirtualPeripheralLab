using System.Buffers.Binary;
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

    /// <summary>The first sector a write names, or -1 when the command is not a write or is too short to name one.</summary>
    /// <remarks>
    /// The sixteen byte form carries a whole unsigned 64 bit address. One above what a signed number holds comes
    /// back negative too, and no device has such a sector.
    /// </remarks>
    public static long WriteAddress(byte[] commandBytes)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        return commandBytes switch
        {
            [Write6Opcode, byte high, byte middle, byte low, ..] => ((high & 0x1F) << 16) | (middle << 8) | low,
            [Write10Opcode or Write12Opcode, _, _, _, _, _, ..] => BinaryPrimitives.ReadUInt32BigEndian(commandBytes.AsSpan(2)),
            [Write16Opcode, _, _, _, _, _, _, _, _, _, ..] => BinaryPrimitives.ReadInt64BigEndian(commandBytes.AsSpan(2)),
            _ => -1,
        };
    }

    /// <summary>SCSI opcode for READ(6).</summary>
    public const byte Read6Opcode = 0x08;

    /// <summary>SCSI opcode for READ(10).</summary>
    public const byte Read10Opcode = 0x28;

    /// <summary>SCSI opcode for READ(12).</summary>
    public const byte Read12Opcode = 0xA8;

    /// <summary>SCSI opcode for READ(16).</summary>
    public const byte Read16Opcode = 0x88;

    /// <summary>SCSI opcode for SYNCHRONIZE CACHE(10).</summary>
    public const byte SynchronizeCache10Opcode = 0x35;

    /// <summary>SCSI opcode for SYNCHRONIZE CACHE(16).</summary>
    public const byte SynchronizeCache16Opcode = 0x91;

    /// <summary>Whether an opcode moves data to or from the medium.</summary>
    /// <remarks>
    /// 🔴 THE SET latency ACTS ON, AND ITS BOUNDARY IS MEASURED RATHER THAN TIDY.
    /// Delaying every command instead of these was tried on the test machine
    /// 2026-09-07: one login spent FORTY FOUR of its forty nine delayed operations on
    /// commands that are not here. Those are the tool's own attach path - identity,
    /// capacity, mode pages - and a fault describing a slow MEDIUM has no business
    /// making them slow. At the top of the allowed delay that arm would have cost about
    /// fifteen minutes of logging in before an application saw anything.
    ///
    /// ⚠️ SYNCHRONIZE CACHE IS IN, and it is the one that could be argued either way. It
    /// moves no bytes, but it is what an application waits on when it asks for its data
    /// to be safe - the moment a slow medium is most visible to somebody who wrote their
    /// flush correctly. Leaving it out would make this fault invisible to exactly the
    /// applications that behave best.
    ///
    /// ⚠️ THE SAME GAP AS IsWrite ABOVE: WRITE SAME, WRITE AND VERIFY and UNMAP are not
    /// here, for the same reason - completeness against a real initiator has to be
    /// measured, and it has not been.
    ///
    /// This is on the HOT PATH (architecture 15b): a switch over a byte, no allocation.
    /// </remarks>
    public static bool IsDataOperation(byte opcode) =>
        IsWrite(opcode)
        || opcode is Read6Opcode or Read10Opcode or Read12Opcode or Read16Opcode
        || opcode is SynchronizeCache10Opcode or SynchronizeCache16Opcode;

    /// <summary>SCSI opcode for MODE SENSE(6).</summary>
    public const byte ModeSense6Opcode = 0x1A;

    /// <summary>SCSI opcode for MODE SENSE(10).</summary>
    public const byte ModeSense10Opcode = 0x5A;

    /// <summary>Whether an opcode asks the device to describe its own mode.</summary>
    /// <remarks>
    /// ⚠️ ONLY THE SIX BYTE FORM WAS OBSERVED. Measured on 2026-09-06 by logging every
    /// opcode a Windows initiator sent across a full attach, format and write: 0x1A
    /// arrived three times, 0x5A never. The ten byte form is here because the command
    /// exists and another initiator may use it, and saying so is cheaper than a device
    /// that answers one form honestly and the other not at all. ⚠️ The library underneath
    /// refuses the ten byte form outright - measured 2026-10-28 - so today it never comes
    /// back Good and nothing gets patched for it.
    ///
    /// On the hot path in the same sense IsWrite is - it is asked once per operation
    /// while a fault is armed - so it stays a comparison over a byte.
    /// </remarks>
    public static bool IsModeSense(byte opcode) =>
        opcode is ModeSense6Opcode or ModeSense10Opcode;

    /// <summary>
    /// Where the write protect flag sits in a mode parameter header, by command width.
    /// </summary>
    /// <remarks>
    /// The device specific parameter byte, whose top bit is WP for a direct access
    /// block device. MODE SENSE(6) puts it third in a four byte header, after the mode
    /// data length and the medium type. MODE SENSE(10) has a two byte length, so
    /// everything shifts by one and the same byte is fourth in an eight byte header.
    /// </remarks>
    private const int WriteProtectByteInShortHeader = 2;

    private const int WriteProtectByteInLongHeader = 3;

    /// <summary>Top bit of the device specific parameter: the medium is write protected.</summary>
    private const byte WriteProtectBit = 0x80;

    /// <summary>
    /// Sets the write protect flag in a mode parameter header the device is returning.
    /// </summary>
    /// <remarks>
    /// 🔴 ONE BIT IS SET IN SOMEBODY ELSE'S ANSWER RATHER THAN A HEADER BEING BUILT
    /// HERE. The inner target composed a reply carrying the block descriptor and
    /// whichever mode pages the initiator asked for, and rebuilding that in order to
    /// change a flag would mean copying its work so as to edit it - with the answer
    /// drifting out of step the first time the library changed what it returns.
    ///
    /// ⚠️ A SHORT ANSWER IS LEFT ALONE RATHER THAN GROWN. A response too small to hold
    /// the header is one the device did not really answer, and padding it here would
    /// invent bytes an initiator would then read as a mode header. Measured answers
    /// were 24, 32 and 44 bytes, so this is the unreachable branch that stops a
    /// malformed reply from becoming a crash on a library thread.
    ///
    /// Takes the response by reference and returns nothing: the caller hands over the
    /// array it is about to send, and a copy returned here would be a second answer
    /// somebody could forget to use.
    /// </remarks>
    /// <param name="response">The mode parameter data the device is about to return.</param>
    /// <param name="opcode">Which MODE SENSE was asked, since the header widths differ.</param>
    public static void MarkWriteProtected(byte[]? response, byte opcode)
    {
        int flagByte = opcode == ModeSense10Opcode
            ? WriteProtectByteInLongHeader
            : WriteProtectByteInShortHeader;

        if (response is null || response.Length <= flagByte)
        {
            return;
        }

        response[flagByte] |= WriteProtectBit;
    }

    /// <summary>Whether this command asks the device to commit its write cache.</summary>
    /// <remarks>
    /// Both forms, though only the ten byte one was ever observed - measured 2026-09-22,
    /// every flush Windows sent was 0x35. The sixteen byte form is recognised because it
    /// exists and an initiator may use it, and a flush request the device failed to see
    /// would be a flush it reported as never asked for.
    /// </remarks>
    public static bool IsSynchronizeCache(byte opcode) =>
        opcode is SynchronizeCache10Opcode or SynchronizeCache16Opcode;

    /// <summary>Bit 3 of the second command byte: write through, bypassing any cache.</summary>
    private const byte ForceUnitAccessBit = 0x08;

    /// <summary>
    /// Whether a write command carries the force unit access bit.
    /// </summary>
    /// <remarks>
    /// ⚠️ NEVER OBSERVED ON THIS DEVICE - zero of 134 writes in the measurement runs of
    /// 2026-09-22, with the cache advertised - and honoured anyway, because an initiator
    /// that sets it is asking for durability in the one way the protocol offers per
    /// write, and a device that cached such a write would be lying about exactly the
    /// thing the bit exists to guarantee. WRITE(6) has no such bit and answers false.
    /// </remarks>
    public static bool IsForcedUnitAccess(byte[] commandBytes)
    {
        ArgumentNullException.ThrowIfNull(commandBytes);

        if (commandBytes.Length < 2)
        {
            return false;
        }

        return commandBytes[0] is Write10Opcode or Write12Opcode or Write16Opcode
            && (commandBytes[1] & ForceUnitAccessBit) != 0;
    }

    /// <summary>Mode page code of the caching parameters page.</summary>
    private const byte CachingPageCode = 0x08;

    /// <summary>Byte 2 of the caching page, bit 2: the device has a write cache.</summary>
    private const byte WriteCacheEnableBit = 0x04;

    /// <summary>Mask that strips the page code from its first byte's PS and SPF bits.</summary>
    private const byte PageCodeMask = 0x3F;

    /// <summary>Header length of a MODE SENSE(6) answer.</summary>
    private const int ShortHeaderLength = 4;

    /// <summary>Header length of a MODE SENSE(10) answer.</summary>
    private const int LongHeaderLength = 8;

    /// <summary>
    /// Sets the write cache enable bit in the caching page of a mode sense answer.
    /// </summary>
    /// <remarks>
    /// 🔴 ONE BIT IN SOMEBODY ELSE'S ANSWER, for the reason MarkWriteProtected gives -
    /// and this bit decides whether the fault that withholds durability can be reached
    /// at all. Measured 2026-09-22: with the library's page as it comes (bit clear)
    /// Windows sent SYNCHRONIZE CACHE zero times in 2412 commands, an application's
    /// Flush(true) included. With the bit set, exactly one per Flush, and no attempt to
    /// switch the cache off. A device that has a volatile write cache and says so is
    /// telling the truth - the fault is in what happens to the cache, not in the bit.
    ///
    /// The page is found by walking the answer rather than by a fixed offset. Windows
    /// asks for page 0x08 on its own and for 0x3F (every page) far more often, and in
    /// the second answer the caching page sits wherever the library put it. The walk
    /// stops at the first page whose length would run past the answer, so a truncated
    /// reply - the allocation length cuts these, measured - is left alone rather than
    /// indexed past its end on a library thread.
    /// </remarks>
    /// <returns><c>true</c> when the caching page was found and the bit set.</returns>
    public static bool MarkWriteCacheEnabled(byte[]? response, byte opcode)
    {
        if (response is null)
        {
            return false;
        }

        int position;

        if (opcode == ModeSense10Opcode)
        {
            if (response.Length < LongHeaderLength)
            {
                return false;
            }

            position = LongHeaderLength + ((response[6] << 8) | response[7]);
        }
        else
        {
            if (response.Length < ShortHeaderLength)
            {
                return false;
            }

            position = ShortHeaderLength + response[3];
        }

        while (position + 2 <= response.Length)
        {
            int pageCode = response[position] & PageCodeMask;
            int pageLength = response[position + 1];

            if (pageCode == CachingPageCode)
            {
                if (position + 2 >= response.Length)
                {
                    return false;
                }

                response[position + 2] |= WriteCacheEnableBit;
                return true;
            }

            position += 2 + pageLength;
        }

        return false;
    }

    /// <summary>SCSI opcode for REPORT LUNS.</summary>
    public const byte ReportLunsOpcode = 0xA0;

    /// <summary>REPORT LUNS for a target that has no unit any more: a list of length zero.</summary>
    /// <remarks>Four bytes of list length and four reserved, all zero (SPC).</remarks>
    public static byte[] NoUnits() => new byte[8];

    /// <summary>INQUIRY for a unit that is not there.</summary>
    /// <remarks>
    /// Peripheral qualifier 3 with device type 1Fh is the standard's own way of saying "no such unit",
    /// and it is an ANSWER, so the command succeeds. Byte 4 is the number of bytes after itself.
    /// Measured 2026-12-22: Windows removes the disk on this answer, whoever holds it (ADR-68).
    /// </remarks>
    public static byte[] InquiryForAnAbsentUnit()
    {
        var response = new byte[36];
        response[0] = 0x7F;
        response[4] = 31;
        return response;
    }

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
