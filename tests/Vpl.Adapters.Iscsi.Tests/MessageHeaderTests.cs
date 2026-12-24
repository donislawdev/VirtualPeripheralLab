using Vpl.Tests;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>Only a unit number the library cannot read is changed, and only where a message has one.</summary>
public sealed class MessageHeaderTests
{
    private static readonly byte[] NotHere = [0, 0xFF, 0, 0, 0, 0, 0, 0];

    [Theory]
    [InlineData(0x01)]
    [InlineData(0x05)]
    [InlineData(0x41)]
    public void ANumberTheLibraryCannotReadBecomesAUnitThatIsNotHere(byte kind)
    {
        byte[] message = Message(kind, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
        byte[] expected = Message(kind, NotHere);

        MessageHeader.MakeTheUnitReadable(message);

        Assert.Equal(expected, message);
    }

    /// <summary>Ours, its neighbour, and one written in the longer way the library reads too.</summary>
    [Theory]
    [InlineData(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0, 1, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x41, 0x00, 0, 0, 0, 0, 0, 0 })]
    public void ANumberTheLibraryReadsStaysAsItCame(byte[] unit)
    {
        byte[] message = Message(0x01, unit);

        MessageHeader.MakeTheUnitReadable(message);

        Assert.Equal(Message(0x01, unit), message);
    }

    /// <summary>A login has its session number at that place, and changing it would make one session of two.</summary>
    [Theory]
    [InlineData(0x43)]
    [InlineData(0x00)]
    [InlineData(0x06)]
    public void AMessageWithoutAUnitIsLeftAlone(byte kind)
    {
        byte[] message = Message(kind, [0xC1, 0x01, 2, 3, 4, 5, 6, 7]);

        MessageHeader.MakeTheUnitReadable(message);

        Assert.Equal(Message(kind, [0xC1, 0x01, 2, 3, 4, 5, 6, 7]), message);
    }

    private static byte[] Message(byte kind, byte[] unit)
    {
        byte[] message = RawInitiator.Command(7, unit, [0x2A, 1, 2, 3], expectedBytes: 512);
        message[0] = kind;
        return message;
    }
}
