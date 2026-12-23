using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// What the device remembers about bytes it was sent and does not hold. Every arm here is followed by the
/// write that puts the bytes back, because a register that only ever grows would accuse a working retry.
/// </summary>
public sealed class DivergenceRegisterTests
{
    private const int SectorBytes = 512;
    private const int Sectors = 16_384;

    private static (VirtualDisk Disk, VplScsiTarget Target) NewDevice()
    {
        var disk = new VirtualDisk(Sectors * SectorBytes, SectorBytes);
        var plan = new DeviceProperties { SizeBytes = Sectors * SectorBytes, SectorSize = SectorSizeKind.Native512, Removable = true };
        return (disk, new VplScsiTarget(disk, plan, "VPLTESTSERIAL01"));
    }

    private static byte[] Write10(uint sector) =>
        [0x2A, 0, (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector, 0, 0, 1, 0];

    private static byte[] Filled(int sectors, byte fill) => [.. Enumerable.Repeat(fill, sectors * SectorBytes)];

    private static SCSIStatusCodeName Send(VplScsiTarget target, byte[] command, byte[] data) =>
        target.ExecuteCommand(command, new LUNStructure(0), data, out _);

    [Fact]
    public void ARefusedWriteIsRememberedUntilTheSameSectorsAreWritten()
    {
        (VirtualDisk disk, VplScsiTarget target) = NewDevice();
        Assert.True(target.Arm(FaultKind.WriteError, FaultParameters.None));

        Assert.Equal(SCSIStatusCodeName.CheckCondition, Send(target, Write10(4095), Filled(2, 0x5A)));
        Assert.Equal([new DivergentSector(4095, 0), new DivergentSector(4096, 0)], disk.ReadDivergence().Sectors);

        target.Disarm();
        Send(target, Write10(4096), Filled(1, 0x5A));
        Assert.Equal([new DivergentSector(4095, 0)], disk.ReadDivergence().Sectors);

        Send(target, Write10(4095), Filled(1, 0x11));
        Assert.Empty(disk.ReadDivergence().Sectors);
    }

    [Fact]
    public void ARefusedWriteOfWhatTheMediumAlreadyHoldsIsNotADifference()
    {
        (VirtualDisk disk, VplScsiTarget target) = NewDevice();
        Send(target, Write10(7), Filled(1, 0x5A));
        Assert.True(target.Arm(FaultKind.WriteError, FaultParameters.None));

        byte[] almost = Filled(1, 0x5A);
        almost[300] = 0x5B;
        Send(target, Write10(7), almost);
        Assert.Equal([new DivergentSector(7, 300)], disk.ReadDivergence().Sectors);

        Send(target, Write10(7), Filled(1, 0x5A));
        Assert.Empty(disk.ReadDivergence().Sectors);
    }

    [Fact]
    public void WhatAWriteCacheLosesIsRememberedAndWhatItWasAskedToKeepIsNot()
    {
        (VirtualDisk disk, VplScsiTarget target) = NewDevice();
        Assert.True(target.TryPrepareWriteBackCache());
        Assert.True(target.Arm(FaultKind.UnflushedWriteCache, FaultParameters.None));

        Send(target, Write10(3), Filled(1, 0x11));
        Send(target, [0x35, 0, 0, 0, 0, 0, 0, 0, 0, 0], []);
        Send(target, Write10(5), Filled(2, 0x22));
        Assert.Empty(disk.ReadDivergence().Sectors);

        target.Disarm();

        Assert.Equal([new DivergentSector(5, 0), new DivergentSector(6, 0)], disk.ReadDivergence().Sectors);
    }

    /// <summary>The write that lands between the end of withholding and the loss of the cache is newer than the cache.</summary>
    [Fact]
    public void BytesTheMediumGotAfterTheCacheHeldOlderOnesAreNotLost()
    {
        var disk = new VirtualDisk(Sectors * SectorBytes, SectorBytes);
        Assert.True(disk.TryPrepareWriteBackCache());
        disk.SetWithholding(true);
        disk.WriteSectors(8, Filled(2, 0x11));
        disk.SetWithholding(false);

        disk.WriteSectors(8, Filled(1, 0x22));
        Assert.Equal(SectorBytes, disk.DropWriteBackCache());

        Assert.Equal([new DivergentSector(9, 0)], disk.ReadDivergence().Sectors);
        Assert.Equal(Filled(1, 0x22), disk.ReadSectors(8, 1));
    }

    /// <summary>A write the device was already holding back when the period ended goes into a cache nobody commits any more.</summary>
    [Fact]
    public void AWriteThatEnteredTheCacheAsThePeriodEndedIsLostToo()
    {
        var disk = new VirtualDisk(Sectors * SectorBytes, SectorBytes);
        Assert.True(disk.TryPrepareWriteBackCache());
        disk.SetWithholding(true);
        disk.DropWriteBackCache();
        disk.WriteSectors(8, Filled(1, 0x11));
        Assert.Empty(disk.ReadDivergence().Sectors);

        disk.SetWithholding(false);

        Assert.Equal([new DivergentSector(8, 0)], disk.ReadDivergence().Sectors);
    }

    /// <summary>
    /// One thread writes while another starts and ends periods of a lost write cache, as Windows and a run do.
    /// Whatever the order, a sector is on the list exactly when its last bytes are not on the medium.
    /// </summary>
    [Fact]
    public async Task TheListIsRightHoweverWritesAndTheEndOfAPeriodMeet()
    {
        const int Area = 16;
        (VirtualDisk disk, VplScsiTarget target) = NewDevice();
        Assert.True(target.TryPrepareWriteBackCache());
        var last = new byte[Area];
        using var stop = new CancellationTokenSource();

        Task writing = Task.Run(() =>
        {
            for (int turn = 0; !stop.IsCancellationRequested; turn++)
            {
                last[turn % Area] = (byte)((turn % 250) + 1);
                Send(target, Write10((uint)(turn % Area)), Filled(1, last[turn % Area]));
            }
        }, TestContext.Current.CancellationToken);

        for (int period = 0; period < 3_000; period++)
        {
            Assert.True(target.Arm(FaultKind.UnflushedWriteCache, FaultParameters.None));
            target.Disarm();
        }

        await stop.CancelAsync();
        await writing;

        Assert.Equal(
            Enumerable.Range(0, Area).Where(sector => disk.ReadSectors(sector, 1)[0] != last[sector]).Select(sector => new DivergentSector(sector, 0)),
            disk.ReadDivergence().Sectors);
    }

    [Fact]
    public void WritesPastTheRealEndAreRememberedUnlessTheyAreTheZerosAReadGives()
    {
        var disk = new VirtualDisk(Sectors * SectorBytes, SectorBytes);

        disk.WriteSectors(Sectors - 1, Filled(3, 0x5A));
        disk.WriteSectors(1L << 40, Filled(1, 0));
        Assert.Equal([new DivergentSector(Sectors, 0), new DivergentSector(Sectors + 1, 0)], disk.ReadDivergence().Sectors);

        disk.WriteSectors(Sectors, Filled(2, 0));
        Assert.Empty(disk.ReadDivergence().Sectors);
    }

    [Fact]
    public void MorePlacesThanCanBeRememberedIsSaidOutLoud()
    {
        var disk = new VirtualDisk(Sectors * SectorBytes, SectorBytes);
        byte[] one = Filled(1, 0x5A);

        for (long page = 1; page <= 4096; page++)
        {
            disk.WriteSectors(Sectors + (page * 4096), one);
        }

        Assert.True(disk.ReadDivergence().Complete);

        disk.WriteSectors(1L << 40, one);
        MediumDivergence read = disk.ReadDivergence();
        Assert.False(read.Complete);
        Assert.Equal(4096, read.Sectors.Count);
    }

    [Theory]
    [InlineData(new byte[] { 0x0A, 0xFF, 0x02, 0x03, 1, 0 }, 0x1F0203)]
    [InlineData(new byte[] { 0x2A, 0, 0xFF, 0x02, 0x03, 0x04, 0, 0, 1, 0 }, 0xFF020304)]
    [InlineData(new byte[] { 0xAA, 0, 0x01, 0x02, 0x03, 0x04, 0, 0, 0, 1, 0, 0 }, 0x01020304)]
    [InlineData(new byte[] { 0x8A, 0, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0, 0, 0, 1, 0, 0 }, 0x0102030405060708)]
    [InlineData(new byte[] { 0x28, 0, 0, 0, 0, 9, 0, 0, 1, 0 }, -1)]
    [InlineData(new byte[] { 0x2A, 0, 0, 0, 9 }, -1)]
    [InlineData(new byte[] { 0x8A, 0, 0, 0, 0, 0, 0, 0, 9 }, -1)]
    [InlineData(new byte[] { }, -1)]
    public void TheFirstSectorIsReadFromEveryWidthOfWrite(byte[] command, long expected) =>
        Assert.Equal(expected, ScsiAnswers.WriteAddress(command));

    /// <summary>A command from a stranger names an address no device has, or none at all.</summary>
    [Fact]
    public void ARefusedWriteWithNoUsableAddressIsRefusedAndNothingElse()
    {
        (VirtualDisk disk, VplScsiTarget target) = NewDevice();
        Assert.True(target.Arm(FaultKind.WriteError, FaultParameters.None));

        Assert.Equal(SCSIStatusCodeName.CheckCondition, Send(target, [0x2A, 0, 0], Filled(1, 0x5A)));
        Assert.Equal(SCSIStatusCodeName.CheckCondition, Send(target, [0x8A, 0, .. Filled(1, 0xFF)[..14]], Filled(1, 0x5A)));

        Assert.Empty(disk.ReadDivergence().Sectors);
    }
}
