using ISCSI.Server;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// What an armed write cache does to the commands arriving at the device: which writes
/// it withholds, what a flush request commits, what the end of the period loses.
/// </summary>
/// <remarks>
/// 🔴 THE MEDIUM IS THE INSTRUMENT. Every assertion here reads the medium back through
/// the same READ(10) the initiator would send, because the fault's whole finding is what
/// the medium holds - not what a counter says it should. The counters are asserted
/// beside the bytes, never instead of them.
///
/// Reachable without a device for the reason LatencyTargetTests gives: this assembly
/// sees the adapter's internals, so the hot path can be driven with command bytes.
/// </remarks>
public sealed class UnflushedWriteCacheTargetTests
{
    private const string Serial = "VPLTESTSERIAL01";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private static VplScsiTarget NewTarget(bool advertisesWriteCache = false)
    {
        var disk = new VirtualDisk(DiskBytes, SectorBytes);
        var target = new VplScsiTarget(
            disk,
            new DeviceProperties
            {
                SizeBytes = DiskBytes,
                SectorSize = SectorSizeKind.Native512,
                Removable = true,
                AdvertisesWriteCache = advertisesWriteCache,
            },
            Serial);

        return target;
    }

    /// <summary>Arms the fault the way the executor does: cache prepared, schedule of one.</summary>
    private static void ArmWithholding(VplScsiTarget target)
    {
        Assert.True(target.TryPrepareWriteBackCache());
        Assert.True(target.LoadSchedule(FaultSchedule.Of(
            [new FaultScheduleEntry(0, FaultKind.UnflushedWriteCache, FaultParameters.None)])));
    }

    /// <summary>WRITE(10) of one block at the given sector.</summary>
    private static byte[] WriteOneBlock(uint sector, bool forceUnitAccess = false) =>
    [
        0x2A, forceUnitAccess ? (byte)0x08 : (byte)0,
        (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
        0, 0, 1, 0,
    ];

    /// <summary>READ(10) of one block at the given sector.</summary>
    private static byte[] ReadOneBlock(uint sector) =>
    [
        0x28, 0,
        (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
        0, 0, 1, 0,
    ];

    /// <summary>SYNCHRONIZE CACHE(10), the flush request Windows sends.</summary>
    private static byte[] SynchronizeCache() => [0x35, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>MODE SENSE(6) for the caching page, as Windows asks it at login.</summary>
    private static byte[] ModeSenseCachingPage() => [0x1A, 0x00, 0x08, 0x00, 0xFF, 0x00];

    private static byte[] Sector(byte fill)
    {
        var data = new byte[SectorBytes];
        Array.Fill(data, fill);
        return data;
    }

    private static SCSIStatusCodeName Send(VplScsiTarget target, byte[] command, byte[]? data = null) =>
        target.ExecuteCommand(command, new LUNStructure(0), data ?? [], out _);

    private static byte[] ReadBack(VplScsiTarget target, uint sector)
    {
        SCSIStatusCodeName status = target.ExecuteCommand(
            ReadOneBlock(sector), new LUNStructure(0), [], out byte[] response);

        Assert.Equal(SCSIStatusCodeName.Good, status);
        return response;
    }

    /// <summary>A withheld write is acknowledged and the medium does not have it.</summary>
    [Fact]
    public void AnArmedCacheAcknowledgesAWriteAndKeepsItOffTheMedium()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);

        SCSIStatusCodeName status = Send(target, WriteOneBlock(7), Sector(0x5A));

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.Equal(Sector(0x00), ReadBack(target, 7));
        Assert.Equal(SectorBytes, target.UnflushedBytes);
        Assert.Equal(0, target.FlushedBytes);
        Assert.Equal(0, target.FlushRequests);
    }

    /// <summary>
    /// 🔴 A FLUSH REQUEST BRINGS THE WITHHELD BYTES TO THE MEDIUM, and that is the fault.
    /// </summary>
    /// <remarks>
    /// The 2026-08-17 probe answered this command with success and did nothing, which
    /// proves a target can lie and is not the catalogue's fault. The mutation that
    /// proves this test is exactly that: a flush branch that counts and commits nothing.
    /// </remarks>
    [Fact]
    public void AFlushRequestCommitsTheCacheToTheMedium()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);
        Send(target, WriteOneBlock(7), Sector(0x5A));

