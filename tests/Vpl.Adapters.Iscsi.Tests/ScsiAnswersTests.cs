using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Holds the bytes a Windows initiator reads back from a device we create.
/// </summary>
/// <remarks>
/// Every fact asserted here was measured against a real initiator on the test
/// machine, and every one of them fails SILENTLY when it is wrong. That is the
/// reason this file exists rather than a comment: a device with the wrong bytes
/// still attaches, still gets a drive letter and still answers reads. It is simply
/// not the device the scenario asked for, and nothing reports that.
///
/// WHAT THESE TESTS DO NOT CHECK, said here rather than discovered later:
///
///   - that Windows actually behaves as measured. These assert what WE emit. The
///     other half of every claim was measured by hand on the test machine and lives
///     in the development changelog, because it cannot be re-measured from here.
///   - anything about the live path. Sockets, the initiator, identity resolution
///     and cleanup need a device, and creating one is not allowed on the machine
///     these tests run on.
/// </remarks>
public sealed class ScsiAnswersTests
{
    /// <summary>
    /// The single most consequential byte in the adapter.
    /// </summary>
    /// <remarks>
    /// Measured: Windows asks for the serial number page ONLY IF this list names it.
    /// Without it the serial never leaves the device, so the identity the whole rule
    /// 17 guard stands on never arrives - and no error is raised anywhere, because
    /// nothing went wrong. The device just has no identity.
    /// </remarks>
    [Fact]
    public void SupportedVpdPages_AdvertisesTheSerialNumberPage()
    {
        byte[] pages = ScsiAnswers.SupportedVpdPages();

        Assert.Contains(ScsiAnswers.UnitSerialNumberPage, pages[4..]);
    }

    [Fact]
    public void SupportedVpdPages_DeclaresTheLengthItActuallyCarries()
    {
        byte[] pages = ScsiAnswers.SupportedVpdPages();

        // Two byte length, big endian, counting only the bytes after the header. A
        // declared length longer than the payload makes an initiator read rubbish.
        int declared = (pages[2] << 8) | pages[3];

        Assert.Equal(pages.Length - 4, declared);
    }

    [Fact]
    public void SupportedVpdPages_IsItselfTheSupportedPagesPage()
    {
        byte[] pages = ScsiAnswers.SupportedVpdPages();

        Assert.Equal(ScsiAnswers.SupportedPagesPage, pages[1]);
    }

    [Fact]
    public void UnitSerialNumber_CarriesTheSerialItWasGiven()
    {
        const string Serial = "VPL7A3C91E2D4B60";

        byte[] page = ScsiAnswers.UnitSerialNumber(Serial);

        string carried = System.Text.Encoding.ASCII.GetString(page[4..]);
        Assert.Equal(Serial, carried);
    }

    [Fact]
    public void UnitSerialNumber_IsMarkedAsTheSerialNumberPage()
    {
        byte[] page = ScsiAnswers.UnitSerialNumber("VPL1");

        // Wrong page code here and the initiator files the serial under a page nobody
        // reads. Measured as the page Windows asks for by number, not by position.
        Assert.Equal(ScsiAnswers.UnitSerialNumberPage, page[1]);
    }

    [Fact]
    public void UnitSerialNumber_DeclaresTheLengthItActuallyCarries()
    {
        const string Serial = "VPL7A3C91E2D4B60";

        byte[] page = ScsiAnswers.UnitSerialNumber(Serial);

        Assert.Equal(Serial.Length, page[3]);
        Assert.Equal(Serial.Length + 4, page.Length);
    }

    [Fact]
    public void ReadCapacity10_ReportsTheLastBlockAndNotTheCount()
    {
        // The classic off by one in this answer reports one sector too many, and the
        // extra sector is past the end of the device. Nothing complains until
        // something reads it.
        byte[] answer = ScsiAnswers.ReadCapacity10(reportedSectors: 131072, logicalBytes: 512);

        Assert.Equal(131071u, BigEndian32(answer, 0));
        Assert.Equal(512u, BigEndian32(answer, 4));
    }

