using System.Numerics;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The volatile write cache a device holds acknowledged writes in while
/// unflushed-write-cache is armed: a shadow of the medium plus a bitmap of dirty sectors.
/// </summary>
/// <remarks>
/// 🔴 A SHADOW THE SIZE OF THE MEDIUM RATHER THAN A MAP OF WRITTEN SECTORS, and the
/// choice is about the hot path. A dictionary keyed by sector allocates on every write
/// an application performs, which is tens of thousands of allocations per copied file
/// (architecture 15b), and it would have to copy each command's payload because the
/// library's buffer has a lifetime nobody here controls. The shadow costs one
/// allocation, once, when the schedule is accepted - and it doubles the device's memory
/// for exactly the scenarios that ask for this fault, which ADR-56 names as the price.
///
/// 🔴 A LOCK, ON A PATH THAT OTHERWISE HAS NONE, and the reason is measured rather
/// than cautious. A commit copies dirty sectors from the shadow to the medium while the
/// library's threads may still be handing writes in. A write landing in the shadow
/// between "sector copied" and "bit cleared" would be a byte the device acknowledged,
/// then reported flushed, and then never wrote - the device lying about the one request
/// this fault exists to honour. The lock is taken only under this fault, so a device
/// without it pays nothing, and it is held for a memory copy, never for a wait.
///
/// ⚠️ "THE LIBRARY'S THREADS" IS ONE THREAD PER TARGET, read from the ISCSI 1.5.6 code
/// (ADR-58), so writes and commits arrive one after another. The lock still has work: a
/// switch out of this fault, or teardown, drops the cache from one of OUR threads while
/// the library's thread may be writing into it.
///
/// COUNTS DIRTY SECTORS, NOT ACCEPTED BYTES. A sector written twice is 512 bytes the
/// medium lacks, not 1024. Measured 2026-09-22: 23 writes carrying 1 062 400 bytes left
/// 1 057 792 dirty, because exFAT rewrites two of its metadata sectors.
///
/// Reads never come here. The medium answers reads while this holds the newer bytes -
/// a deliberate inaccuracy against a real write back cache, taken so the verifying read
/// can see the loss (FaultBehaviour.WithholdsDurability says why).
/// </remarks>
internal sealed class WriteBackCache
{
    private readonly byte[] _medium;
    private readonly byte[] _shadow;
    private readonly ulong[] _dirty;
    private readonly int _bytesPerSector;
    private readonly DivergenceRegister _divergence;
    private readonly Lock _gate = new();
    private long _dirtySectors;
    private long _droppedBytes;
    private long _flushedBytes;

    /// <param name="medium">The bytes a commit writes into. Shared with the disk, never copied.</param>
    /// <param name="bytesPerSector">The unit the dirty bitmap counts in.</param>
    /// <param name="divergence">Told which sectors a commit brought to the medium and which a drop did not.</param>
    public WriteBackCache(byte[] medium, int bytesPerSector, DivergenceRegister divergence)
    {
        ArgumentNullException.ThrowIfNull(medium);
        ArgumentNullException.ThrowIfNull(divergence);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytesPerSector);

        _medium = medium;
        _bytesPerSector = bytesPerSector;
        _divergence = divergence;
        _shadow = new byte[medium.Length];

