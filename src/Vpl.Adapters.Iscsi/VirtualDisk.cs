using DiskAccessLibrary;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The bytes behind a virtual device, held in memory for the lifetime of one run.
/// </summary>
/// <remarks>
/// In memory rather than a file, and the reason is the guard rather than speed. A
/// backing FILE is a path, and a path can be pointed somewhere it should not be -
/// which is a whole class of ways to touch the user's storage that simply does not
/// exist when the bytes live in an array. Inviolable rule 17 is easier to keep than
/// to enforce here.
///
/// The cost is named rather than discovered: a device is limited by available
/// memory, so this slice is for the sizes a fault scenario actually uses. A file
/// backed store arrives when a scenario needs a device bigger than the machine, and
/// it arrives with the path handling that decision requires.
///
/// REPORTED capacity is deliberately not this type's business. It answers for the
/// bytes it holds, and the lie about how many there are lives in the READ CAPACITY
/// answer. Keeping them apart is what makes the silent data loss a FAULT rather than
/// a bug: writes past the real end are accepted and dropped, exactly as measured.
/// </remarks>
internal sealed class VirtualDisk : Disk
{
    private readonly byte[] _bytes;
    private readonly int _bytesPerSector;

    public VirtualDisk(long sizeBytes, int bytesPerSector)
    {
        _bytesPerSector = bytesPerSector;
        _bytes = new byte[sizeBytes];
        _divergence = new DivergenceRegister(_bytes, bytesPerSector);
    }

    public override int BytesPerSector => _bytesPerSector;

    public override long Size => _bytes.Length;

    /// <summary>Highest sector this disk has been written to, or -1 when untouched.</summary>
    /// <remarks>
    /// Not a statistic. It is the only way to tell "the initialising write reached the
    /// device" apart from "the call returned without complaining", and the difference
    /// between those two is what a whole probe run was spent discovering.
    ///
    /// 🔴 IT IS EVIDENCE, SO IT IS READ AND WRITTEN THE SAME WAY THE OTHER EVIDENCE IS.
    /// Until 2026-09-03 this was an ordinary property updated with a read, a comparison
    /// and a write, on the target's threads, with nothing holding those three together -
    /// sitting directly beside two counters that carry Interlocked and a comment saying
    /// why. Two writes finishing at once could leave the lower sector recorded, which
    /// understates the only number that proves a write reached the medium.
    /// </remarks>
    public long HighestSectorWritten => Volatile.Read(ref _highestSectorWritten);

    private long _highestSectorWritten = -1;

    /// <summary>Whether silent-corruption is armed on this disk.</summary>
    /// <remarks>
    /// Volatile, and the two offset fields below are deliberately not. They are written
    /// BEFORE this flag and read AFTER it, so the volatile write publishes them and the
    /// volatile read acquires them. A lock here would sit on the hot path - this runs
    /// once per operation the application performs - and would buy nothing, because
    /// arming happens once, from the run's own thread, before anything reads.
    /// </remarks>
    private volatile bool _corrupting;

    private long _corruptionOffset;

    private long _corruptionLength;

    private readonly TransferMemory _transfers = new();

    private long _servedOperations;

    /// <summary>Behind <see cref="BytesRead"/>.</summary>
    private long _bytesRead;

    private long _alteredBytes;

    /// <summary>Whether writes go to the write back cache instead of the medium.</summary>
    /// <remarks>
    /// Volatile for the reason the corruption flag is: written once per arming from the
    /// run's thread, read once per write on the library's. The cache it gates is created
    /// before the flag can ever be set, so a reader seeing true always finds one.
    /// </remarks>
    private volatile bool _withholding;

    private WriteBackCache? _cache;

    private readonly DivergenceRegister _divergence;

    /// <summary>Where the medium does not hold the last bytes it was sent, right now.</summary>
    /// <remarks>While writes are being withheld it does not name what is held, because a flush may still save it.</remarks>
    public MediumDivergence ReadDivergence() => _divergence.Read();

    /// <summary>Takes note of a write that a fault refused, with the bytes that came in it.</summary>
    /// <param name="sectorIndex">Where it was meant to go, or below zero when the command did not say.</param>
    /// <param name="data">What was meant to be written.</param>
    public void NoteRefusedWrite(long sectorIndex, byte[] data)
    {
        _transfers.Passed(data.Length);
        _divergence.NotWritten(sectorIndex, data);
    }

