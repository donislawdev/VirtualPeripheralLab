using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Holds the two core rules creating a device stands on: what a scenario has to say
/// before a device can be built, and what has to be written over once it is.
/// </summary>
public sealed class DeviceCreationTests
{
    [Fact]
    public void MissingForCreation_NamesEveryPropertyADeviceCannotExistWithout()
    {
        // A wire has no way to carry "unknown". The removable bit is one bit, capacity
        // is one number, and a sector size decides how every write lines up.
        var silent = new DeviceProperties();

        Assert.Equal(
            ["sizeBytes", "sectorSize", "removable"],
            silent.MissingForCreation);
    }

    [Fact]
    public void MissingForCreation_IsEmptyOnceTheScenarioSaysEnough()
    {
        // The control. Without it, a list that always named everything would pass the
        // test above and block every device anybody ever tried to create.
        var stated = new DeviceProperties
        {
            SizeBytes = 64L * 1024 * 1024,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        };

        Assert.Empty(stated.MissingForCreation);
    }

    [Fact]
    public void MissingForCreation_DoesNotDemandAFileSystem()
    {
        // Deliberate and worth pinning down. Nothing in this slice creates a file
        // system, so its absence blocks nothing - and a later session adding it to the
        // required list would refuse scenarios that are perfectly creatable.
        var noFileSystem = new DeviceProperties
        {
            SizeBytes = 1024,
            SectorSize = SectorSizeKind.Native512,
            Removable = false,
        };

        Assert.DoesNotContain("fileSystem", noFileSystem.MissingForCreation);
        Assert.Contains("fileSystem", noFileSystem.UnspecifiedProperties);
    }

    /// <summary>
    /// Removability specifically, with everything else already stated.
    /// </summary>
    /// <remarks>
    /// Its own test because it is the property a device cannot fake and the one a
    /// wrong guess damages most. The whole product is about removable media, and a
    /// device created as a fixed disk silently changes how write caching behaves,
    /// which silently changes what the unflushed-write-cache fault proves. A list that
    /// stopped naming it would still look right in every other test here.
    /// </remarks>
    [Fact]
    public void MissingForCreation_StillDemandsRemovabilityWhenEverythingElseIsStated()
    {
        var allButRemovable = new DeviceProperties
        {
            SizeBytes = 64L * 1024 * 1024,
            SectorSize = SectorSizeKind.Native512,
            FileSystem = "exFAT",
            VolumeLabel = "TEST",
        };

        Assert.Equal(["removable"], allButRemovable.MissingForCreation);
    }

    [Fact]
    public void MissingForCreation_AndUnspecified_AreNotTheSameList()
    {
        // Reading a contract stays permissive and acting on it needs more. Collapsing
        // these two would either invent mandatory fields the format does not have, or
        // let a device be built out of blanks.
        var partial = new DeviceProperties { SizeBytes = 1024 };

        Assert.NotEqual(partial.UnspecifiedProperties, partial.MissingForCreation);
    }

    [Fact]
    public void RangesToClear_CoversBothEndsOfTheDevice()
    {
        // The master boot record and the primary table at the front, the backup table
        // at the back. Measured: without a write the device shows as an MBR disk with
        // a partition already on it.
        const long Size = 64L * 1024 * 1024;

        IReadOnlyList<(long Offset, long Length)> ranges = DeviceLayout.RangesToClear(Size);

        Assert.Equal(2, ranges.Count);
        Assert.Equal(0, ranges[0].Offset);
        Assert.Equal(Size - DeviceLayout.ClearedBytesAtEachEnd, ranges[1].Offset);
    }

    [Fact]
    public void RangesToClear_OnASmallDeviceClearsItWholeRatherThanOverlapping()
    {
        // Two overlapping ranges would write the middle twice, and on a device with an
        // injected write fault that is two chances to fail where the scenario asked
        // for one.
        IReadOnlyList<(long Offset, long Length)> ranges = DeviceLayout.RangesToClear(512 * 1024);

        (long offset, long length) = Assert.Single(ranges);
        Assert.Equal(0, offset);
        Assert.Equal(512 * 1024, length);
    }

    [Fact]
    public void RangesToClearAfterPartitioning_LeavesTheFrontAlone()
    {
        // 🔴 The front carries the partition table this slice writes. Clearing it
        // would erase the very thing creation produced - and the clearing existed to
        // remove a REMEMBERED layout, which a device with a real record has none of.
        const long Size = 64L * 1024 * 1024;

        IReadOnlyList<(long Offset, long Length)> ranges =
            DeviceLayout.RangesToClearAfterPartitioning(Size, false);

        (long offset, long length) = Assert.Single(ranges);
        Assert.Equal(Size - DeviceLayout.ClearedBytesAtEachEnd, offset);
        Assert.Equal(DeviceLayout.ClearedBytesAtEachEnd, length);
    }

    [Fact]
    public void RangesToClearAfterPartitioning_StillReachesTheFarEndOfTheDevice()
    {
        // The tail is not tidiness. It is the only remaining write that reaches the
        // far end, which is what proves the write LANDED rather than that the call
        // returned - the distinction a whole probe run was spent on.
        const long Size = 64L * 1024 * 1024;

        IReadOnlyList<(long Offset, long Length)> ranges =
            DeviceLayout.RangesToClearAfterPartitioning(Size, false);

        (long offset, long length) = ranges[0];
        Assert.Equal(Size, offset + length);
    }