    [Fact]
    public void ReadCapacity10_SaturatesRatherThanWrappingOnAHugeDevice()
    {
        // Wrapping would report a very large device as a very small one, and the
        // initiator would believe it. Saturating is the documented way to say "ask
        // the sixteen byte form instead".
        byte[] answer = ScsiAnswers.ReadCapacity10(
            reportedSectors: (long)uint.MaxValue + 100, logicalBytes: 512);

        Assert.Equal(uint.MaxValue, BigEndian32(answer, 0));
    }

    [Fact]
    public void ReadCapacity16_CarriesTheLastBlockAsSixtyFourBits()
    {
        byte[] answer = ScsiAnswers.ReadCapacity16(
            reportedSectors: (long)uint.MaxValue + 100, logicalBytes: 512, exponent: 0);

        // Not saturated here, which is the entire reason this form exists.
        Assert.Equal((ulong)uint.MaxValue + 99, BigEndian64(answer, 0));
    }

    /// <summary>
    /// The nibble that is the whole difference between 512 and 512e.
    /// </summary>
    /// <remarks>
    /// Measured: Windows asks for this once per session, so a wrong value cannot be
    /// corrected by a later answer. A device claiming 512 physical when it means 4096
    /// reports a plausible geometry and misaligns every write.
    /// </remarks>
    [Fact]
    public void ReadCapacity16_CarriesTheExponentInTheLowNibbleOfByteThirteen()
    {
        byte[] answer = ScsiAnswers.ReadCapacity16(
            reportedSectors: 131072, logicalBytes: 512, exponent: 3);

        Assert.Equal(3, answer[13] & 0x0F);
    }

    [Fact]
    public void ReadCapacity16_PutsTheBlockLengthWhereTheStandardSaysAndNotNextToTheLba()
    {
        byte[] answer = ScsiAnswers.ReadCapacity16(
            reportedSectors: 131072, logicalBytes: 4096, exponent: 0);

        Assert.Equal(4096u, BigEndian32(answer, 8));
    }

    [Theory]
    [InlineData(SectorSizeKind.Native512, 0)]
    [InlineData(SectorSizeKind.Emulated512, 3)]
    [InlineData(SectorSizeKind.Native4K, 0)]
    public void Exponent_FollowsTheClosedVocabulary(SectorSizeKind kind, int expected)
    {
        // 512e is eight logical blocks of 512 inside one physical block of 4096, which
        // is two to the third. The other two kinds have one logical block per physical
        // one, so their exponent is zero even though their sizes differ.
        Assert.Equal(expected, ScsiAnswers.LogicalBlocksPerPhysicalExponent(kind));
    }

    [Fact]
    public void ReportedSectors_FollowsTheDECLAREDCapacityAndNotTheRealOne()
    {
        // Measured, and the data loss is completely silent: an application wrote 90 MB
        // to a device holding 64 MB, was told every write succeeded and flushed
        // without an error. That only works because this number comes from the
        // reported capacity rather than the real one.
        var lying = new DeviceProperties
        {
            SizeBytes = 64L * 1024 * 1024,
            DeclaredSizeBytes = 128L * 1024 * 1024,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        };

        Assert.True(lying.ReportsFalseCapacity);

        long sectors = ScsiAnswers.ReportedSectors(
            lying.ReportedSizeBytes!.Value, SectorSizeKind.Native512.LogicalBytes());

        Assert.Equal(262144, sectors);
    }

    [Fact]
    public void ReportedSectors_OnAnHonestDeviceMatchesTheRealCapacity()
    {
        // The control for the test above. Without it, a derivation that always used
        // the real capacity would pass nothing and a derivation that always used the
        // declared one would pass everything.
        var honest = new DeviceProperties
        {
            SizeBytes = 64L * 1024 * 1024,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        };

        Assert.False(honest.ReportsFalseCapacity);

        long sectors = ScsiAnswers.ReportedSectors(
            honest.ReportedSizeBytes!.Value, SectorSizeKind.Native512.LogicalBytes());

        Assert.Equal(131072, sectors);
    }

    private static uint BigEndian32(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24)
        | ((uint)buffer[offset + 1] << 16)
        | ((uint)buffer[offset + 2] << 8)
        | buffer[offset + 3];

