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
}
