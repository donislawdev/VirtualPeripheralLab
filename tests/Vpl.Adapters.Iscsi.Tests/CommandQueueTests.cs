using System.Collections.Concurrent;
using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>Every command is answered, also the ones a release finds waiting.</summary>
public sealed class CommandQueueTests
{
    private const long DiskBytes = 1024 * 1024;

    private static readonly byte[] Write = [0x2A, 0, 0, 0, 0, 0, 0, 0, 1, 0];

    private readonly VplScsiTarget _device = new(
        new VirtualDisk(DiskBytes, 512),
        new DeviceProperties { SizeBytes = DiskBytes, SectorSize = SectorSizeKind.Native512, Removable = true },
        "VPLTESTSERIAL01");

    private readonly BlockingCollection<SCSIStatusCodeName> _answers = [];

    /// <summary>A slow device would otherwise be released only after it has done all it was asked.</summary>
    [Fact]
    public void WhatStillWaitsAtTheReleaseIsAnsweredAndNotCarriedOut()
    {
        CommandQueue queue = NewQueue();
        Ask(queue);
        Ask(queue);
        queue.Close();
        queue.Start(ItCannotBeAnswered);

        Assert.Equal(SCSIStatusCodeName.Busy, NextAnswer());
        Assert.Equal(SCSIStatusCodeName.Busy, NextAnswer());
        Assert.Equal(0, _device.MediumBytesWritten);
    }

    [Fact]
    public void WhatComesAfterTheReleaseIsAnsweredToo()
    {
        CommandQueue queue = NewQueue();
        queue.Start(ItCannotBeAnswered);
        Ask(queue);
        Assert.Equal(SCSIStatusCodeName.Good, NextAnswer());

        queue.Close();
        Ask(queue);

        Assert.Equal(SCSIStatusCodeName.Busy, NextAnswer());
        Assert.Equal(512, _device.MediumBytesWritten);
    }

    private static void ItCannotBeAnswered(object? connection, Exception failure) => Assert.Fail(failure.ToString());

    private CommandQueue NewQueue() => new(new PullableTarget(_device, _device.Presence));

    private void Ask(CommandQueue queue) =>
        ((SCSITargetInterface)queue).QueueCommand(Write, new LUNStructure(0), new byte[512], new object(), (status, _, _) => _answers.Add(status));

    private SCSIStatusCodeName NextAnswer()
    {
        Assert.True(_answers.TryTake(out SCSIStatusCodeName answer, TimeSpan.FromSeconds(10)), "Nobody answered.");
        return answer;
    }
}