    private static ulong BigEndian64(byte[] buffer, int offset)
    {
        ulong value = 0;
        for (int index = 0; index < 8; index++)
        {
            value = (value << 8) | buffer[offset + index];
        }

        return value;
    }
    /// <summary>
    /// 🔴 A SERIAL TOO LONG TO DESCRIBE IS REFUSED RATHER THAN DESCRIBED WRONGLY.
    /// </summary>
    /// <remarks>
    /// The page carries its length in one byte, so a longer serial used to produce a
    /// page whose declared length disagreed with its contents. The device would keep
    /// working and report a different identity - and identity is what the rule 17 guard
    /// stands on.
    /// </remarks>
    [Fact]
    public void ASerialLongerThanOneByteCanDescribeIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ScsiAnswers.UnitSerialNumber(new string('A', 256)));
    }

    /// <summary>The boundary itself is accepted, so the refusal is not off by one.</summary>
    [Fact]
    public void ASerialOfExactlyTheLongestDescribableLengthIsAccepted()
    {
        byte[] page = ScsiAnswers.UnitSerialNumber(new string('A', 255));

        Assert.Equal(255, page[3]);
    }

    /// <summary>
    /// A character the page cannot carry is refused rather than quietly replaced.
    /// </summary>
    /// <remarks>
    /// The encoding turns anything above the ASCII range into a question mark and says
    /// nothing about it, so the device would answer with a serial nobody chose.
    /// Written as a code point rather than a literal character, for the reason this
    /// project has measured: an escape sequence can be normalised on the way in.
    /// </remarks>
    [Fact]
    public void ASerialCarryingSomethingTheEncodingCannotHoldIsRefused()
    {
        string outsideAscii = "VPL" + (char)0x0141;

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ScsiAnswers.UnitSerialNumber(outsideAscii));
    }

}

/// <summary>
/// Which opcodes put bytes on the medium, which is what write-error refuses.
/// </summary>
/// <remarks>
/// 🔴 THE INTERESTING ASSERTIONS ARE THE NEGATIVE ONES. A fault that also refused
/// INQUIRY or READ CAPACITY would not be write-error - it would be a device that
/// vanished, which the catalogue calls abrupt-disconnect and judges differently.
/// </remarks>
public sealed class WriteOpcodeTests
{
    [Theory]
    [InlineData(ScsiAnswers.Write6Opcode)]
    [InlineData(ScsiAnswers.Write10Opcode)]
    [InlineData(ScsiAnswers.Write12Opcode)]
    [InlineData(ScsiAnswers.Write16Opcode)]
    public void EveryWriteWidthIsRecognised(byte opcode)
    {
        // All four, because recognising only the common one would be a fault that works
        // most of the time: Windows issues WRITE(10) for ordinary volumes and WRITE(16)
        // once addressing needs 64 bits.
        Assert.True(ScsiAnswers.IsWrite(opcode));
    }

    [Theory]
    [InlineData(ScsiAnswers.InquiryOpcode)]
    [InlineData(ScsiAnswers.ReadCapacity10Opcode)]
    [InlineData(ScsiAnswers.ServiceActionIn16Opcode)]
    public void TheCommandsThatCarryIdentityAreNotWrites(byte opcode)
    {
        // These must keep answering while write-error is active. A device that stopped
        // reporting who it is would disappear from the system rather than refuse work.
        Assert.False(ScsiAnswers.IsWrite(opcode));
    }

    [Theory]
    [InlineData((byte)0x28)] // READ(10)
    [InlineData((byte)0x88)] // READ(16)
    [InlineData((byte)0x00)] // TEST UNIT READY
    public void ReadsAndStatusCommandsAreNotWrites(byte opcode)
    {
        // write-error refuses to ACCEPT bytes. Reading back what is already on the
        // medium is a different fault entirely, and conflating them would make the
        // verdict rules judge the wrong thing.
        Assert.False(ScsiAnswers.IsWrite(opcode));
    }

}

