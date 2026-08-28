using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The mapping between the scenario's file system vocabulary and the format API's.
/// </summary>
/// <remarks>
/// The two vocabularies are not the same size, and every assertion here is about
/// that gap rather than about a translation table being copied correctly.
/// </remarks>
public sealed class FileSystemNamesTests
{
    [Theory]
    [InlineData("FAT32", "FAT32")]
    [InlineData("exFAT", "exFAT")]
    [InlineData("NTFS", "NTFS")]
    public void AFileSystemTheApiKnowsByTheSameNamePassesThrough(string scenario, string api)
    {
        Assert.Equal(api, FileSystemNames.ToApiName(scenario));
    }

    [Theory]
    [InlineData("FAT12")]
    [InlineData("FAT16")]
    public void BothFatWidthsCollapseOntoTheOneNameTheApiTakes(string scenario)
    {
        // The API has no way to ask for a width - it picks one from the volume size.
        // This is the collapse the verification after formatting exists to notice.
        Assert.Equal("FAT", FileSystemNames.ToApiName(scenario));
    }

    [Fact]
    public void RawMeansDoNotFormatRatherThanFormatAsSomething()
    {
        // RAW is in the format's own vocabulary, so an unformatted device is a state a
        // scenario can ask for on purpose - ADR-27.
        Assert.Null(FileSystemNames.ToApiName(FileSystemNames.Raw));
    }

    [Fact]
    public void SilenceMeansDoNotFormatEither()
    {
        Assert.Null(FileSystemNames.ToApiName(null));
    }

    [Fact]
    public void AValueOutsideTheVocabularyFailsTowardsNotFormatting()
    {
        // The core refuses these before they reach here, so this is defence in depth.
        // The direction matters: falling back to not formatting destroys nothing,
        // while falling back to some default would format a device nobody asked to
        // have formatted.
        Assert.Null(FileSystemNames.ToApiName("ext4"));
        Assert.Null(FileSystemNames.ToApiName(""));
    }

    [Fact]
    public void WhatWindowsReportsIsComparedIgnoringCase()
    {
        // The reported spelling is Windows' own and has varied between versions. A
        // tool reporting a mismatch over capitalisation would cry wolf.
        Assert.True(FileSystemNames.Matches("exFAT", "exFAT"));
        Assert.True(FileSystemNames.Matches("exFAT", "ExFAT"));
        Assert.True(FileSystemNames.Matches("NTFS", "ntfs"));
    }

    [Fact]
    public void TheTwoFatWidthsAreNotTreatedAsTheSameAnswer()
    {
        // 🔴 The near miss this whole type exists for. Asking for FAT12 and getting
        // FAT16 is a real difference to an application under test - the cluster width
        // changes the file count limit and the behaviour near the volume's limits,
        // which is the only reason somebody names one of them in a scenario.
        Assert.False(FileSystemNames.Matches("FAT12", "FAT16"));
        Assert.False(FileSystemNames.Matches("FAT16", "FAT12"));
    }

    [Fact]
    public void NothingReportedIsNeverAMatch()
    {
        // A volume with no file system read back as null must not compare equal to a
        // scenario that asked for one. Silence is not agreement.
        Assert.False(FileSystemNames.Matches("exFAT", null));
        Assert.False(FileSystemNames.Matches(null, "exFAT"));
        Assert.False(FileSystemNames.Matches(null, null));
    }
}
