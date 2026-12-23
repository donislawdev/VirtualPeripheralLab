using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Remembers which sectors of the medium do not hold the last bytes the device was given for them.</summary>
/// <remarks>
/// 🔴 IT GROWS WITH THE DAMAGE, NOT WITH THE DEVICE. Sectors are marked in pages that appear on the first
/// mark in them, so a device that kept everything carries an empty dictionary and pays one comparison per
/// write (architecture 15b).
///
/// 🔴 COMPARED, NOT ASSUMED. A refused write often repeats what the medium already holds - a retry, a file
/// system rewriting a record that did not change - and calling that damage would accuse an application of
/// losing bytes that are there.
///
/// A LOCK, because the two sides are different threads: the library's thread writes to the medium while
/// the run's own thread ends a period and gives up the write cache.
/// </remarks>
internal sealed class DivergenceRegister
{
    /// <summary>How many sectors one page covers, 2 MiB of a device with sectors of 512 bytes.</summary>
    private const int SectorsPerPage = 4096;

    /// <summary>The most pages there may be, 32 MiB of marks.</summary>
    /// <remarks>
    /// Four times what a whole medium needs, because an array of bytes holds at most 2 GiB. The rest is for a
    /// device that claims more than it has: its writes past the real end may land anywhere in terabytes.
    /// </remarks>
    private const int MostPages = 4096;

    private readonly byte[] _medium;
    private readonly int _bytesPerSector;
    private readonly Dictionary<long, ushort[]> _pages = [];
    private readonly Lock _gate = new();
    private long _marked;
    private bool _complete = true;

    /// <param name="medium">What the device holds. Shared with the disk, never copied.</param>
    /// <param name="bytesPerSector">At most 4096, so that a position within a sector fits a mark.</param>
    public DivergenceRegister(byte[] medium, int bytesPerSector)
    {
        _medium = medium;
        _bytesPerSector = bytesPerSector;
    }

    /// <summary>Takes note of bytes the device was given and did not write.</summary>
    /// <remarks>Marks each sector where the medium differs, and clears each one where it does not.</remarks>
    public void NotWritten(long sector, ReadOnlySpan<byte> sent)
    {
        lock (_gate)
        {
            // The address came off a socket, so it can be negative or wrap on the way up.
            for (; sector >= 0 && !sent.IsEmpty; sector++)
            {
                ReadOnlySpan<byte> part = sent[..Math.Min(_bytesPerSector, sent.Length)];
                Mark(sector, FirstDifference(sector, part));
                sent = sent[part.Length..];
            }
        }
    }

    /// <summary>Takes note of bytes that reached the medium, so whatever was missing there is not missing any more.</summary>
    /// <param name="sector">Zero or more, and on the medium.</param>
    /// <param name="bytes">Above zero.</param>
    public void Written(long sector, long bytes)
    {
        if (Volatile.Read(ref _marked) == 0)
        {
            return;
        }

        long end = sector + ((bytes - 1) / _bytesPerSector) + 1;

        lock (_gate)
        {
            while (sector < end)
            {
                (long page, long first) = Math.DivRem(sector, SectorsPerPage);
                int count = (int)Math.Min(SectorsPerPage - first, end - sector);

                if (_pages.TryGetValue(page, out ushort[]? marks))
                {
                    Span<ushort> written = marks.AsSpan((int)first, count);
                    Volatile.Write(ref _marked, _marked - count + written.Count((ushort)0));
                    written.Clear();
                }

                sector += count;
            }
        }
    }

    /// <summary>Copies out every sector that differs right now.</summary>
    public MediumDivergence Read()
    {
        lock (_gate)
        {
            var sectors = new List<DivergentSector>((int)_marked);

            foreach ((long page, ushort[] marks) in _pages.OrderBy(entry => entry.Key))
            {
                for (int index = 0; index < marks.Length; index++)
                {
                    if (marks[index] != 0)
                    {
                        sectors.Add(new DivergentSector((page * SectorsPerPage) + index, marks[index] - 1));
                    }
                }
            }

            return new MediumDivergence(_bytesPerSector, sectors, _complete);
        }
    }

    /// <summary>The first byte that is not on the medium, or -1 when all of them are. Past the real end the medium reads as zeros.</summary>
    private int FirstDifference(long sector, ReadOnlySpan<byte> sent)
    {
        long offset = SectorAddress.OffsetOf(sector, _bytesPerSector, _medium.Length);
        ReadOnlySpan<byte> held = _medium.AsSpan((int)offset, (int)Math.Min(sent.Length, _medium.Length - offset));
        int same = sent.CommonPrefixLength(held);

        if (same < held.Length)
        {
            return same;
        }

        int pastTheEnd = sent[held.Length..].IndexOfAnyExcept((byte)0);
        return pastTheEnd < 0 ? -1 : held.Length + pastTheEnd;
    }

    /// <summary>Sets one sector's mark: the position of its first difference plus one, or zero when it has none.</summary>
    private void Mark(long sector, int firstDifference)
    {
        (long page, long index) = Math.DivRem(sector, SectorsPerPage);

        if (!_pages.TryGetValue(page, out ushort[]? marks))
        {
            if (firstDifference < 0)
            {
                return;
            }

            if (_pages.Count == MostPages)
            {
                _complete = false;
                return;
            }

            _pages[page] = marks = new ushort[SectorsPerPage];
        }

        int change = (firstDifference < 0 ? 0 : 1) - (marks[index] == 0 ? 0 : 1);
        marks[index] = (ushort)(firstDifference + 1);
        Volatile.Write(ref _marked, _marked + change);
    }
}