/// <summary>
/// The one bit that makes a medium answer that it is write protected.
/// </summary>
/// <remarks>
/// 🔴 THE BIT IS IN A DIFFERENT PLACE IN EACH COMMAND WIDTH, and getting that wrong is
/// a fault with no symptom worth noticing: the answer still parses, the device still
/// works, and it simply never says it is protected. Windows was measured to send only
/// the six byte form, so an error in the ten byte one would sit unfound until an
/// initiator that uses it turned up - which is exactly when nobody would be looking.
///
/// Byte arithmetic with no Windows in it, so these run at a desk. The half of
/// write-protect that actually refuses an application is the disk attribute, and that
/// needs a real device - it is named in the mutation registry as uncovered rather than
/// left to look covered by these.
/// </remarks>
public sealed class WriteProtectAnswerTests
{
    [Theory]
    [InlineData(ScsiAnswers.ModeSense6Opcode)]
    [InlineData(ScsiAnswers.ModeSense10Opcode)]
    public void BothModeSenseWidthsAreRecognised(byte opcode) =>
        Assert.True(ScsiAnswers.IsModeSense(opcode));

    [Theory]
    [InlineData(ScsiAnswers.InquiryOpcode)]
    [InlineData(ScsiAnswers.Write10Opcode)]
    [InlineData(ScsiAnswers.ReadCapacity10Opcode)]
    [InlineData((byte)0x28)]
    public void OtherCommandsAreNotModeSense(byte opcode) =>
        Assert.False(ScsiAnswers.IsModeSense(opcode));