        // In long arithmetic, because the length can be within a sector of the largest array
        // there is. Summed as int, a medium longer than 2 147 483 136 bytes came out negative
        // and the bitmap allocation threw (OBS-95, found by the W19 probe). Whole sectors keep
        // a scenario from reaching it today (ADR-36), and nothing here should depend on that.
        long sectors = (medium.LongLength + bytesPerSector - 1) / bytesPerSector;
        _dirty = new ulong[(sectors + 63) / 64];
    }

    /// <summary>
    /// Bytes acknowledged and not on the medium: dirty now, plus dropped at the end of
    /// earlier periods.
    /// </summary>
    /// <remarks>
    /// The sum is what makes this readable before a release - the port explains why. A
    /// gauge of dirty bytes alone reads zero for every step that ended before the run did.
    /// </remarks>
    public long UnflushedBytes
    {
        get
        {
            lock (_gate)
            {
                return (_dirtySectors * _bytesPerSector) + _droppedBytes;
            }
        }
    }

    /// <summary>Bytes committed to the medium on request, cumulative.</summary>
    public long FlushedBytes
    {
        get
        {
            lock (_gate)
            {
                return _flushedBytes;
            }
        }
    }

    /// <summary>
    /// Takes a write into the shadow and marks its sectors dirty. The medium is untouched.
    /// </summary>
    /// <remarks>
    /// Past the real end is dropped silently with nothing marked, exactly as the disk
    /// drops it without this cache: a device lying about its capacity still lies the
    /// same way under this fault, and counting an unmarkable sector as dirty would
    /// report a loss the medium was never going to hold anyway.
    /// </remarks>
    public void Hold(long sectorIndex, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (sectorIndex < 0)
        {
            return;
        }

        long offset = SectorAddress.OffsetOf(sectorIndex, _bytesPerSector, _shadow.Length);

        if (offset >= _shadow.Length)
        {
            return;
        }

        int writable = (int)Math.Min(data.Length, _shadow.Length - offset);

        if (writable <= 0)
        {
            return;
        }

        long last = sectorIndex + ((writable - 1) / _bytesPerSector);

        lock (_gate)
        {
            Array.Copy(data, 0, _shadow, offset, writable);

            for (long sector = sectorIndex; sector <= last; sector++)
            {
                int word = (int)(sector / 64);
                ulong bit = 1UL << (int)(sector % 64);

                if ((_dirty[word] & bit) == 0)
                {
                    _dirty[word] |= bit;
                    _dirtySectors++;
                }
            }
        }
    }

    /// <summary>Forgets what is held for sectors the medium has just been given newer bytes for.</summary>
    /// <remarks>
    /// Withholding ends in two steps, the flag and then the drop, and a write arriving between them goes
    /// straight to the medium. What is held for those sectors is older than what the medium has, so the
    /// drop must not count it as lost. Costs one comparison whenever nothing is held.
    /// </remarks>
    /// <param name="sectorIndex">Zero or more, and on the medium.</param>
    /// <param name="bytes">Above zero.</param>
    public void Supersede(long sectorIndex, int bytes)
    {
        if (Volatile.Read(ref _dirtySectors) == 0)
        {
            return;
        }

        long last = sectorIndex + ((bytes - 1) / _bytesPerSector);

        lock (_gate)
        {
            for (long sector = sectorIndex; sector <= last; sector++)
            {
                int word = (int)(sector / 64);
                ulong bit = 1UL << (int)(sector % 64);

                if ((_dirty[word] & bit) != 0)
                {
                    _dirty[word] &= ~bit;
                    _dirtySectors--;
                }
            }
        }
    }

    /// <summary>Copies every dirty sector to the medium and clears the bitmap.</summary>
    /// <remarks>
    /// The whole bitmap is walked under the lock, and that is measured rather than overlooked
    /// (W19, R14, 2026-11-03 on the test machine): 0.03 ms for a clean bitmap of a 2 GiB
    /// medium, 65 536 words. A full commit of that medium took 217 ms, against 139 ms for
    /// copying whole runs instead of sectors - the time goes to moving the bytes, and the lock
    /// keeps nobody waiting but a switch out of this fault or teardown, because the library
    /// serves a target from one thread.
    /// </remarks>
    /// <returns>How many bytes reached the medium.</returns>
    public long Commit()
    {
        lock (_gate)
        {
            long committed = 0;

            for (int word = 0; word < _dirty.Length; word++)
            {
                ulong bits = _dirty[word];

                if (bits == 0)
                {
                    continue;
                }

                for (int i = 0; i < 64; i++)
                {
                    if ((bits & (1UL << i)) == 0)
                    {
                        continue;
                    }

                    long offset = (((long)word * 64) + i) * _bytesPerSector;
                    int length = (int)Math.Min(_bytesPerSector, _medium.Length - offset);

                    if (length > 0)
                    {
                        Array.Copy(_shadow, offset, _medium, offset, length);
                        _divergence.Written(((long)word * 64) + i, length);
                        committed += length;
                    }
                }

                _dirty[word] = 0;
            }

            _dirtySectors = 0;
            _flushedBytes += committed;
            return committed;
        }
    }

    /// <summary>
    /// Forgets every dirty sector. The medium keeps what it had - this is the medium
    /// going away with the cache still full.
    /// </summary>
    /// <remarks>
    /// 🔴 THE LAST MOMENT ANYBODY HOLDS THE LOST BYTES, so this is where the register learns which of them
    /// the medium really lacks. The count of lost bytes stays the count of sectors never committed, which
    /// is what the fault did, whether or not the bytes happened to match.
    /// </remarks>
    /// <returns>How many bytes were lost.</returns>
    public long Drop()
    {
        lock (_gate)
        {
            for (int word = 0; word < _dirty.Length; word++)
            {
                for (ulong bits = _dirty[word]; bits != 0; bits &= bits - 1)
                {
                    long sector = ((long)word * 64) + BitOperations.TrailingZeroCount(bits);
                    long offset = sector * _bytesPerSector;
                    int length = (int)Math.Min(_bytesPerSector, _shadow.Length - offset);
                    _divergence.NotWritten(sector, _shadow.AsSpan((int)offset, length));
                }
            }

            long lost = _dirtySectors * _bytesPerSector;
            Array.Clear(_dirty);
            _dirtySectors = 0;
            _droppedBytes += lost;
            return lost;
        }
    }
}
