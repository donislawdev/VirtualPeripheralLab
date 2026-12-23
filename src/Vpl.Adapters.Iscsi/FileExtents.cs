using System.Buffers.Binary;
using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>Where the clusters of a volume lie on its device.</summary>
/// <param name="FirstClusterByte">Where cluster zero begins, counted from the start of the device.</param>
/// <param name="ClusterBytes">How many bytes a cluster holds.</param>
/// <param name="SectorBytes">The size of a sector of the device.</param>
internal readonly record struct ClusterPlacement(long FirstClusterByte, long ClusterBytes, int SectorBytes)
{
    /// <summary>The highest cluster whose place can be counted in bytes at all.</summary>
    public long HighestCluster => (long.MaxValue - FirstClusterByte) / ClusterBytes;

    /// <summary>The same clusters, in sectors of the device.</summary>
    public SectorRun SectorsOf(long firstCluster, long clusters) => new(
        firstCluster < 0 ? SectorRun.Nowhere : (FirstClusterByte + (firstCluster * ClusterBytes)) / SectorBytes,
        clusters * ClusterBytes / SectorBytes);
}

/// <summary>Puts together where one file lies, from the answers Windows gives in pieces.</summary>
/// <remarks>
/// The answer is RETRIEVAL_POINTERS_BUFFER as documented: a count, the first cluster of the file it speaks
/// about, then for each piece the cluster of the file where the next piece begins and the cluster of the
/// volume where this one lies.
/// </remarks>
internal sealed class FileExtents(ClusterPlacement placement)
{
    /// <summary>Where the pieces begin, after the count, its padding and the first cluster.</summary>
    internal const int HeaderBytes = 16;

    /// <summary>One piece: two numbers of eight bytes.</summary>
    internal const int PieceBytes = 16;

    private readonly List<SectorRun> runs = [];

    /// <summary>The cluster of the file the next question should start from.</summary>
    public long NextCluster { get; private set; }

    /// <summary>Takes one answer in, and says whether it brought anything new.</summary>
    /// <remarks>An answer that goes nowhere is refused, so a caller asking until the last piece always stops.</remarks>
    public bool Take(ReadOnlySpan<byte> answer)
    {
        if (answer.Length < HeaderBytes)
        {
            return false;
        }

        long from = NextCluster;
        int pieces = Math.Clamp(
            BinaryPrimitives.ReadInt32LittleEndian(answer), 0, (answer.Length - HeaderBytes) / PieceBytes);

        for (int index = 0; index < pieces; index++)
        {
            ReadOnlySpan<byte> piece = answer.Slice(HeaderBytes + (index * PieceBytes), PieceBytes);
            long next = BinaryPrimitives.ReadInt64LittleEndian(piece);
            long onVolume = BinaryPrimitives.ReadInt64LittleEndian(piece[sizeof(long)..]);

            // Windows answers from what the volume says about itself, and this volume may be damaged.
            if (next <= NextCluster || Math.Max(next, onVolume) > placement.HighestCluster)
            {
                break;
            }

            Add(placement.SectorsOf(onVolume, next - NextCluster));
            NextCluster = next;
        }

        return NextCluster > from;
    }

    /// <summary>The pieces that hold the first <paramref name="size"/> bytes of the file, in order.</summary>
    /// <remarks>
    /// 🔴 CUT AT THE END OF THE FILE. A file still open can hold clusters taken ahead for writing that never
    /// came, and Windows gives them back when it closes. Left in, the same file would look moved afterwards.
    /// </remarks>
    public IReadOnlyList<SectorRun> Covering(long size)
    {
        long left = (size + placement.SectorBytes - 1) / placement.SectorBytes;
        var covering = new List<SectorRun>(runs.Count);

        foreach (SectorRun run in runs)
        {
            if (left <= 0)
            {
                break;
            }

            covering.Add(run with { Count = Math.Min(run.Count, left) });
            left -= run.Count;
        }

        return covering;
    }

    /// <remarks>Two pieces that touch become one, because Windows may report the same place split another way next time.</remarks>
    private void Add(SectorRun run)
    {
        if (runs.Count > 0 && runs[^1] is var last && last.First != SectorRun.Nowhere
            && run.First == last.First + last.Count)
        {
            runs[^1] = last with { Count = last.Count + run.Count };
            return;
        }

        runs.Add(run);
    }
}
