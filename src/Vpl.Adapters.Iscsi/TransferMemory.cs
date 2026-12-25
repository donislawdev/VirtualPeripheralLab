namespace Vpl.Adapters.Iscsi;

/// <summary>Gives the memory of finished reads and writes back, so that the program takes about as much as its device.</summary>
/// <remarks>
/// Every read and write leaves its buffers behind, most of them large objects. .NET collects those the later the more
/// large objects are in use, and the whole device is one. Measured 2026-12-25 on Windows Server 2025 with a 512 MB
/// device: 1.4 GB after 1 GB of writes, and 1.8 GB in the window after five minutes of steady saving, all of it garbage
/// (the same 3 GB of writes passed under a hard limit of 1.4 GB). Nobody should have to wonder whether that is a leak.
///
/// In the background, so that the operation which happens to be the one does not wait for it.
/// </remarks>
internal sealed class TransferMemory
{
    /// <summary>How much passes between two collections.</summary>
    internal const long BytesBetween = 64L * 1024 * 1024;

    private readonly Action _collect;
    private long _passed;

    public TransferMemory()
        : this(static () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false))
    {
    }

    internal TransferMemory(Action collect) => _collect = collect;

    /// <summary>Counts a finished read or write.</summary>
    /// <param name="bytes">How many bytes it carried.</param>
    public void Passed(int bytes)
    {
        // The one operation that crosses the line takes the count down, however many run at once.
        if (Interlocked.Add(ref _passed, bytes) >= BytesBetween && Interlocked.Exchange(ref _passed, 0) >= BytesBetween)
        {
            _collect();
        }
    }
}
