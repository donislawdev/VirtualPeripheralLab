using System.Globalization;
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

        // Unknown is not the same as false. The kept writeCachingDisabled key copies
        // removable, so it is unknown exactly when removable is - ADR-16.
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

    /// <summary>
    /// The kept writeCachingDisabled key carries a copy of removable, in both directions.
    /// </summary>
    /// <remarks>
    /// Named for what the value IS rather than for what the key's name claims. These two
    /// used to be called RemovableDevice_HasWriteCachingDisabled and
    /// FixedDevice_KeepsWriteCachingOn, which stated as fact the dependency OBS-66
    /// measured false. The assertions did not change, because the value did not.
    /// </remarks>
    [Fact]
    public void KeptWriteCachingKey_CopiesRemovable_WhenRemovable()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("removable", "true")));

        Assert.True(result.Properties!.WriteCachingDisabled);
    }

    [Fact]
    public void KeptWriteCachingKey_CopiesRemovable_WhenFixed()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(DocumentField.Of("removable", "false")));

        Assert.False(result.Properties!.WriteCachingDisabled);
    }

    /// <summary>
    /// 🔴 THE ONE PLAN PROPERTY READ FROM OUTSIDE THE DEVICE BLOCK: the device advertises
    /// a write cache exactly when the timeline will arm the fault that needs one.
    /// </summary>
    /// <remarks>
    /// Derived here rather than at the call sites so that every surface prints the same
    /// plan. The device block is identical in both documents below; only the timeline
    /// differs, and the bit follows it.
    /// </remarks>
    [Fact]
    public void ADeviceAdvertisesAWriteCacheExactlyWhenTheTimelineWithholdsDurability()
    {
        DocumentMap withholding = DocumentMap.Of(
            new DocumentField("device", DocumentMap.Of(DocumentField.Of("sizeBytes", "1048576"))),
            new DocumentField("timeline", DocumentSequence.Of(
                DocumentMap.Of(
                    new DocumentField("on", DocumentMap.Of(DocumentField.Of("start", "true"))),
                    DocumentField.Of("apply", "unflushed-write-cache")))));

        DocumentMap refusing = DocumentMap.Of(
            new DocumentField("device", DocumentMap.Of(DocumentField.Of("sizeBytes", "1048576"))),
            new DocumentField("timeline", DocumentSequence.Of(
                DocumentMap.Of(
                    new DocumentField("on", DocumentMap.Of(DocumentField.Of("start", "true"))),
                    DocumentField.Of("apply", "write-error")))));

        Assert.True(DeviceSection.Read(withholding).Properties!.AdvertisesWriteCache);
        Assert.False(DeviceSection.Read(refusing).Properties!.AdvertisesWriteCache);
        Assert.False(
            DeviceSection.Read(Scenario(DocumentField.Of("sizeBytes", "1048576"))).Properties!.AdvertisesWriteCache,
            "A scenario with no timeline at all asked the device to advertise a cache.");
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
    [Fact]
    public void ASizeBeyondWhatCanBeBackedIsRefusedWithItsOwnCode()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "9223372036854775807")));

        Assert.False(result.IsAccepted);
        Assert.Equal("sizeBytes", result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.SizeBeyondWhatCanBeBacked, result.RefusalMessageKey);

        // 🔴 CODE 4, NOT 3, and the table drew this line long before the code read it.
        // Three means the scenario is malformed. Four means it is well formed and cannot
        // be carried out. This number is perfectly good and simply too large.
        Assert.Equal(ExitCode.Data, result.RefusalExitCode);
    }

    [Fact]
    public void TheLargestBackableSizeIsAccepted()
    {
        // 🔴 THE CONTROL WITHOUT WHICH THE TEST ABOVE PROVES NOTHING. A guard that refused
        // every large number would satisfy it just as well. The boundary is inclusive:
        // this exact value was measured to allocate.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", DeviceLimits.LargestBackableDeviceBytes.ToString(CultureInfo.InvariantCulture))));

        Assert.True(result.IsAccepted);
        Assert.Equal(DeviceLimits.LargestBackableDeviceBytes, result.Properties!.SizeBytes);
    }

    [Fact]
    public void OneByteBeyondTheLargestBackableSizeIsRefused()
    {
        // The pair with the test above turns the limit into an EDGE rather than a
        // direction. Either one alone is satisfied by a guard in the wrong place.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", (DeviceLimits.LargestBackableDeviceBytes + 1).ToString(CultureInfo.InvariantCulture))));

        Assert.False(result.IsAccepted);
        Assert.Equal(DeviceRefusalKeys.SizeBeyondWhatCanBeBacked, result.RefusalMessageKey);
    }

    [Fact]
    public void ASizeThatIsNotAWholeNumberOfSectorsIsRefused()
    {
        // 1000 bytes at 512 is one sector and 488 bytes that simply do not exist. The
        // division that turns bytes into blocks drops them without a word, so the device
        // would be smaller than the file says and nothing would mention it.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000"),
            DocumentField.Of("sectorSize", "512")));

        Assert.False(result.IsAccepted);
        Assert.Equal("sizeBytes", result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.SizeIsNotWholeSectors, result.RefusalMessageKey);
        Assert.Equal(ExitCode.Data, result.RefusalExitCode);
    }

    [Fact]
    public void ADeclaredSizeThatIsNotAWholeNumberOfSectorsIsNamedAsItself()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "16777216"),
            DocumentField.Of("sectorSize", "512"),
            DocumentField.Of("declaredSizeBytes", "1000")));

        Assert.False(result.IsAccepted);

        // 🔴 The offending field is the LIE, not the size. Naming sizeBytes would send
        // somebody to a line that is correct, which is the failure mode a rule spanning
        // two fields invites.
        Assert.Equal("declaredSizeBytes", result.OffendingField);
    }

    [Fact]
    public void ARaggedSizeIsAcceptedWhenNoSectorSizeWasGiven()
    {
        // 🔴 THE SECOND CONTROL, and it guards a decision rather than an accident. The
        // rule spans two fields, so with only one present there is nothing to compare
        // against. Such a scenario cannot create a device anyway and that absence is
        // already reported on its own, so refusing here would answer one missing field
        // with a complaint about another.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1000")));

        Assert.True(result.IsAccepted);
    }

    [Fact]
    public void A512eSizeThatIsNotAMultipleOfThePhysicalSectorIsStillAccepted()
    {
        // ADR-36 point 4. On 512e the addressable unit is 512 bytes over a 4096 byte
        // medium, so 1536 is three whole logical sectors and is correct. Comparing
        // against the PHYSICAL size instead would ban a device this product offers on
        // purpose, and the two sizes are a pair the glossary keeps apart deliberately.
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "1536"),
            DocumentField.Of("sectorSize", "512e")));

        Assert.True(result.IsAccepted);
    }

    /// <summary>
    /// 🔴 ADR-60: a device field written as a list or a block is refused by name, never
    /// read as absent.
    /// </summary>
    /// <remarks>
    /// Every field the format's device table names, rather than the ones that happened to
    /// misbehave. `fileSystem: [NTFS]` made a RAW device, `mountPath: {}` skipped the very
    /// refusal that says mount paths are not delivered, `volumeLabel: [x]` made a device
    /// with no label - and the two required ones were reported as missing while standing
    /// in the file. ⚠️ The names are the format's device table, written out by hand: a
    /// field added to the format reaches this test only when somebody adds it here too.
    /// </remarks>
    [Theory]
    [InlineData("sizeBytes")]
    [InlineData("declaredSizeBytes")]
    [InlineData("sectorSize")]
    [InlineData("fileSystem")]
    [InlineData("removable")]
    [InlineData("volumeLabel")]
    [InlineData("driveLetter")]
    [InlineData("mountPath")]
    public void AFieldWrittenAsAListIsRefusedByNameRatherThanReadAsAbsent(string field)
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "67108864"),
            new DocumentField(field, DocumentSequence.Of(new DocumentScalar("NTFS")))));

        Assert.False(result.IsAccepted);
        Assert.False(result.IsMissing);
        Assert.Equal(field, result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.FieldIsNotASingleValue, result.RefusalMessageKey);
        Assert.Equal(Vpl.Core.ExitCode.Config, result.RefusalExitCode);
    }

    [Fact]
    public void AFieldWrittenAsABlockIsRefusedTheSameWay()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            new DocumentField("fileSystem", DocumentMap.Of(DocumentField.Of("name", "NTFS")))));

        Assert.Equal("fileSystem", result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.FieldIsNotASingleValue, result.RefusalMessageKey);
    }

    /// <summary>The first such field in document order, the way a compiler would send you.</summary>
    [Fact]
    public void TheFirstFieldOfTheWrongKindInTheFileIsTheOneNamed()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            new DocumentField("volumeLabel", DocumentSequence.Of()),
            new DocumentField("fileSystem", DocumentSequence.Of())));

        Assert.Equal("volumeLabel", result.OffendingField);
    }

    /// <summary>The wrong node kind is asked before any value is judged.</summary>
    /// <remarks>
    /// A file with a bad value early and a list later is told about the list. This reader
    /// gives one refusal, so the order only decides which sentence a person gets - and the
    /// one that cannot be fixed by retyping a value is the more useful of the two.
    /// </remarks>
    [Fact]
    public void AWrongNodeKindIsNamedBeforeAValueOutsideItsVocabulary()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("fileSystem", "banana"),
            new DocumentField("removable", DocumentSequence.Of(new DocumentScalar("true")))));

        Assert.Equal("removable", result.OffendingField);
        Assert.Equal(DeviceRefusalKeys.FieldIsNotASingleValue, result.RefusalMessageKey);
    }

    /// <summary>The negative control: a field this reader does not know is not judged.</summary>
    /// <remarks>Format section 3b - a later version may give a new device field a list.</remarks>
    [Fact]
    public void AnUnknownDeviceFieldWrittenAsAListIsStillIgnored()
    {
        DeviceReadResult result = DeviceSection.Read(Scenario(
            DocumentField.Of("sizeBytes", "67108864"),
            new DocumentField("partitions", DocumentSequence.Of(new DocumentScalar("one")))));

        Assert.True(result.IsAccepted);
    }
}