    /// <summary>Bytes acknowledged that the medium does not hold - cached now or dropped.</summary>
    public long UnflushedBytes => _cache?.UnflushedBytes ?? 0;

    /// <summary>Bytes the cache committed to the medium on request.</summary>
    public long FlushedBytes => _cache?.FlushedBytes ?? 0;

    /// <summary>
    /// Allocates the write back cache, so that a schedule needing it can be refused
    /// before the device is handed to anybody.
    /// </summary>
    /// <remarks>
    /// 🔴 ALLOCATED AT SCHEDULE TIME, NOT AT ARMING, because arming happens on the hot
    /// path with the application already writing and nobody left to tell. The shadow
    /// is the size of the medium, so a device near the memory ceiling can fail here -
    /// and failing here is an answer with a sentence, where failing at a threshold is a
    /// crash on a library thread.
    /// </remarks>
    /// <returns><c>false</c> when the memory for it could not be had.</returns>
    public bool TryPrepareWriteBackCache()
    {
        if (_cache is not null)
        {
            return true;
        }

        try
        {
            _cache = new WriteBackCache(_bytes, _bytesPerSector, _divergence);
            return true;
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Starts withholding writes from the medium.</summary>
    public void BeginWithholding()
    {
        if (_cache is null)
        {
            throw new InvalidOperationException(
                "Withholding was switched on before the write back cache was prepared. "
                + "TryPrepareWriteBackCache has to succeed when the schedule is loaded.");
        }

        _cache.Begin();
        _withholding = true;
    }

    /// <summary>Ends withholding. What is held is lost from now on and still answers reads.</summary>
    /// <remarks>
    /// ⚠️ THE FLAG GOES DOWN BEFORE THE LOSS IS SETTLED. A write arriving between the two lines then
    /// lands on the medium, which is what a write to a device with no fault should do. The other order
    /// would lose a byte under a fault the report says had already ended.
    /// </remarks>
    public void EndWithholding()
    {
        _withholding = false;
        _cache?.GiveUp();
    }

    /// <summary>Ends the withholding period with nothing lost: what was held is written to the medium.</summary>
    /// <remarks>
    /// The cache stops holding first and the flag goes down after it. The other way round, a write could reach the
    /// medium and then be covered by an older one that was still held.
    /// </remarks>
    public void WriteDownWhatIsHeld()
    {
        _cache?.WriteDown();
        _withholding = false;
    }

    /// <summary>The device goes away with whatever it held, so reads show the medium alone.</summary>
    /// <remarks>Changes nothing while writes are being withheld: that period has to end first.</remarks>
    public void LoseWhatWasGivenUp()
    {
        if (!_withholding)
        {
            _cache?.Forget();
        }
    }

    /// <summary>Commits the write back cache to the medium.</summary>
    /// <returns>How many bytes reached the medium. Zero when there is no cache.</returns>
    public long CommitWriteBackCache() => _cache?.Commit() ?? 0;

    /// <summary>How many read or write operations this disk has actually served.</summary>
    /// <remarks>
    /// 🔴 IT IS HOW A RUN KNOWS THE APPLICATION EVER TOUCHED THE DEVICE. Without it,
    /// "the fault refused nothing" and "the application wrote somewhere else entirely"
    /// are the same report, and they call for opposite repairs.
    ///
    /// Interlocked because the operations arrive on the target's own threads, and read
    /// through Volatile for the same reason the corruption flag is - the run's thread
    /// reads this after the application has finished, on a different thread from the one
    /// that counted.
    /// </remarks>
    public long ServedOperations => Volatile.Read(ref _servedOperations);

    /// <summary>How many bytes this disk has handed out, whoever asked for them.</summary>
    public long BytesRead => Volatile.Read(ref _bytesRead);

    /// <summary>How many bytes an armed corruption has actually changed on the way out.</summary>
    public long AlteredBytes => Volatile.Read(ref _alteredBytes);

    /// <summary>
    /// Sets which range of the disk returns altered bytes, or turns that off.
    /// </summary>
    /// <remarks>
    /// 🔴 THE RANGE IS AN ADDRESS ON THE DEVICE, not a position in a returned buffer,
    /// and that is the whole difference between this and the probe that measured the
    /// mechanism. The probe inverted the first eight bytes of whatever buffer it was
    /// about to hand back, so the same sector came out differently depending on how
    /// Windows had chopped the request - unstateable as an offset, and dependent on the
    /// machine rather than the scenario. Where the range comes from is ADR-29.
    ///
    /// 🔴 IT TAKES AN ABSENT RANGE RATHER THAN OFFERING A SEPARATE "STOP", and that
    /// shape is the fix for a defect rather than a preference. The port promises that
    /// asking for a second fault REPLACES the first. With two methods, replacing
    /// silent-corruption by write-error meant remembering to call the other one, and
    /// forgetting left the disk quietly corrupting under a fault that says nothing
    /// about content. One method with a nullable argument has nothing to forget.
    /// </remarks>
    public void SetCorruption((long Offset, long Length)? range)
    {
        if (range is { } armed)
        {
            _corruptionOffset = armed.Offset;
            _corruptionLength = armed.Length;
            _corrupting = true;
            return;
        }

        _corrupting = false;
    }

    /// <summary>
    /// The largest single transfer this disk will build a buffer for.
    /// </summary>
    /// <remarks>
    /// 🔴 A BOUND ON A DEFENCE, NOT A LIMIT ON WHAT A SCENARIO MAY ASK FOR, and the
    /// difference matters because this project keeps a decision open about thresholds.
    /// Nothing a user writes reaches this number. It bounds what a STRANGER can make
    /// this process allocate: the socket is open to any process on the machine at any
    /// privilege level, the transfer length arrives in the command, and a request for
    /// two billion sectors used to be an allocation attempt rather than a refusal.
    ///
    /// Eight mebibytes because no initiator asks for more in one command - Windows caps
    /// its own maximum transfer far below it - and because a bound this far above normal
    /// traffic can be raised without anybody having measured normal traffic wrongly.
    /// ⚠️ Said plainly: it is a ceiling, not a measurement.
    /// </remarks>
    private const int LargestTransferBytes = 8 * 1024 * 1024;

    public override byte[] ReadSectors(long sectorIndex, int sectorCount)
    {
        // 🔴 THE COMMAND CAME OFF A SOCKET AND ITS NUMBERS ARE NOT PROMISES. Until
        // 2026-09-03 the multiplication below was int by int, so a large enough sector
        // count came back NEGATIVE and the allocation threw - on one of the library's
        // own threads, where an unhandled exception ends the process rather than the
        // request. The whole point of the device is to survive what is thrown at it.
        if (sectorCount <= 0 || sectorIndex < 0)
        {
            return [];
        }

        long wanted = (long)sectorCount * BytesPerSector;
        if (wanted > LargestTransferBytes)
        {
            return [];
        }

        // A new array for every read, by design. The library takes it as the response and
        // owns it from then on, at exactly the length answered, so there is no moment at
        // which a pooled buffer could be taken back. A read of 128 KiB or more lands on the
        // large object heap - Windows splits reads into commands of about 256 KiB - and that
        // was measured in W19 (R12, 2026-11-03): 43 to 55 us in this method alone against
        // about 15 us with the heap threshold raised, but through a real device the
        // difference disappeared in run to run spread of 111 to 272 MB/s. The threshold is
        // a setting for the whole process, so it stays at its default until a measurement
        // on a loaded machine shows a cost.
        var buffer = new byte[wanted];
        long offset = SectorAddress.OffsetOf(sectorIndex, BytesPerSector, _bytes.Length);

        // Past the real end reads as zeroes rather than throwing. A device that
        // reports more capacity than it has must answer for the sectors it claims.
        if (offset < _bytes.Length)
        {
            int available = (int)Math.Min(buffer.Length, _bytes.Length - offset);

            if (_cache?.TryRead(sectorIndex, buffer.AsSpan(0, available)) != true)
            {
                Array.Copy(_bytes, offset, buffer, 0, available);
            }
        }

        // ONE comparison against a field already in cache when nothing is armed, which
        // is what keeps this affordable on a path that runs tens of thousands of times
        // while an application copies a single file.
        // Counted here rather than at the target, so that an operation the fault REFUSED
        // is not counted as served: a refused write never reaches this method at all.
        Interlocked.Increment(ref _servedOperations);
        Interlocked.Add(ref _bytesRead, buffer.Length);
        _transfers.Passed(buffer.Length);

        if (_corrupting)
        {
            // No error, no sense data, no short read - the request succeeds in every
            // way a caller can observe and the bytes are simply not the ones that were
            // stored. That is the fault as the catalogue describes it, and it is why
            // the only evidence for it is a comparison of content.
            long altered = SectorCorruption.Apply(
                buffer, offset, _corruptionOffset, _corruptionLength);

            if (altered > 0)
            {
                // Only when something changed, so the counter measures corruption that
                // was SERVED rather than corruption that was armed. A range nobody reads
                // alters nothing, and a run has to be able to say so.
                Interlocked.Add(ref _alteredBytes, altered);
            }
        }

        return buffer;
    }

    public override void WriteSectors(long sectorIndex, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Same reasoning as the read: the address arrives in a command from a socket.
        // A negative index would pass the "past the end" test below and then throw
        // inside the copy, on a thread where throwing ends the process.
        if (sectorIndex < 0)
        {
            return;
        }

        long offset = SectorAddress.OffsetOf(sectorIndex, BytesPerSector, _bytes.Length);

        // Counted BEFORE the early return below, and that placement is deliberate. A
        // device lying about its capacity still SERVES the write - it accepts it and
        // reports success - so a run against one has to be able to see that the
        // application was writing, not conclude it never came near the device.
        Interlocked.Increment(ref _servedOperations);
        _transfers.Passed(data.Length);

        // Silently dropped past the real end, and silent is correct here. This is the
        // measured behaviour of a device that lies about its capacity: the application
        // is told the write succeeded and the bytes are gone. The register is the one that remembers it.
        int writable = (int)Math.Min(data.Length, _bytes.Length - offset);

        if (writable < data.Length)
        {
            _divergence.NotWritten(sectorIndex + (writable / BytesPerSector), data.AsSpan(writable));
        }

        // 🔴 ACKNOWLEDGED AND NOT WRITTEN, which is the whole of the fault. The bytes go
        // to the shadow, the sectors are marked, and the medium is untouched until a
        // flush request commits them or the period ends and drops them. The high water
        // mark below is NOT raised: it proves a write REACHED the medium, and this one
        // did not - raising it would forge the one piece of evidence the creation path
        // rests on. Served operations were counted above, because the write was served.
        //
        // One comparison against a field already in cache on a device without the fault,
        // which is the same price every other branch on this path pays.
        if (_withholding)
        {
            _cache!.Hold(sectorIndex, data);
            return;
        }

        // 🔴 A WRITE THAT CARRIED NO BYTES DID NOT REACH A SECTOR, and until 2026-09-03
        // it raised the mark anyway. Integer division rounds towards zero, so with
        // nothing written the arithmetic below reads (0 - 1) / 512 as 0 and records the
        // sector the command NAMED rather than one it filled. That number goes into the
        // machine readable report as proof the write reached the medium, so raising it
        // for an empty transfer is forging evidence - the exact failure the remarks on
        // that property warn about.
        if (writable <= 0)
        {
            return;
        }

        Array.Copy(data, 0, _bytes, offset, writable);

        // In this order: a period ending right now either finds these sectors no longer held, or marks
        // them just before the line below clears the mark.
        _cache?.Supersede(sectorIndex, writable);
        _divergence.Written(sectorIndex, writable);

        RaiseHighestSectorTo(sectorIndex + ((writable - 1) / BytesPerSector));
    }

    /// <summary>Raises the high water mark, safely against other writers.</summary>
    /// <remarks>
    /// 🔴 COMPARE AND SWAP RATHER THAN READ, COMPARE, WRITE. The three separate steps this
    /// replaces could interleave between two writers so that the higher sector was read,
    /// then overwritten by a lower one that had read the older value. The result
    /// understates the mark, which is the direction that matters: a run would report that
    /// its proving write never reached the device it had in fact reached.
    ///
    /// ⚠️ THE LIBRARY SERVES A TARGET'S COMMANDS ON ONE THREAD, read from the ISCSI 1.5.6
    /// code (ADR-58), so two writers need a library version that changes that. The swap
    /// stays because it costs nothing and this comment used to assume several threads.
    ///
    /// The loop gives up as soon as somebody else has already recorded something higher,
    /// because the mark only ever moves one way.
    /// </remarks>
    private void RaiseHighestSectorTo(long sector)
    {
        while (true)
        {
            long seen = Volatile.Read(ref _highestSectorWritten);

            if (sector <= seen)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _highestSectorWritten, sector, seen) == seen)
            {
                return;
            }
        }
    }
}
