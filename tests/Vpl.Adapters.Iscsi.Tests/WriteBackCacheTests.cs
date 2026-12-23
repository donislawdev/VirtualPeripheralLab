using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The write back cache on its own: what it holds, what a commit moves, what a drop loses.
/// </summary>
/// <remarks>
/// The target tests drive the same class through SCSI commands. These pin the
/// accounting at the edges the commands do not reach on their own - a write past the
/// end, a write that crosses sectors, the sum the port defines.
/// </remarks>
public sealed class WriteBackCacheTests
{
    private const int SectorBytes = 512;

    private static (byte[] Medium, WriteBackCache Cache) NewCache(int sectors)
    {
        var medium = new byte[sectors * SectorBytes];
        return (medium, new WriteBackCache(medium, SectorBytes, new DivergenceRegister(medium, SectorBytes)));
    }

    private static byte[] Filled(int length, byte fill)
    {
        var data = new byte[length];
        Array.Fill(data, fill);
        return data;
    }

    /// <summary>A held write touches the shadow and not the medium.</summary>
    [Fact]
    public void HoldingLeavesTheMediumUntouched()
    {
        (byte[] medium, WriteBackCache cache) = NewCache(8);

        cache.Hold(2, Filled(SectorBytes, 0x5A));

        Assert.DoesNotContain(medium, b => b != 0);
        Assert.Equal(SectorBytes, cache.UnflushedBytes);
    }

    /// <summary>A write crossing sector boundaries dirties every sector it touched.</summary>
    [Fact]
    public void AWriteAcrossSectorsDirtiesEachOfThem()
    {
        (byte[] medium, WriteBackCache cache) = NewCache(8);

        cache.Hold(1, Filled(3 * SectorBytes, 0x5A));

        Assert.Equal(3 * SectorBytes, cache.UnflushedBytes);

        long committed = cache.Commit();

        Assert.Equal(3 * SectorBytes, committed);
        Assert.Equal(Filled(3 * SectorBytes, 0x5A), medium[SectorBytes..(4 * SectorBytes)]);
        Assert.DoesNotContain(medium[..SectorBytes], b => b != 0);
        Assert.DoesNotContain(medium[(4 * SectorBytes)..], b => b != 0);
    }

    /// <summary>
    /// 🔴 UNFLUSHED BYTES ARE HELD PLUS DROPPED, and a commit in between clears only the
    /// held part.
    /// </summary>
    /// <remarks>
    /// This is the port's definition, pinned where it is computed: the number a run reads
    /// before releasing has to be the loss of the whole run, and a step that ended early
    /// contributes its drop rather than vanishing from the total.
    /// </remarks>
    [Fact]
    public void UnflushedBytesAreWhatIsHeldPlusWhatWasDropped()
    {
        (_, WriteBackCache cache) = NewCache(8);

        cache.Hold(0, Filled(SectorBytes, 0x11));
        cache.Hold(1, Filled(SectorBytes, 0x22));
        Assert.Equal(2 * SectorBytes, cache.UnflushedBytes);

        long dropped = cache.Drop();
        Assert.Equal(2 * SectorBytes, dropped);
        Assert.Equal(2 * SectorBytes, cache.UnflushedBytes);

        cache.Hold(2, Filled(SectorBytes, 0x33));
        Assert.Equal(3 * SectorBytes, cache.UnflushedBytes);

        long committed = cache.Commit();
        Assert.Equal(SectorBytes, committed);
        Assert.Equal(2 * SectorBytes, cache.UnflushedBytes);
        Assert.Equal(SectorBytes, cache.FlushedBytes);
    }

    /// <summary>A write past the real end is dropped without being counted as a loss.</summary>
    /// <remarks>
    /// The disk drops such writes silently without this cache - a device lying about its
    /// capacity - and counting one as unflushed would report a loss the medium was never
    /// going to hold anyway.
    /// </remarks>
    [Fact]
    public void AWritePastTheEndIsNotHeldAndNotCounted()
    {
        (_, WriteBackCache cache) = NewCache(4);

        cache.Hold(4, Filled(SectorBytes, 0x5A));
        cache.Hold(-1, Filled(SectorBytes, 0x5A));

        Assert.Equal(0, cache.UnflushedBytes);
        Assert.Equal(0, cache.Commit());
    }

    /// <summary>A drop of an empty cache loses nothing and says so.</summary>
    [Fact]
    public void DroppingAnEmptyCacheLosesNothing()
    {
        (_, WriteBackCache cache) = NewCache(4);

        Assert.Equal(0, cache.Drop());
        Assert.Equal(0, cache.UnflushedBytes);
    }
}
