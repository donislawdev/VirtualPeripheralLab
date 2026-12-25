using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The write back cache on its own: what it holds and shows, what a commit moves, what the end of a period loses.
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
        var cache = new WriteBackCache(medium, SectorBytes, new DivergenceRegister(medium, SectorBytes));
        cache.Begin();
        return (medium, cache);
    }

    private static byte[] Shown(WriteBackCache cache, long sector, int length)
    {
        var into = new byte[length];
        Assert.True(cache.TryRead(sector, into));
        return into;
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
    /// 🔴 UNFLUSHED BYTES ARE HELD PLUS LOST, and a commit in between clears only the
    /// held part.
    /// </summary>
    /// <remarks>
    /// This is the port's definition, pinned where it is computed: the number a run reads
    /// before releasing has to be the loss of the whole run, and a step that ended early
    /// contributes its loss rather than vanishing from the total.
    /// </remarks>
    [Fact]
    public void UnflushedBytesAreWhatIsHeldPlusWhatWasDropped()
    {
        (_, WriteBackCache cache) = NewCache(8);

        cache.Hold(0, Filled(SectorBytes, 0x11));
        cache.Hold(1, Filled(SectorBytes, 0x22));
        Assert.Equal(2 * SectorBytes, cache.UnflushedBytes);

        Assert.Equal(2 * SectorBytes, cache.GiveUp());
        Assert.Equal(2 * SectorBytes, cache.UnflushedBytes);

        cache.Begin();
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

    /// <summary>The end of a period that held nothing loses nothing, and a second end changes nothing.</summary>
    [Fact]
    public void EndingAPeriodCountsWhatItHeldOnce()
    {
        (_, WriteBackCache cache) = NewCache(4);

        Assert.Equal(0, cache.GiveUp());
        Assert.Equal(0, cache.UnflushedBytes);

        cache.Begin();
        cache.Hold(1, Filled(SectorBytes, 0x5A));

        Assert.Equal(SectorBytes, cache.GiveUp());
        Assert.Equal(0, cache.GiveUp());
        Assert.Equal(SectorBytes, cache.UnflushedBytes);
    }

    /// <summary>
    /// 🔴 A device shows what it was given until it goes away: while it holds the bytes, and after the
    /// period that lost them. Only sectors it holds are its own, the rest is the medium.
    /// </summary>
    [Fact]
    public void WhatIsHeldAnswersReadsUntilItIsForgotten()
    {
        (byte[] medium, WriteBackCache cache) = NewCache(8);
        Array.Fill(medium, (byte)0x11);
        cache.Hold(3, Filled(SectorBytes, 0x5A));
        byte[] expected = [.. Filled(SectorBytes, 0x11), .. Filled(SectorBytes, 0x5A), .. Filled(100, 0x11)];

        Assert.Equal(expected, Shown(cache, 2, expected.Length));

        cache.GiveUp();
        Assert.Equal(expected, Shown(cache, 2, expected.Length));

        cache.Forget();
        Assert.False(cache.TryRead(2, new byte[SectorBytes]));
        Assert.DoesNotContain(medium, b => b != 0x11);
    }

    /// <summary>A flush Windows sends on the way out of a run does not bring back what the period lost.</summary>
    [Fact]
    public void AFlushAfterThePeriodSavesNothing()
    {
        (byte[] medium, WriteBackCache cache) = NewCache(4);
        cache.Hold(1, Filled(SectorBytes, 0x5A));
        cache.GiveUp();

        Assert.Equal(0, cache.Commit());

        Assert.DoesNotContain(medium, b => b != 0);
        Assert.Equal(0, cache.FlushedBytes);
        Assert.Equal(SectorBytes, cache.UnflushedBytes);
    }

    /// <summary>
    /// A write that was on its way in when the period ended is lost with the rest. It is shown while the device
    /// is still there, and not once it has gone.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWriteThatComesInAfterThePeriodIsLostAsWell(bool alreadyForgotten)
    {
        var medium = new byte[4 * SectorBytes];
        var register = new DivergenceRegister(medium, SectorBytes);
        var cache = new WriteBackCache(medium, SectorBytes, register);
        cache.Begin();
        cache.GiveUp();

        if (alreadyForgotten)
        {
            cache.Forget();
        }

        cache.Hold(1, Filled(SectorBytes, 0x5A));

        Assert.Equal(SectorBytes, cache.UnflushedBytes);
        Assert.Equal([new DivergentSector(1, 0)], register.Read().Sectors);
        Assert.Equal(!alreadyForgotten, cache.TryRead(1, new byte[SectorBytes]));
        Assert.Equal(0, cache.GiveUp());
    }

    /// <summary>A new period starts from the medium, and never brings back what an earlier one lost.</summary>
    [Fact]
    public void ANewPeriodStartsFromTheMedium()
    {
        (byte[] medium, WriteBackCache cache) = NewCache(4);
        cache.Hold(1, Filled(SectorBytes, 0x5A));
        cache.GiveUp();

        cache.Begin();

        Assert.False(cache.TryRead(1, new byte[SectorBytes]));
        Assert.Equal(0, cache.Commit());
        Assert.DoesNotContain(medium, b => b != 0);
    }

    /// <summary>
    /// A device made healthy loses nothing: what it held is on the medium, the register agrees, and a write that
    /// was on its way in goes there as well. The count of flushed bytes stays, because no program asked.
    /// </summary>
    [Fact]
    public void WritingDownWhatIsHeldLosesNothingAndKeepsNothingAfterwards()
    {
        var medium = new byte[4 * SectorBytes];
        var register = new DivergenceRegister(medium, SectorBytes);
        var cache = new WriteBackCache(medium, SectorBytes, register);
        cache.Begin();
        cache.Hold(1, Filled(SectorBytes, 0x5A));

        Assert.Equal(SectorBytes, cache.WriteDown());
        cache.Hold(2, Filled(SectorBytes, 0x33));

        Assert.Equal([.. Filled(SectorBytes, 0), .. Filled(SectorBytes, 0x5A), .. Filled(SectorBytes, 0x33), .. Filled(SectorBytes, 0)], medium);
        Assert.Empty(register.Read().Sectors);
        Assert.False(cache.TryRead(1, new byte[SectorBytes]));
        Assert.Equal(0, cache.GiveUp());
        Assert.Equal((0, 0), (cache.UnflushedBytes, cache.FlushedBytes));

        cache.Begin();
        cache.Hold(3, Filled(SectorBytes, 0x77));
        Assert.Equal(0, medium[3 * SectorBytes]);
    }
}