        SCSIStatusCodeName status = Send(target, SynchronizeCache());

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.Equal(Sector(0x5A), ReadBack(target, 7));
        Assert.Equal(0, target.UnflushedBytes);
        Assert.Equal(SectorBytes, target.FlushedBytes);
        Assert.Equal(1, target.FlushRequests);
    }

    /// <summary>
    /// 🔴 A SECOND FAULT ENDS THE PERIOD AND THE CACHE IS LOST - nothing of it reaches the
    /// medium, and the loss stays counted.
    /// </summary>
    /// <remarks>
    /// The assertion on UnflushedBytes after the drop is the one that pins the port's
    /// definition: held plus dropped. A gauge of the cache alone would read zero here
    /// and a run reading it before the release would report no loss for a step that
    /// lost everything.
    /// </remarks>
    [Fact]
    public void SwitchingToAnotherFaultDropsTheCacheWithoutCommittingIt()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);
        Send(target, WriteOneBlock(7), Sector(0x5A));

        Assert.True(target.Arm(FaultKind.WriteError, FaultParameters.None));

        Assert.Equal(Sector(0x00), ReadBack(target, 7));
        Assert.Equal(SectorBytes, target.UnflushedBytes);
        Assert.Equal(0, target.FlushedBytes);
    }

    /// <summary>Disarming at teardown is the medium going away: the cache is lost.</summary>
    [Fact]
    public void DisarmingDropsTheCache()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);
        Send(target, WriteOneBlock(7), Sector(0x5A));

        target.Disarm();

        Assert.Equal(Sector(0x00), ReadBack(target, 7));
        Assert.Equal(SectorBytes, target.UnflushedBytes);
    }

    /// <summary>
    /// After the period ends a write goes to the medium, and a flush request is no longer
    /// counted as the fault's.
    /// </summary>
    /// <remarks>
    /// The order inside Arm is what this pins: the flag goes down before the cache is
    /// dropped, so a write arriving after the switch lands on the medium rather than in
    /// a cache about to be forgotten.
    /// </remarks>
    [Fact]
    public void AfterThePeriodEndsWritesReachTheMediumAgain()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);
        target.Disarm();

        Send(target, WriteOneBlock(9), Sector(0x5A));
        Send(target, SynchronizeCache());

        Assert.Equal(Sector(0x5A), ReadBack(target, 9));
        Assert.Equal(0, target.FlushRequests);
    }

    /// <summary>A write carrying the force unit access bit is on the medium when it is answered.</summary>
    [Fact]
    public void AForcedUnitAccessWriteIsCommittedBeforeItIsAnswered()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);
        Send(target, WriteOneBlock(3), Sector(0x11));

        SCSIStatusCodeName status = Send(target, WriteOneBlock(5, forceUnitAccess: true), Sector(0x22));

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.Equal(Sector(0x22), ReadBack(target, 5));

        // The commit takes the rest of the cache with it, as a real device may, and it
        // is a commit rather than a flush request: nobody sent SYNCHRONIZE CACHE.
        Assert.Equal(Sector(0x11), ReadBack(target, 3));
        Assert.Equal(0, target.UnflushedBytes);
        Assert.Equal(0, target.FlushRequests);
    }

    /// <summary>Withheld writes move the byte counter a trigger is keyed to.</summary>
    /// <remarks>
    /// ADR-47 counts what the device accepted, and a device withholding durability
    /// accepted the write. A cache that hid writes from the counter would leave a
    /// bytesWritten step after this fault waiting for bytes that never count.
    /// </remarks>
    [Fact]
    public void WithheldWritesStillCountTowardsTheByteCounter()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);

        Send(target, WriteOneBlock(1), Sector(0x5A));
        Send(target, WriteOneBlock(2), Sector(0x5A));

        Assert.Equal(2 * SectorBytes, target.MediumBytesWritten);
    }

    /// <summary>A sector written twice is one sector the medium lacks, not two.</summary>
    [Fact]
    public void RewritingASectorDoesNotDoubleTheUnflushedCount()
    {
        VplScsiTarget target = NewTarget();
        ArmWithholding(target);

        Send(target, WriteOneBlock(4), Sector(0x11));
        Send(target, WriteOneBlock(4), Sector(0x22));

        Assert.Equal(SectorBytes, target.UnflushedBytes);

        Send(target, SynchronizeCache());

        // The newer bytes win, which is what a cache is for.
        Assert.Equal(Sector(0x22), ReadBack(target, 4));
    }

    /// <summary>
    /// A device with no fault writes through, commits nothing on a flush and counts
    /// nothing - the negative control for the whole file.
    /// </summary>
    [Fact]
    public void ADeviceWithNoFaultWritesStraightToTheMedium()
    {
        VplScsiTarget target = NewTarget();

        Send(target, WriteOneBlock(7), Sector(0x5A));
        Send(target, SynchronizeCache());

        Assert.Equal(Sector(0x5A), ReadBack(target, 7));
        Assert.Equal(0, target.UnflushedBytes);
        Assert.Equal(0, target.FlushedBytes);
        Assert.Equal(0, target.FlushRequests);
    }

    /// <summary>A plan advertising the cache sets the bit in the caching page it answers.</summary>
    /// <remarks>
    /// Measured 2026-09-22: this bit is the difference between a flush request arriving
    /// and never arriving. Asserted on the answer's bytes, because the plan property and
    /// the bit are two places and only the bytes reach Windows.
    /// </remarks>
    [Fact]
    public void AnAdvertisingDeviceSetsTheWriteCacheBitInModeSense()
    {
        VplScsiTarget advertising = NewTarget(advertisesWriteCache: true);
        VplScsiTarget silent = NewTarget(advertisesWriteCache: false);

        SCSIStatusCodeName status = advertising.ExecuteCommand(
            ModeSenseCachingPage(), new LUNStructure(0), [], out byte[] advertised);
        silent.ExecuteCommand(ModeSenseCachingPage(), new LUNStructure(0), [], out byte[] unadvertised);

        Assert.Equal(SCSIStatusCodeName.Good, status);
        Assert.NotEqual(unadvertised, advertised);

        // Byte 2 of the caching page, which follows the four byte header and the eight
        // byte block descriptor: bit 2 is the one and only difference.
        Assert.Equal(unadvertised[14] | 0x04, advertised[14]);
        Assert.Equal(unadvertised.Length, advertised.Length);
    }

    /// <summary>Arming before the cache exists is refused loudly rather than failing on the first write.</summary>
    [Fact]
    public void ArmingWithoutAPreparedCacheThrowsRatherThanFailingLater()
    {
        VplScsiTarget target = NewTarget();

        Assert.Throws<InvalidOperationException>(
            () => target.Arm(FaultKind.UnflushedWriteCache, FaultParameters.None));
    }
}
