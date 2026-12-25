using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>The memory of finished transfers is given back once in a while, not after every operation and not never.</summary>
public sealed class TransferMemoryTests
{
    private const int Transfer = 256 * 1024;
    private const int TransfersBetween = (int)(TransferMemory.BytesBetween / Transfer);

    [Fact]
    public void ItIsGivenBackOnceForEachStretchOfData()
    {
        int collected = 0;
        var memory = new TransferMemory(() => collected++);

        Pass(memory, TransfersBetween - 1);
        Assert.Equal(0, collected);

        Pass(memory, 1);
        Assert.Equal(1, collected);

        Pass(memory, 3 * TransfersBetween);
        Assert.Equal(4, collected);
    }

    [Fact]
    public void ManyAtOnceDoNotAskMoreThanOneAtATime()
    {
        int collected = 0;
        var memory = new TransferMemory(() => Interlocked.Increment(ref collected));

        Parallel.For(0, 10 * TransfersBetween, _ => memory.Passed(Transfer));

        // What passed while the count was being taken down is not counted, so at most ten and never none.
        Assert.InRange(collected, 1, 10);
    }

    [Fact]
    public void ADeviceTurnsItsOwnTransfersIntoFreeMemory()
    {
        // Real writes and reads through the disk: without the collection this keeps more than half a gigabyte.
        var disk = new VirtualDisk(16 * 1024 * 1024, 512);
        int before = GC.CollectionCount(GC.MaxGeneration);

        for (int i = 0; i < 2 * TransfersBetween; i++)
        {
            disk.WriteSectors(0, new byte[Transfer]);
            Assert.Equal(Transfer, disk.ReadSectors(0, Transfer / 512).Length);
        }

        Assert.True(GC.CollectionCount(GC.MaxGeneration) > before, "Nothing was collected after 256 MB of transfers.");
    }

    private static void Pass(TransferMemory memory, int times)
    {
        for (int i = 0; i < times; i++)
        {
            memory.Passed(Transfer);
        }
    }
}
