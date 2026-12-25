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
/// 🔴 WHAT IS HELD ANSWERS READS, ALSO AFTER THE PERIOD HAS ENDED - ADR-56 point 4. A device with a
/// cache shows what it was given for as long as it is attached. Answering from the medium alone made
/// files vanish from a running system: exFAT reads a folder again after a rename, and found it empty
/// (OBS-140, measured 2026-12-23). So the end of a period is two steps. GiveUp settles what is lost,
/// and Forget is the moment the device goes away and the medium is all there is.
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

    private Period _period;

    /// <summary>Where the device is between taking a write and losing it.</summary>
    private enum Period
    {
        /// <summary>Nothing is held and the medium answers every read.</summary>
        None,

        /// <summary>Writes are held, and a flush request brings them to the medium.</summary>
        Running,

        /// <summary>The period is over: what is held is lost, and still answers reads.</summary>
        GivenUp,

        /// <summary>The period is over and nothing was lost: a write goes to the medium, as on a healthy device.</summary>
        WrittenDown,
    }

    /// <param name="medium">The bytes a commit writes into. Shared with the disk, never copied.</param>
    /// <param name="bytesPerSector">The unit the dirty bitmap counts in.</param>
    /// <param name="divergence">Told which sectors a commit brought to the medium and which the end of a period did not.</param>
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
                return (_period == Period.Running ? _dirtySectors * _bytesPerSector : 0) + _droppedBytes;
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
    ///
    /// A write already on its way in when the period ended arrives after it. It was
    /// acknowledged and the medium will never have it, so it is counted as lost at once.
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
            if (_period == Period.WrittenDown)
            {
                Array.Copy(data, 0, _medium, offset, writable);
                _divergence.Written(sectorIndex, writable);
                return;
            }

            Array.Copy(data, 0, _shadow, offset, writable);

            MarkUnderGate(sectorIndex, last);

            if (_period == Period.Running)
            {
                return;
            }

            _divergence.NotWritten(sectorIndex, data.AsSpan(0, writable));

            if (_period == Period.None)
            {
                ForgetUnderGate();
            }
        }
    }

    /// <summary>Marks the sectors as ones the medium does not have. After the period they are lost the same moment.</summary>
    private void MarkUnderGate(long first, long last)
    {
        for (long sector = first; sector <= last; sector++)
        {
            int word = (int)(sector / 64);
            ulong bit = 1UL << (int)(sector % 64);

            if ((_dirty[word] & bit) == 0)
            {
                _dirty[word] |= bit;
                _dirtySectors++;
                _droppedBytes += _period == Period.Running ? 0 : _bytesPerSector;
            }
        }
    }

    /// <summary>Copies out what the device answers a read with: the held bytes where there are any, the medium elsewhere.</summary>
    /// <remarks>
    /// The medium is copied under the same lock as what is held. Copied before it, a commit in between
    /// would move the newer bytes to the medium and leave the reader with the older ones.
    ///
    /// A read costs one comparison whenever nothing is held.
    /// </remarks>
    /// <param name="sectorIndex">Zero or more, and on the medium.</param>
    /// <param name="into">No longer than what the medium holds from there on.</param>
    /// <returns><c>false</c> when nothing is held. Nothing was copied then.</returns>
    public bool TryRead(long sectorIndex, Span<byte> into)
    {
        if (Volatile.Read(ref _dirtySectors) == 0)
        {
            return false;
        }

        lock (_gate)
        {
            // Fits: the sector is on the medium, and the medium is an array, which int can index to its end.
            int start = (int)(sectorIndex * _bytesPerSector);
            _medium.AsSpan(start, into.Length).CopyTo(into);

            for (int done = 0; done < into.Length; done += _bytesPerSector)
            {
                long sector = sectorIndex + (done / _bytesPerSector);

                if ((_dirty[(int)(sector / 64)] & (1UL << (int)(sector % 64))) != 0)
                {
                    int length = Math.Min(_bytesPerSector, into.Length - done);
                    _shadow.AsSpan(start + done, length).CopyTo(into[done..]);
                }
            }

            return true;
        }
    }

    /// <summary>Starts a period with nothing held. What an earlier one gave up is gone by then.</summary>
    public void Begin()
    {
        lock (_gate)
        {
            if (_period != Period.Running)
            {
                ForgetUnderGate();
                _period = Period.Running;
            }
        }
    }

    /// <summary>Forgets what is held for sectors the medium has just been given newer bytes for.</summary>
    /// <remarks>
    /// Once a period has ended, writes go straight to the medium while what was held still answers reads.
    /// What is held for those sectors is then older than what the medium has: a read must not show it, and
    /// an end of the period that has yet to settle the loss must not count it. Costs one comparison
    /// whenever nothing is held.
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
    /// Does nothing once the period is over: what it gave up is lost, and a flush Windows sends on the
    /// way out of the run must not bring it back.
    ///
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
            if (_period != Period.Running)
            {
                return 0;
            }

            long committed = CommitUnderGate();
            _flushedBytes += committed;
            return committed;
        }
    }

    private long CommitUnderGate()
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
        return committed;
    }

    /// <summary>Ends the period with nothing lost: what is held goes to the medium, and so does all that comes after.</summary>
    /// <remarks>
    /// A write may have asked whether the device withholds just before this and arrive just after it. It goes
    /// straight to the medium too, because by then the device is healthy and nobody would ever write it down.
    /// Not counted as flushed: no program asked for it.
    /// </remarks>
    /// <returns>How many bytes reached the medium.</returns>
    public long WriteDown()
    {
        lock (_gate)
        {
            if (_period != Period.Running)
            {
                return 0;
            }

            _period = Period.WrittenDown;
            return CommitUnderGate();
        }
    }

    /// <summary>Ends the period: what is held will never reach the medium, and goes on answering reads.</summary>
    /// <remarks>
    /// 🔴 THE REGISTER LEARNS HERE which of the held bytes the medium really lacks. The count of lost bytes
    /// stays the count of sectors never committed, which is what the fault did, whether or not the bytes
    /// happened to match. A second call changes nothing.
    /// </remarks>
    /// <returns>How many bytes were lost.</returns>
    public long GiveUp()
    {
        lock (_gate)
        {
            if (_period != Period.Running)
            {
                return 0;
            }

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
            _droppedBytes += lost;
            _period = Period.GivenUp;
            return lost;
        }
    }

    /// <summary>The device goes away: from here on the medium alone answers reads.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            ForgetUnderGate();
        }
    }

    private void ForgetUnderGate()
    {
        Array.Clear(_dirty);
        _dirtySectors = 0;
        _period = Period.None;
    }
}