    [Fact]
    public void RangesToClearAfterPartitioning_ClearsNothingWhenAFileSystemIsComing()
    {
        // 🔴 Measured 2026-08-23: once a file system exists the volume is mounted and
        // Windows refuses a raw write into the space it covers. The first live run
        // through that path reported "writing to the device failed" for exactly this.
        //
        // Nothing is lost. Clearing exists to prove the write landed, and creating a
        // file system writes far more, far further in, than zeroing the tail did.
        const long Size = 64L * 1024 * 1024;

        Assert.Empty(DeviceLayout.RangesToClearAfterPartitioning(Size, true));

        // The negative half of the same pair: a device with no file system still gets
        // its tail cleared, so this is a condition rather than a switch that is always
        // off.
        Assert.NotEmpty(DeviceLayout.RangesToClearAfterPartitioning(Size, false));
    }

    [Fact]
    public void WillCarryAFileSystem_TreatsRawAndSilenceAlike()
    {
        // RAW is in the format's closed vocabulary and means unformatted, so it counts
        // as no file system just as silence does - ADR-27.
        Assert.False(new DeviceProperties { FileSystem = null }.WillCarryAFileSystem);
        Assert.False(new DeviceProperties { FileSystem = "RAW" }.WillCarryAFileSystem);
        Assert.True(new DeviceProperties { FileSystem = "exFAT" }.WillCarryAFileSystem);
    }

    [Fact]
    public void RangesToClearAfterPartitioning_ClearsNothingOnADeviceTooSmallToHaveTwoEnds()
    {
        // On a device this small the partition table occupies the only end there is,
        // so anything cleared would be the record itself.
        Assert.Empty(DeviceLayout.RangesToClearAfterPartitioning(512 * 1024, false));
    }

    [Fact]
    public void RangesToClear_NeverProducesRangesPastTheEndOfTheDevice()
    {
        // The arithmetic that would fail here writes past the device on every size
        // between one and two mebibytes, and a virtual device answers that write
        // without complaining.
        foreach (long size in new long[] { 1, 4096, 1024 * 1024, (1024 * 1024) + 1, 3 * 1024 * 1024 })
        {
            foreach ((long offset, long length) in DeviceLayout.RangesToClear(size))
            {
                Assert.True(offset >= 0, $"Negative offset for a device of {size} bytes.");
                Assert.True(
                    offset + length <= size,
                    $"A range runs {offset + length - size} bytes past the end of a {size} byte device.");
            }
        }
    }

    [Fact]
    public void RangesToClear_OnNothingClearsNothing()
    {
        Assert.Empty(DeviceLayout.RangesToClear(0));
    }

    [Fact]
    public void SilentCorruptionRange_IsTheLastWholeSector()
    {
        const long Size = 16L * 1024 * 1024;

        (long Offset, long Length) where = Assert.NotNull(
            DeviceLayout.SilentCorruptionRange(Size, 512));

        Assert.Equal(Size - 512, where.Offset);
        Assert.Equal(512, where.Length);
    }

    /// <summary>
    /// The range is inside the tail a fresh device already clears, checked rather than
    /// assumed.
    /// </summary>
    /// <remarks>
    /// 🔴 THE TWO ARE DECIDED IN DIFFERENT PLACES AND HAVE TO AGREE. The proof writes a
    /// pattern into this range and reads it back, and a raw write only lands where the
    /// device has no mounted volume over it. If the corruption range ever drifted
    /// outside the cleared tail, the proof would fail for a reason that has nothing to
    /// do with the fault - and would be reported as the fault not working.
    /// </remarks>
    [Fact]
    public void SilentCorruptionRange_SitsInsideTheTailThatCreationAlreadyClears()
    {
        const long Size = 16L * 1024 * 1024;

        (long Offset, long Length) where = Assert.NotNull(
            DeviceLayout.SilentCorruptionRange(Size, 512));

        (long tailOffset, long tailLength) = Assert.Single(
            DeviceLayout.RangesToClearAfterPartitioning(Size, willCarryAFileSystem: false));

        Assert.True(
            where.Offset >= tailOffset && where.Offset + where.Length <= tailOffset + tailLength,
            $"The corruption range {where.Offset}+{where.Length} falls outside the cleared "
            + $"tail {tailOffset}+{tailLength}, so the proving write could not reach it.");
    }

    [Fact]
    public void SilentCorruptionRange_IsCountedInWholeSectorsRatherThanBytes()
    {
        // A device whose size is not a whole number of sectors still gets a range that
        // ends on a sector boundary. An unbuffered read is refused outright otherwise,
        // and the refusal reads as "the verifying path does not work".
        (long Offset, long Length) where = Assert.NotNull(
            DeviceLayout.SilentCorruptionRange(sizeBytes: 1000, sectorBytes: 512));

        Assert.Equal(0, where.Offset);
        Assert.Equal(512, where.Length);
    }

    [Theory]
    [InlineData(0, 512)]
    [InlineData(511, 512)]
    [InlineData(4096, 0)]
    public void SilentCorruptionRange_OnADeviceWithNoWholeSectorIsAbsent(long size, int sector)
    {
        // Absent rather than a range of zero length. A zero length range would arm the
        // fault on nothing and let the run report it as armed.
        Assert.Null(DeviceLayout.SilentCorruptionRange(size, sector));
    }
}
