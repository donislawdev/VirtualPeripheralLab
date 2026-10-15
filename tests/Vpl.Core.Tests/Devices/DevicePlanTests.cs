using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Holds the device plan: which fields it has, in which order, of which kind, and with
/// which value for a given device.
/// </summary>
/// <remarks>
/// 🔴 THE ONE PLACE THE FIELD LIST IS WRITTEN OUT BY HAND, AND THAT IS THE DESIGN. Until
/// 2026-10-15 there were three hand written lists - the command line's preview, the
/// screen's plan rows, and a test comparing the screen with a copy of its own - and the
/// screen fell a field behind with every test green. OBS-69. Now both surfaces are held
/// against DevicePlan.Of, and this file is where the contract itself is pinned.
///
/// 🔴 WHOLE TABLES, NOT NAMES, AND THE VALUES ARE CHOSEN. A field reading the wrong
/// property passes a test that checks names, and passes a test on values too whenever the
/// property it reads happens to hold the same value as the right one. So the devices below
/// are built so that every pair of sources a field could be confused with differs in at
/// least one of them: the first device's words are all distinct, its sector size is the
/// one whose logical and physical sizes differ, and the three flags are set so that no
/// two of them agree on both devices. The empty device then catches a field printing a
/// constant, because every stated property comes back null there.
///
/// This is what took over from the source scan ADR-43 ran over the preview's lines: that
/// scan saw the shape of a line and never its value, and this sees the value.
///
/// ⚠️ TWO PAIRS CANNOT BE TOLD APART, said rather than hidden. writeCachingDisabled is a
/// copy of removable by definition (OBS-66), so a field reading one for the other is the
/// same field. partitionLayout has a single value in this version (ADR-25), so all three
/// tables carry the same word for it - the day a second layout exists, it needs a device
/// of its own here.
/// </remarks>
public sealed class DevicePlanTests
{
    private const DevicePlanValueKind Number = DevicePlanValueKind.Number;
    private const DevicePlanValueKind Text = DevicePlanValueKind.Text;
    private const DevicePlanValueKind Flag = DevicePlanValueKind.Flag;

    [Fact]
    public void ADeviceStatingEverythingIsPlannedFieldByFieldInTheContractsOrder()
    {
        var device = new DeviceProperties
        {
            SizeBytes = 16777216,
            DeclaredSizeBytes = 67108864,
            SectorSize = SectorSizeKind.Emulated512,
            FileSystem = "exFAT",
            Removable = true,
            DriveLetter = RequestedDriveLetter.Exactly('E'),
            VolumeLabel = "LABEL",
            Vendor = "VENDOR",
            Product = "PRODUCT",
            Revision = "REV1",
            AdvertisesWriteCache = false,
        };

        DevicePlanField[] expected =
        [
            new("sizeBytes", Number, "16777216"),
            new("reportedSizeBytes", Number, "67108864"),
            new("sectorSize", Text, "512e"),
            new("logicalSectorBytes", Number, "512"),
            new("physicalSectorBytes", Number, "4096"),
            new("fileSystem", Text, "exFAT"),
            new("partitionLayout", Text, "SinglePrimaryMbr"),
            new("removable", Flag, "true"),
            new("driveLetter", Text, "E"),
            new("volumeLabel", Text, "LABEL"),
            new("vendor", Text, "VENDOR"),
            new("product", Text, "PRODUCT"),
            new("revision", Text, "REV1"),
            new("writeCachingDisabled", Flag, "true"),
            new("advertisesWriteCache", Flag, "false"),
            new("reportsFalseCapacity", Flag, "true"),
        ];

        Assert.Equal(expected, DevicePlan.Of(device));
    }

    [Fact]
    public void ADeviceWithOtherValuesIsPlannedWithThoseValues()
    {
        // The flags turn the other way from the device above wherever they can: removable
        // and advertisesWriteCache swap, so neither can pass by reading the other. Capacity
        // still lies here, so reportsFalseCapacity is the flag the empty device holds.
        var device = new DeviceProperties
        {
            SizeBytes = 1000,
            DeclaredSizeBytes = 4000,
            SectorSize = SectorSizeKind.Native4K,
            FileSystem = "FAT32",
            Removable = false,
            DriveLetter = RequestedDriveLetter.Auto,
            VolumeLabel = "OTHER",
            AdvertisesWriteCache = true,
        };

        DevicePlanField[] expected =
        [
            new("sizeBytes", Number, "1000"),
            new("reportedSizeBytes", Number, "4000"),
            new("sectorSize", Text, "4Kn"),
            new("logicalSectorBytes", Number, "4096"),
            new("physicalSectorBytes", Number, "4096"),
            new("fileSystem", Text, "FAT32"),
            new("partitionLayout", Text, "SinglePrimaryMbr"),
            new("removable", Flag, "false"),
            new("driveLetter", Text, "auto"),
            new("volumeLabel", Text, "OTHER"),
            new("vendor", Text, "VPL"),
            new("product", Text, "VirtualDevice"),
            new("revision", Text, "0001"),
            new("writeCachingDisabled", Flag, "false"),
            new("advertisesWriteCache", Flag, "true"),
            new("reportsFalseCapacity", Flag, "true"),
        ];

        Assert.Equal(expected, DevicePlan.Of(device));
    }

    [Fact]
    public void ADeviceStatingNothingIsPlannedWithNullsRatherThanDefaults()
    {
        // ADR-16: absent is not false and not zero. A plan filling these in would be the
        // tool writing a contract nobody agreed to. The fields that still carry a value
        // are the ones never read from a scenario: the layout is derived, identity has no
        // scenario field yet, and the last two are answers rather than statements - a
        // device either advertises a cache or it does not.
        DevicePlanField[] expected =
        [
            new("sizeBytes", Number, null),
            new("reportedSizeBytes", Number, null),
            new("sectorSize", Text, null),
            new("logicalSectorBytes", Number, null),
            new("physicalSectorBytes", Number, null),
            new("fileSystem", Text, null),
            new("partitionLayout", Text, "SinglePrimaryMbr"),
            new("removable", Flag, null),
            new("driveLetter", Text, null),
            new("volumeLabel", Text, null),
            new("vendor", Text, "VPL"),
            new("product", Text, "VirtualDevice"),
            new("revision", Text, "0001"),
            new("writeCachingDisabled", Flag, null),
            new("advertisesWriteCache", Flag, "false"),
            new("reportsFalseCapacity", Flag, "false"),
        ];

        Assert.Equal(expected, DevicePlan.Of(new DeviceProperties()));
    }

    [Fact]
    public void ALetterAskedToBeNoneIsPlannedAsNoneRatherThanAsSilence()
    {
        // None and null both end in a device with no letter, and they are not the same
        // statement: one was written on purpose, the other was never written.
        var device = new DeviceProperties { DriveLetter = RequestedDriveLetter.None };

        DevicePlanField letter = DevicePlan.Of(device).Single(field => field.Name == "driveLetter");

        Assert.Equal(new DevicePlanField("driveLetter", Text, "none"), letter);
    }
}
