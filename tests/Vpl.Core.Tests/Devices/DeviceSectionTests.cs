using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Holds the rule that the device preview must never invent what the scenario did
/// not say.
/// </summary>
/// <remarks>
/// The format contract lists the device fields WITHOUT a mandatory column, so
/// nothing in it makes any of them required. A reader that filled in a default
/// would be writing contract nobody agreed to, and would do it in the one place
/// the user trusts to say what the device will be.
///
/// The assertions below are therefore mostly about ABSENCE - a property that stays
/// null, a list that names what was left unsaid. An assertion that a value came
/// back correct would pass just as happily against a reader that guessed.
/// </remarks>
public sealed class DeviceSectionTests
{
    private static DocumentMap Scenario(params DocumentField[] deviceFields) =>
        DocumentMap.Of(new DocumentField("device", DocumentMap.Of(deviceFields)));

    [Fact]
    public void ScenarioWithoutADeviceSection_IsMissingRatherThanRejected()
    {
        DeviceReadResult result = DeviceSection.Read(DocumentMap.Of(DocumentField.Of("seed", "1")));

        // Missing and rejected are different answers. Collapsing them would make the
        // tool complain about a field when the whole section is absent.
        Assert.True(result.IsMissing);
        Assert.False(result.IsAccepted);
        Assert.Null(result.OffendingField);
    }

