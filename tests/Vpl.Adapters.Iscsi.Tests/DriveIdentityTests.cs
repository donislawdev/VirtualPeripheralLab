using System.Text;
using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Whether the disk under a remembered number still reports this run's serial - W16.
/// </summary>
/// <remarks>
/// 🔴 THE HALF OF W16 A TEST CAN REACH WITHOUT A DEVICE, AND THE HALF THAT DECIDES. The
/// operations that ask this question open disks and talk to the storage service, so they are
/// proven on the test machine. What they ask is answered here: which string a descriptor
/// carries, and whether a reported serial counts as ours. A wrong answer here makes every one
/// of those operations refuse our own device or accept somebody else's.
/// </remarks>
public sealed class DriveIdentityTests
{
    private const string OurSerial = "VPLD0994B6373104";

    /// <summary>A storage device descriptor carrying a serial at a given offset.</summary>
    /// <remarks>
    /// Laid out the way the system lays it out: the serial's offset in the field at byte 24,
    /// the serial itself as ASCII ending in a zero byte. Built here rather than captured,
    /// so every byte the test depends on is visible in it.
    /// </remarks>
    private static (byte[] Descriptor, int Length) Descriptor(string? serial, int serialAt = 64)
    {
        var descriptor = new byte[1024];
        int length = serialAt;

        if (serial is not null)
        {
            BitConverter.GetBytes((uint)serialAt).CopyTo(descriptor, 24);
            byte[] text = Encoding.ASCII.GetBytes(serial);
            text.CopyTo(descriptor, serialAt);
            length = serialAt + text.Length + 1;
        }

        return (descriptor, length);
    }

    /// <summary>The serial is read from where the descriptor says it is.</summary>
    [Fact]
    public void TheSerialIsReadFromTheOffsetTheDescriptorNames()
    {
        (byte[] descriptor, int length) = Descriptor(OurSerial, serialAt: 100);

        Assert.Equal(OurSerial, DriveIdentity.SerialFrom(descriptor, length));
    }

    /// <summary>
    /// A padded serial comes back without its padding, the way the comparison needs it.
    /// </summary>
    /// <remarks>
    /// Measured on the owner's machine: a USB disk's serial arrives through the descriptor
    /// with four trailing spaces.
    /// </remarks>
    [Fact]
    public void APaddedSerialComesBackTrimmed()
    {
        (byte[] descriptor, int length) = Descriptor("WXD2E914DE1D    ");

        Assert.Equal("WXD2E914DE1D", DriveIdentity.SerialFrom(descriptor, length));
    }

    /// <summary>A descriptor with no serial offset says the device has none, rather than inventing one.</summary>
    [Fact]
    public void NoOffsetMeansNoSerial()
    {
        (byte[] descriptor, int length) = Descriptor(null);

        Assert.Null(DriveIdentity.SerialFrom(descriptor, length));
    }

    /// <summary>
    /// An offset past what the query wrote is no serial, never a read of what the buffer held.
    /// </summary>
    /// <remarks>
    /// The buffer is reused memory as far as this method knows. A serial read from past the
    /// written length would be bytes nobody reported.
    /// </remarks>
    [Theory]
    [InlineData(28)]
    [InlineData(64)]
    [InlineData(0)]
    [InlineData(-5)]
    public void AnOffsetPastTheWrittenBytesMeansNoSerial(int length)
    {
        (byte[] descriptor, _) = Descriptor(OurSerial, serialAt: 64);

        Assert.Null(DriveIdentity.SerialFrom(descriptor, length));
    }

    /// <summary>A length larger than the buffer is held to the buffer rather than read past it.</summary>
    [Fact]
    public void ALengthBeyondTheBufferIsHeldToTheBuffer()
    {
        var descriptor = new byte[40];
        BitConverter.GetBytes(32u).CopyTo(descriptor, 24);
        Encoding.ASCII.GetBytes("VPLABCDE").CopyTo(descriptor, 32);

        Assert.Equal("VPLABCDE", DriveIdentity.SerialFrom(descriptor, 4096));
    }

    /// <summary>Our serial is ours, padded or not, on either side.</summary>
    [Theory]
    [InlineData(OurSerial)]
    [InlineData(OurSerial + "    ")]
    [InlineData("  " + OurSerial)]
    public void OurSerialIsOursWhateverPaddingItCarries(string reported)
    {
        Assert.True(DriveIdentity.IsOurs(reported, OurSerial));
    }

    /// <summary>
    /// 🔴 ANY OTHER SERIAL IS NOT OURS, INCLUDING ONE THAT DIFFERS ONLY IN CASE OR LENGTH.
    /// </summary>
    /// <remarks>
    /// The cases are the near misses: the serial of the disk that took our number in the
    /// W16 measurement is empty, and another run's device carries the same prefix.
    /// </remarks>
    [Theory]
    [InlineData("VPLD0994B6373105")]
    [InlineData("vpld0994b6373104")]
    [InlineData("VPLD0994B637310")]
    [InlineData("VPLD0994B63731044")]
    [InlineData("VPL481BA366C1294")]
    public void AnyOtherSerialIsNotOurs(string reported)
    {
        Assert.False(DriveIdentity.IsOurs(reported, OurSerial));
    }

    /// <summary>
    /// 🔴 NOTHING REPORTED, OR NOTHING EXPECTED, IS NEVER A MATCH.
    /// </summary>
    /// <remarks>
    /// The disk that took our number in the W16 measurement reported no serial at all. If an
    /// empty answer matched an empty expectation, a teardown that ran after the serial was
    /// cleared would act on exactly that disk.
    /// </remarks>
    [Theory]
    [InlineData(null, OurSerial)]
    [InlineData("", OurSerial)]
    [InlineData("   ", OurSerial)]
    [InlineData("", "")]
    [InlineData(null, null)]
    [InlineData(OurSerial, "")]
    [InlineData(OurSerial, null)]
    public void NothingIsNeverAMatch(string? reported, string? expected)
    {
        Assert.False(DriveIdentity.IsOurs(reported, expected));
    }
}
