using System.Buffers.Binary;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>Where a file lies, put together from the answers Windows gives in pieces.</summary>
public sealed class FileExtentsTests
{
    /// <summary>Clusters of eight sectors, the first of them at sector 100.</summary>
    private static readonly ClusterPlacement Placement = new(100 * 512, 4096, 512);

    /// <summary>One answer as Windows lays it out: for each piece, where the next one begins in the file, and where this one lies.</summary>
    internal static byte[] Answer(long startsAt, params (long Next, long OnVolume)[] pieces)
    {
        var answer = new byte[FileExtents.HeaderBytes + (pieces.Length * FileExtents.PieceBytes)];
        BinaryPrimitives.WriteInt32LittleEndian(answer, pieces.Length);
        BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(8), startsAt);

        for (int index = 0; index < pieces.Length; index++)
        {
            int at = FileExtents.HeaderBytes + (index * FileExtents.PieceBytes);
            BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(at), pieces[index].Next);
            BinaryPrimitives.WriteInt64LittleEndian(answer.AsSpan(at + 8), pieces[index].OnVolume);
        }

        return answer;
    }

    private static IReadOnlyList<SectorRun> RunsOf(long size, params byte[][] answers)
    {
        var extents = new FileExtents(Placement);
        Assert.All(answers, answer => Assert.True(extents.Take(answer)));
        return extents.Covering(size);
    }

    [Fact]
    public void APieceIsTheSectorsOfTheDeviceItsClustersStandOn() =>
        Assert.Equal([new SectorRun(100 + (5 * 8), 2 * 8)], RunsOf(8192, Answer(0, (2, 5))));

    /// <summary>A file with more pieces than one answer holds goes on where the last answer stopped.</summary>
    [Fact]
    public void ManyAnswersMakeOneFile() =>
        Assert.Equal(
            [new SectorRun(100 + (5 * 8), 16), new SectorRun(100 + (50 * 8), 8)],
            RunsOf(3 * 4096, Answer(0, (2, 5)), Answer(2, (3, 50))));

    /// <summary>
    /// 🔴 A file still open can hold clusters taken ahead for writing that never came. Kept in the map, the
    /// same file would look moved once Windows gave them back.
    /// </summary>
    [Fact]
    public void WhatLiesPastTheEndOfTheFileIsNotThere()
    {
        Assert.Equal([new SectorRun(140, 3)], RunsOf(1025, Answer(0, (2, 5), (9, 50))));
        Assert.Empty(RunsOf(0, Answer(0, (2, 5))));
    }

    /// <summary>The same place told in one piece or in two is the same map.</summary>
    [Fact]
    public void PiecesThatTouchAreOnePiece() =>
        Assert.Equal(RunsOf(4 * 4096, Answer(0, (4, 5))), RunsOf(4 * 4096, Answer(0, (1, 5), (3, 6), (4, 8))));

    /// <summary>A hole in a sparse file has no place, and is never joined to a neighbour as if it had one.</summary>
    [Fact]
    public void AHoleLiesNowhere() =>
        Assert.Equal(
            [new SectorRun(140, 8), new SectorRun(SectorRun.Nowhere, 8), new SectorRun(148, 8)],
            RunsOf(3 * 4096, Answer(0, (1, 5), (2, -1), (3, 6))));

    /// <summary>A caller asks until there is nothing new, so an answer that goes nowhere has to say so.</summary>
    [Fact]
    public void AnAnswerThatGoesNowhereIsRefused()
    {
        var extents = new FileExtents(Placement);

        Assert.False(extents.Take([]));
        Assert.False(extents.Take(new byte[FileExtents.HeaderBytes - 1]));
        Assert.False(extents.Take(Answer(0)));
        Assert.True(extents.Take(Answer(0, (2, 5))));
        Assert.False(extents.Take(Answer(0, (2, 5))), "The same answer twice would be asked for forever.");
        Assert.False(extents.Take(Answer(2, (1, 9))), "A file cannot go backwards.");
        Assert.False(extents.Take(Answer(2, (long.MaxValue, 9))), "No device is that long.");
        Assert.False(extents.Take(Answer(2, (3, long.MaxValue))), "No device is that long.");
        Assert.Equal(2, extents.NextCluster);
    }

    /// <summary>The count is Windows' word, and the answer may hold less than it says.</summary>
    [Fact]
    public void ACountLargerThanTheAnswerReadsWhatIsThere()
    {
        byte[] answer = Answer(0, (2, 5));
        BinaryPrimitives.WriteInt32LittleEndian(answer, int.MaxValue);

        Assert.Equal([new SectorRun(140, 16)], RunsOf(8192, answer));
    }
}