    /// <summary>The short header carries the flag in its third byte.</summary>
    /// <remarks>
    /// The header measured coming back from the library was 17 00 10 08, and after the
    /// flag 17 00 90 08 - so this fixture is the shape a real answer had rather than one
    /// invented for the test.
    /// </remarks>
    [Fact]
    public void ModeSenseSixCarriesTheFlagInTheDeviceSpecificByte()
    {
        byte[] answer = [0x17, 0x00, 0x10, 0x08, 0x00, 0x00, 0x00, 0x00];

        ScsiAnswers.MarkWriteProtected(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.Equal(0x90, answer[2]);
    }

    /// <summary>The long header has a two byte length, so the flag moves along one.</summary>
    [Fact]
    public void ModeSenseTenCarriesTheFlagOneByteFurtherAlong()
    {
        byte[] answer = [0x00, 0x17, 0x00, 0x10, 0x08, 0x00, 0x00, 0x00];

        ScsiAnswers.MarkWriteProtected(answer, ScsiAnswers.ModeSense10Opcode);

        Assert.Equal(0x90, answer[3]);
    }

    /// <summary>
    /// 🔴 NOTHING BUT THE FLAG BYTE MOVES, and this is the assertion that matters most.
    /// </summary>
    /// <remarks>
    /// The answer being edited carries the block descriptor and whichever mode pages the
    /// initiator asked for. A version of this that rebuilt the header, or wrote at a
    /// fixed offset regardless of width, would corrupt the sector size or the block
    /// count the initiator is reading out of the same reply - and the device would keep
    /// working while reporting a geometry nobody chose.
    /// </remarks>
    [Fact]
    public void EveryOtherByteOfTheAnswerIsLeftAlone()
    {
        byte[] original = [0x2B, 0x00, 0x10, 0x08, 0x00, 0x00, 0x00, 0x00, 0x01, 0x02, 0x03];
        byte[] answer = [.. original];

        ScsiAnswers.MarkWriteProtected(answer, ScsiAnswers.ModeSense6Opcode);

        var moved = new List<int>();
        for (int i = 0; i < original.Length; i++)
        {
            if (original[i] != answer[i])
            {
                moved.Add(i);
            }
        }

        Assert.True(
            moved.Count == 1 && moved[0] == 2,
            "Bytes changed at offsets " + string.Join(", ", moved)
            + " - only the device specific parameter at offset 2 may move.");
    }

    /// <summary>Setting the flag twice says the same thing, never a different one.</summary>
    /// <remarks>
    /// The bit is ORed in rather than the byte assigned, because the rest of that byte
    /// carries other flags the inner target set. An assignment would clear them, and the
    /// difference is invisible on an answer whose other bits happen to be zero - which
    /// the measured one was.
    /// </remarks>
    [Fact]
    public void TheFlagIsAddedToTheByteRatherThanReplacingIt()
    {
        byte[] answer = [0x2B, 0x00, 0x17, 0x08];

        ScsiAnswers.MarkWriteProtected(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.Equal(0x97, answer[2]);
    }

    /// <summary>An answer too short to hold a header is left as it is.</summary>
    /// <remarks>
    /// Growing it here would invent bytes an initiator then reads as a mode header. The
    /// branch is unreachable against the measured library, whose answers were 24, 32 and
    /// 44 bytes, and it exists so that a malformed reply cannot become an index out of
    /// range on a thread where throwing ends the process.
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnAnswerTooShortForAHeaderIsNotGrown(int length)
    {
        byte[] answer = new byte[length];

        ScsiAnswers.MarkWriteProtected(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.Equal(length, answer.Length);
        Assert.DoesNotContain(answer, b => b != 0);
    }

    /// <summary>A missing answer is not a crash.</summary>
    [Fact]
    public void ANullAnswerIsRefusedRatherThanThrown() =>
        Assert.Null(Record.Exception(() => ScsiAnswers.MarkWriteProtected(null, ScsiAnswers.ModeSense6Opcode)));
}

/// <summary>
/// The answers and command bits behind a device that claims a volatile write cache.
/// </summary>
/// <remarks>
/// Three things, all byte arithmetic with no Windows in it: the write cache enable
/// bit patched into the caching page of a MODE SENSE answer, the force unit access
/// bit recognised on a write, and the two forms of SYNCHRONIZE CACHE recognised as a
/// flush request. Whether Windows then sends the flush is not provable here - that
/// was measured on the machine (catalogue section 3j) and the target tests carry the
/// consequence.
/// </remarks>
public sealed class WriteCacheAnswerTests
{
    /// <summary>
    /// A MODE SENSE(6) answer as the library builds it for page 0x08: four byte header,
    /// eight byte block descriptor, then the caching page with the WCE bit clear.
    /// </summary>
    /// <remarks>
    /// The shape is the one measured 2026-09-22 rather than one invented for the test:
    /// the header's fourth byte says the descriptor is eight bytes long, and the page
    /// starts right after it with code 0x08 and length 0x12.
    /// </remarks>
    private static byte[] CachingPageAnswerSix() =>
    [
        0x23, 0x00, 0x10, 0x08,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00,
        0x08, 0x12, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    /// <summary>The write cache bit lands in byte 2 of the caching page, and nowhere else.</summary>
    /// <remarks>
    /// 🔴 THIS BIT IS THE DIFFERENCE BETWEEN A FLUSH REQUEST ARRIVING AND NOT ARRIVING -
    /// measured 2026-09-22, zero SYNCHRONIZE CACHE in 2412 commands without it, one per
    /// Flush with it. Asserted on the whole answer, because a patch landing one byte
    /// off would set some other flag Windows reads and the device would work while
    /// describing itself wrongly.
    /// </remarks>
    [Fact]
    public void ModeSenseSixGetsTheWriteCacheBitInTheCachingPage()
    {
        byte[] answer = CachingPageAnswerSix();
        byte[] expected = CachingPageAnswerSix();
        expected[14] = 0x05;

        bool patched = ScsiAnswers.MarkWriteCacheEnabled(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.True(patched);
        Assert.Equal(expected, answer);
    }

    /// <summary>
    /// In an answer carrying every page, the caching page is found wherever it sits.
    /// </summary>
    /// <remarks>
    /// Windows asks for page 0x3F far more often than for 0x08 alone - 272 times against
    /// twice during one format, measured - and in that answer the caching page follows
    /// whatever the library put before it. A fixed offset would patch the wrong page.
    /// </remarks>
    [Fact]
    public void TheCachingPageIsFoundBehindAnotherPage()
    {
        byte[] answer =
        [
            0x23, 0x00, 0x10, 0x00,
            0x0A, 0x0A, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x08, 0x12, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];

        bool patched = ScsiAnswers.MarkWriteCacheEnabled(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.True(patched);

        // The control page in front keeps its own byte 2: a patch at a fixed offset
        // would have landed here.
        Assert.Equal(0x02, answer[6]);
        Assert.Equal(0x05, answer[18]);
    }

    /// <summary>The ten byte form has a longer header and a two byte descriptor length.</summary>
    [Fact]
    public void ModeSenseTenFindsTheCachingPagePastTheLongHeader()
    {
        byte[] answer =
        [
            0x00, 0x23, 0x00, 0x10, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00,
            0x08, 0x12, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];

        bool patched = ScsiAnswers.MarkWriteCacheEnabled(answer, ScsiAnswers.ModeSense10Opcode);

        Assert.True(patched);
        Assert.Equal(0x05, answer[18]);
    }

    /// <summary>
    /// An answer cut short by the allocation length is left alone rather than indexed
    /// past its end.
    /// </summary>
    /// <remarks>
    /// The library trims answers to what the initiator asked for, measured. A patch that
    /// walked past the end would throw on a library thread, which ends the process.
    /// </remarks>
    [Fact]
    public void ATruncatedAnswerIsLeftAloneAndReportedAsUnpatched()
    {
        byte[] answer = [0x23, 0x00, 0x10, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x08, 0x12];
        byte[] before = [.. answer];

        bool patched = ScsiAnswers.MarkWriteCacheEnabled(answer, ScsiAnswers.ModeSense6Opcode);

        Assert.False(patched);
        Assert.Equal(before, answer);
        Assert.False(ScsiAnswers.MarkWriteCacheEnabled(null, ScsiAnswers.ModeSense6Opcode));
        Assert.False(ScsiAnswers.MarkWriteCacheEnabled([0x23, 0x00], ScsiAnswers.ModeSense6Opcode));
    }

    /// <summary>An answer without a caching page is left untouched and says so.</summary>
    [Fact]
    public void AnAnswerWithoutACachingPageIsNotPatched()
    {
        byte[] answer = [0x0B, 0x00, 0x10, 0x00, 0x0A, 0x0A, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        byte[] before = [.. answer];

        Assert.False(ScsiAnswers.MarkWriteCacheEnabled(answer, ScsiAnswers.ModeSense6Opcode));
        Assert.Equal(before, answer);
    }

    /// <summary>The force unit access bit is bit 3 of the second byte, on the three forms that have one.</summary>
    [Theory]
    [InlineData(ScsiAnswers.Write10Opcode)]
    [InlineData(ScsiAnswers.Write12Opcode)]
    [InlineData(ScsiAnswers.Write16Opcode)]
    public void AWriteWithTheForceUnitAccessBitIsRecognised(byte opcode)
    {
        Assert.True(ScsiAnswers.IsForcedUnitAccess([opcode, 0x08, 0, 0, 0, 0, 0, 0, 1, 0]));
        Assert.False(ScsiAnswers.IsForcedUnitAccess([opcode, 0x00, 0, 0, 0, 0, 0, 0, 1, 0]));
    }

    /// <summary>WRITE(6) has no such bit, and a read carrying that bit is not a forced write.</summary>
    [Fact]
    public void OnlyWritesWithTheBitAreForcedUnitAccess()
    {
        Assert.False(ScsiAnswers.IsForcedUnitAccess([ScsiAnswers.Write6Opcode, 0x08, 0, 0, 1, 0]));
        Assert.False(ScsiAnswers.IsForcedUnitAccess([ScsiAnswers.Read10Opcode, 0x08, 0, 0, 0, 0, 0, 0, 1, 0]));
        Assert.False(ScsiAnswers.IsForcedUnitAccess([ScsiAnswers.Write10Opcode]));
    }

    /// <summary>Both synchronize cache forms are flush requests, and nothing else is.</summary>
    [Fact]
    public void BothSynchronizeCacheFormsAreFlushRequests()
    {
        Assert.True(ScsiAnswers.IsSynchronizeCache(ScsiAnswers.SynchronizeCache10Opcode));
        Assert.True(ScsiAnswers.IsSynchronizeCache(ScsiAnswers.SynchronizeCache16Opcode));
        Assert.False(ScsiAnswers.IsSynchronizeCache(ScsiAnswers.Write10Opcode));
        Assert.False(ScsiAnswers.IsSynchronizeCache(ScsiAnswers.ModeSense6Opcode));
    }
}