    [Fact]
    public void OmittedSectorSize_StaysAbsentAndIsNamedAsUnspecified()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "67108864"),
            DocumentField.Of("fileSystem", "exFAT"),
            DocumentField.Of("removable", "true")));

        Assert.True(result.IsAccepted);

        // The absence is the whole point. A default here would be invented contract.
        Assert.Null(result.Properties!.SectorSize);
        Assert.Contains("sectorSize", result.Properties!.UnspecifiedProperties);
    }

    [Fact]
    public void OmittedRemovable_LeavesWriteCachingUnknownRatherThanFalse()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "67108864")));

        Assert.True(result.IsAccepted);

        // Unknown is not the same as "write caching stays on". Answering false here
        // would hide the dependency instead of showing it.
        Assert.Null(result.Properties!.Removable);
        Assert.Null(result.Properties!.WriteCachingDisabled);
    }

    [Fact]
    public void EmptyDeviceSection_NamesEveryPropertyItCouldNotAnswer()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario());

        Assert.True(result.IsAccepted);
        Assert.Equal(
            new[] { "sizeBytes", "sectorSize", "fileSystem", "removable" },
            result.Properties!.UnspecifiedProperties);
    }

    [Fact]
    public void RemovableDevice_HasWriteCachingDisabled()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("removable", "true")));

        Assert.True(result.Properties!.WriteCachingDisabled);
    }

    [Fact]
    public void FixedDevice_KeepsWriteCachingOn()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("removable", "false")));

        Assert.False(result.Properties!.WriteCachingDisabled);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("1")]
    [InlineData("True")]
    [InlineData("on")]
    public void RemovableSpelledOutsideTheContract_IsRefusedRatherThanGuessed(string spelling)
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("removable", spelling)));

        // Accepting these would quietly widen a public contract, and widening is the
        // direction that cannot be taken back.
        Assert.False(result.IsAccepted);
        Assert.Equal("removable", result.OffendingField);
    }

    [Theory]
    [InlineData("512", 512, 512)]
    [InlineData("512e", 512, 4096)]
    [InlineData("4Kn", 4096, 4096)]
    public void SectorSizeVocabulary_CarriesBothLogicalAndPhysicalSize(string written, int logical, int physical)
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("sectorSize", written)));

        Assert.True(result.IsAccepted);
        Assert.Equal(logical, result.Properties!.SectorSize!.Value.LogicalBytes());
        Assert.Equal(physical, result.Properties!.SectorSize!.Value.PhysicalBytes());
        Assert.Equal(written, result.Properties!.SectorSize!.Value.ToScenarioValue());
    }

    [Fact]
    public void SectorSizeOutsideTheVocabulary_IsRefused()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("sectorSize", "4096")));

        Assert.False(result.IsAccepted);
        Assert.Equal("sectorSize", result.OffendingField);
        Assert.Equal("4096", result.OffendingValue);
    }

    [Fact]
    public void FileSystemOutsideTheClosedVocabulary_IsRefused()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("fileSystem", "ext4")));

        Assert.False(result.IsAccepted);
        Assert.Equal("fileSystem", result.OffendingField);
    }

    [Fact]
    public void DeclaredCapacityDifferentFromReal_IsReportedAsALie()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("declaredSizeBytes", "8000")));

        Assert.True(result.Properties!.ReportsFalseCapacity);
        Assert.Equal(8000, result.Properties!.ReportedSizeBytes);
    }

    [Fact]
    public void DeviceWithoutADeclaredCapacity_DoesNotClaimToLie()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("sizeBytes", "1000")));

        Assert.False(result.Properties!.ReportsFalseCapacity);
        Assert.Equal(1000, result.Properties!.ReportedSizeBytes);
    }

    [Fact]
    public void UnknownFieldInsideTheDeviceSection_IsIgnoredRatherThanRefused()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("somethingFromAFutureVersion", "whatever")));

        // Forward compatibility is contract. A reader that refused the first field it
        // has not seen breaks every future extension of the format.
        Assert.True(result.IsAccepted);
    }

    /// <summary>
    /// 🔴 A scenario that says nothing about a drive letter asks for none.
    /// </summary>
    /// <remarks>
    /// Decided 2026-09-01 on the same principle as ADR-27: a default here would be this
    /// tool doing something VISIBLE on somebody else's machine without being asked, and
    /// a letter appearing is not a quiet act.
    ///
    /// The property stays null rather than being filled in with none, because a preview
    /// that printed "none" for both would stop being able to say what the scenario
    /// actually asked for.
    /// </remarks>
    [Fact]
    public void OmittedDriveLetter_MeansNoLetterAndIsNotFilledIn()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("sizeBytes", "1000")));

        Assert.Null(result.Properties!.DriveLetter);
        Assert.False(result.Properties!.WantsADriveLetter);
    }

    [Theory]
    [InlineData("auto", DriveLetterKind.Auto)]
    [InlineData("none", DriveLetterKind.None)]
    [InlineData("E", DriveLetterKind.Specific)]
    public void DriveLetterFromTheContract_IsCarriedAsAsked(string written, DriveLetterKind kind)
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("driveLetter", written)));

        Assert.True(result.IsAccepted);
        Assert.Equal(kind, result.Properties!.DriveLetter!.Value.Kind);
    }

    /// <summary>An explicit none is a request, and the record can say so.</summary>
    [Fact]
    public void ExplicitNone_IsDistinguishableFromSayingNothing()
    {
        DeviceReadResult said = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("driveLetter", "none")));

        DeviceReadResult silent = DeviceSection.Read(Scenario(DocumentField.Of("sizeBytes", "1000")));

        // Same device in the end, different accounts of what was asked for.
        Assert.NotNull(said.Properties!.DriveLetter);
        Assert.Null(silent.Properties!.DriveLetter);
        Assert.False(said.Properties!.WantsADriveLetter);
        Assert.False(silent.Properties!.WantsADriveLetter);
    }

    [Theory]
    [InlineData("e")]
    [InlineData("E:")]
    [InlineData("EE")]
    [InlineData("4")]
    public void DriveLetterOutsideTheContract_IsRefusedRatherThanGuessed(string written)
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("driveLetter", written)));

        Assert.False(result.IsAccepted);
        Assert.Equal("driveLetter", result.OffendingField);
        Assert.Equal(written, result.OffendingValue);

        // The ordinary refusal, which tells a person to look at what they wrote.
        Assert.Null(result.RefusalMessageKey);
    }

    /// <summary>
    /// 🔴 A mount path is refused, and refused with a DIFFERENT sentence.
    /// </summary>
    /// <remarks>
    /// It is the sibling of the drive letter in the format - the thing you ask for
    /// instead of one - and this version does not deliver it. Ignored, it would hand
    /// back a device that is not the one the scenario described, and every run would
    /// report success about a different question. Refused with the ordinary "I do not
    /// understand this value" sentence, it would send its author hunting for a typo in
    /// a line they wrote correctly.
    /// </remarks>
    [Fact]
    public void MountPath_IsRefusedAsNotDeliveredRatherThanAsNotUnderstood()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("mountPath", "C:\\mount\\here")));

        Assert.False(result.IsAccepted);
        Assert.Equal("mountPath", result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.MountPathNotDelivered, result.RefusalMessageKey);
    }

    [Fact]
    public void MountPathBesideADriveLetter_IsStillRefused()
    {
        // The format offers them as alternatives, so asking for both is asking for two
        // different devices. Refusing on the undelivered one is enough and says the
        // more useful of the two things.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("driveLetter", "E"),
            DocumentField.Of("mountPath", "C:\\mount\\here")));

        Assert.False(result.IsAccepted);
        Assert.Equal("mountPath", result.OffendingField);
    }
}
