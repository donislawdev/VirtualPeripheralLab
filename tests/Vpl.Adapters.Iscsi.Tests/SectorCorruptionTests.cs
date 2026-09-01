using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The arithmetic behind silent-corruption: which bytes of a returned buffer change.
/// </summary>
/// <remarks>
/// 🔴 EVERY TEST HERE IS ABOUT THE RANGE BEING AN ADDRESS ON THE DEVICE, because that
/// is the one property the measured probe did NOT have and the one the report depends
/// on. The probe inverted the first eight bytes of whatever buffer it was about to
/// return, so the same sector came back altered or intact depending on how Windows had
/// chopped the request. It proved that altered bytes reach an application with no
/// error - it proved nothing about where they are.
///
/// The mutation these are written against is dropping the request offset from the
/// arithmetic, which is the exact shape of the probe's version. A test that only
/// checked "some bytes changed" would pass on it.
/// </remarks>
public sealed class SectorCorruptionTests
{
    [Fact]
    public void ARequestThatBeginsAtTheArmedRangeHasItsOwnStartAltered()
    {
        var buffer = new byte[512];

        SectorCorruption.Apply(buffer, requestOffset: 0, corruptionOffset: 0, corruptionLength: 8);

        Assert.Equal(0xFF, buffer[0]);
        Assert.Equal(0xFF, buffer[7]);
        Assert.Equal(0x00, buffer[8]);
    }

    /// <summary>
    /// 🔴 The one that fails on the probe's model. The armed range is at device offset
    /// 512, the request starts there too, so the altered bytes land at the START of the
    /// buffer - and that is a coincidence of this case, not the rule.
    /// </summary>
    [Fact]
    public void TheAlteredBytesFollowTheDEVICEAddressNotThePositionInTheBuffer()
    {
        // One request covering four sectors, with the armed range in the third of them.
        var buffer = new byte[2048];
        const long ArmedAt = 1024;

        SectorCorruption.Apply(
            buffer, requestOffset: 0, corruptionOffset: ArmedAt, corruptionLength: 512);

        Assert.Equal(0x00, buffer[0]);
        Assert.Equal(0x00, buffer[1023]);
        Assert.Equal(0xFF, buffer[1024]);
        Assert.Equal(0xFF, buffer[1535]);
        Assert.Equal(0x00, buffer[1536]);
    }

    [Fact]
    public void ARequestStartingPartWayIntoTheDeviceOffsetsTheAlteredBytes()
    {
        // The same armed range, reached by a request that begins at device offset 1024.
        // The altered bytes are now at the front of the buffer, and a version ignoring
        // requestOffset would alter the wrong ones.
        var buffer = new byte[1024];

        SectorCorruption.Apply(
            buffer, requestOffset: 1024, corruptionOffset: 1024, corruptionLength: 512);

        Assert.Equal(0xFF, buffer[0]);
        Assert.Equal(0xFF, buffer[511]);
        Assert.Equal(0x00, buffer[512]);
    }

    [Fact]
    public void ARequestThatMissesTheArmedRangeIsLeftAlone()
    {
        // The ordinary case. An application working anywhere else on the device sees a
        // device behaving normally, which is what makes this fault silent rather than
        // one that returns rubbish everywhere.
        var buffer = new byte[512];

        SectorCorruption.Apply(
            buffer, requestOffset: 0, corruptionOffset: 8192, corruptionLength: 512);

        Assert.True(
            Array.TrueForAll(buffer, value => value == 0),
            "A request that does not reach the armed range came back altered.");
    }

    [Fact]
    public void ARequestOverlappingOnlyTheStartOfTheRangeAltersOnlyTheOverlap()
    {
        // A partial overlap is where an off by one turns into a corruption one sector
        // away from where the report says it is.
        var buffer = new byte[1024];

        long altered = SectorCorruption.Apply(
            buffer, requestOffset: 0, corruptionOffset: 512, corruptionLength: 1024);

        Assert.Equal(0x00, buffer[511]);
        Assert.Equal(0xFF, buffer[512]);
        Assert.Equal(0xFF, buffer[1023]);

        // Half the buffer, counted rather than assumed. The count is what a run reports
        // as evidence that the corruption was actually SERVED, so it has to follow the
        // overlap and not the armed length.
        Assert.Equal(512, altered);
    }

    /// <summary>
    /// 🔴 The count answers zero for every request that misses, and never a negative.
    /// </summary>
    /// <remarks>
    /// It became evidence the moment the application under test started driving the
    /// device instead of our own probe: the armed range says what WOULD be corrupted,
    /// and a range nobody reads corrupts nothing. A run inferring the number from the
    /// range would report a fault as proven on a device the application never opened.
    ///
    /// Both misses are here on purpose. Ending before the range and starting after it
    /// take opposite branches of the arithmetic, and the one that ends before is where a
    /// raw subtraction would hand back a negative number - which any caller adding it up
    /// would read as corruption undone.
    /// </remarks>
    [Fact]
    public void ARequestThatMissesTheRangeAltersNothingAndSaysSo()
    {
        var buffer = new byte[512];

        long endsBefore = SectorCorruption.Apply(
            buffer, requestOffset: 0, corruptionOffset: 8192, corruptionLength: 512);

        long startsAfter = SectorCorruption.Apply(
            buffer, requestOffset: 8192, corruptionOffset: 0, corruptionLength: 512);

        Assert.Equal(0, endsBefore);
        Assert.Equal(0, startsAfter);
    }

    /// <summary>A request wholly inside the range has every one of its bytes counted.</summary>
    [Fact]
    public void ARequestWhollyInsideTheRangeCountsAllOfItsBytes()
    {
        var buffer = new byte[512];

        long altered = SectorCorruption.Apply(
            buffer, requestOffset: 1024, corruptionOffset: 0, corruptionLength: 4096);

        Assert.Equal(buffer.Length, altered);
    }

    [Fact]
    public void ARequestEndingBeforeTheRangeStartsIsLeftAlone()
    {
        var buffer = new byte[512];

        SectorCorruption.Apply(
            buffer, requestOffset: 0, corruptionOffset: 512, corruptionLength: 512);

        Assert.True(
            Array.TrueForAll(buffer, value => value == 0),
            "A request ending exactly where the armed range begins came back altered.");
    }

    /// <summary>
    /// Inversion is total: no stored value survives it.
    /// </summary>
    /// <remarks>
    /// A fixed fill would leave a device that already held that value looking intact,
    /// and the run would report a working injection as dead. Checked across every byte
    /// value rather than on one sample, because "it changed" and "it always changes"
    /// are different claims.
    /// </remarks>
    [Fact]
    public void EveryByteValueChangesRatherThanBeingOverwrittenWithAConstant()
    {
        var buffer = new byte[256];
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = (byte)i;
        }

        SectorCorruption.Apply(buffer, requestOffset: 0, corruptionOffset: 0, corruptionLength: 256);

        int unchanged = 0;
        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] == (byte)i)
            {
                unchanged++;
            }
        }

        Assert.True(unchanged == 0, $"{unchanged} of 256 byte values survived the corruption.");
    }
}
