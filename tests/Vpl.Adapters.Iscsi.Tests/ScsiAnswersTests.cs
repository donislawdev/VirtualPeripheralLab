using Vpl.Adapters.Iscsi;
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
