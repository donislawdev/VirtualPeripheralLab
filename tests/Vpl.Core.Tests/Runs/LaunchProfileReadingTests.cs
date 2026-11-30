using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Xunit;

namespace Vpl.Core.Tests.Runs;

/// <summary>
/// Turning a read document into a launch profile.
/// </summary>
/// <remarks>
/// 🔴 THE ARGUMENT LIST IS WHERE THIS GETS DANGEROUS, and most of the file is about
/// it. Splitting one line into arguments is how a value containing a space silently
/// becomes two arguments and a value containing a quote becomes something nobody
/// wrote. The format asks for a list so the boundaries belong to the author rather
/// than to a parser guessing.
/// </remarks>
public sealed class LaunchProfileReadingTests
{
    private static DocumentMap Map(params DocumentField[] fields) => new(fields);

    private static DocumentField Field(string name, string value) =>
        new(name, new DocumentScalar(value));

    private static DocumentField Sequence(string name, params string[] values) =>
        new(name, new DocumentSequence([.. values.Select(v => new DocumentScalar(v))]));

    [Fact]
    public void EveryKnownFieldIsRead()
    {
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Sequence(ProfileFields.Arguments, "--go", "E:\\"),
            Field(ProfileFields.WorkingDirectory, "C:\\work")));

        Assert.Equal("app.exe", profile.Executable);
        Assert.Equal(["--go", "E:\\"], profile.Arguments);
        Assert.Equal("C:\\work", profile.WorkingDirectory);
    }

    [Fact]
    public void ArgumentsKeepTheirOrder()
    {
        // Order is meaning for a command line. A reader that sorted or deduplicated
        // would change what runs while looking tidier.
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Sequence(ProfileFields.Arguments, "b", "a", "b")));

        Assert.Equal(["b", "a", "b"], profile.Arguments);
    }

    /// <summary>
    /// 🔴 A bare string is ONE argument, never split on spaces.
    /// </summary>
    /// <remarks>
    /// Splitting is the tempting reading and the dangerous one: a path with a space in
    /// it would become two arguments, and whoever wrote it would have no way to say
    /// otherwise. Taking it whole reads as surprising for a second and is the safe
    /// answer - and the display shows the author exactly what will happen.
    /// </remarks>
    [Fact]
    public void ABareStringIsOneArgumentEvenWhenItContainsSpaces()
    {
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Field(ProfileFields.Arguments, "--out C:\\Program Files\\app")));

        string only = Assert.Single(profile.Arguments);
        Assert.Equal("--out C:\\Program Files\\app", only);
    }

    [Fact]
    public void ANestedStructureInsideArgumentsIsSkippedRatherThanFlattened()
    {
        // Flattening would invent an argument the author never wrote, which is the
        // same class of mistake as splitting a string. Skipping is what this reader does
        // with something it cannot read - and since ADR-60 a run never gets that far:
        // FieldOfTheWrongNodeKind refuses such a profile before it is read at all.
        var nested = new DocumentSequence([
            new DocumentScalar("--go"),
            new DocumentMap([Field("oops", "value")]),
            new DocumentScalar("--now"),
        ]);

        LaunchProfile profile = LaunchProfileReading.From(
            Map(new DocumentField(ProfileFields.Arguments, nested)));

        Assert.Equal(["--go", "--now"], profile.Arguments);
    }

    [Fact]
    public void UnknownFieldsAreIgnoredTheWayAScenarioIgnoresThem()
    {
        // A consumer that refuses the first field it has not seen breaks every future
        // extension of the format. This file carries the same obligation as the other.
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Field("somethingLater", "value")));

        Assert.Equal("app.exe", profile.Executable);
        Assert.True(profile.CanStartAnything);
    }

    [Fact]
    public void ADocumentThatIsNotAMappingReadsAsAProfileThatCanStartNothing()
    {
        // Reported through the ordinary "this profile starts nothing" sentence rather
        // than as a parse failure, so a caller has one branch instead of two.
        LaunchProfile profile = LaunchProfileReading.From(new DocumentScalar("nonsense"));

        Assert.False(profile.CanStartAnything);
    }

    [Fact]
    public void AProfileWithNothingInItStartsNothing()
    {
        Assert.False(LaunchProfileReading.From(Map()).CanStartAnything);
    }

    [Fact]
    public void TheFirstValueWinsWhenAFieldAppearsTwice()
    {
        // Pinned rather than left to chance. A later duplicate quietly overwriting the
        // first would let a long profile end in a different program than it starts with,
        // and the display would show only the winner.
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Field(ProfileFields.Executable, "first.exe"),
            Field(ProfileFields.Executable, "second.exe")));

        Assert.Equal("first.exe", profile.Executable);
    }

    /// <summary>
    /// 🔴 ADR-60: a profile field of the wrong node kind is named, so nothing is started.
    /// </summary>
    /// <remarks>
    /// Read, each of these is simply absent, and the program would start in another
    /// directory, with no arguments, or with one missing from the middle of the line - the
    /// command shown for consent being one the file does not describe.
    /// </remarks>
    [Theory]
    [InlineData(ProfileFields.Executable, "list")]
    [InlineData(ProfileFields.Executable, "block")]
    [InlineData(ProfileFields.WorkingDirectory, "list")]
    [InlineData(ProfileFields.WorkingDirectory, "block")]
    [InlineData(ProfileFields.Arguments, "block")]
    [InlineData(ProfileFields.Arguments, "list holding a list")]
    [InlineData(ProfileFields.Arguments, "list holding a block")]
    public void AFieldOfTheWrongNodeKindIsNamed(string field, string written)
    {
        DocumentNode value = written switch
        {
            "list" => DocumentSequence.Of(new DocumentScalar("C:\\work")),
            "block" => DocumentMap.Of(Field("path", "C:\\work")),
            "list holding a list" => DocumentSequence.Of(
                new DocumentScalar("--go"), DocumentSequence.Of(new DocumentScalar("--now"))),
            "list holding a block" => DocumentSequence.Of(
                new DocumentScalar("--go"), DocumentMap.Of(Field("oops", "value"))),
            _ => throw new ArgumentOutOfRangeException(nameof(written), written, "Not a case."),
        };

        string? named = LaunchProfileReading.FieldOfTheWrongNodeKind(
            Map(new DocumentField(field, value)));

        Assert.Equal(field, named);
    }

    /// <summary>The negative control: every shape the format allows is not named.</summary>
    /// <remarks>
    /// A single value for arguments is one argument by design (the test about spaces
    /// above), so it must not be mistaken for the wrong kind.
    /// </remarks>
    [Fact]
    public void EveryNodeKindTheFormatAllowsPasses()
    {
        Assert.Null(LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Field(ProfileFields.WorkingDirectory, "C:\\work"),
            Sequence(ProfileFields.Arguments, "--go", "--now"))));

        Assert.Null(LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Field(ProfileFields.Arguments, "--go"))));

        Assert.Null(LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Sequence(ProfileFields.Arguments))));
    }

    [Fact]
    public void TheFirstFieldOfTheWrongKindInTheFileIsTheOneNamed()
    {
        string? named = LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            new DocumentField(ProfileFields.WorkingDirectory, DocumentSequence.Of()),
            new DocumentField(ProfileFields.Executable, DocumentSequence.Of())));

        Assert.Equal(ProfileFields.WorkingDirectory, named);
    }

    /// <summary>An unknown field is not judged, whatever it holds - the same obligation as above.</summary>
    [Fact]
    public void AnUnknownFieldWrittenAsAListIsNotNamed()
    {
        Assert.Null(LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            Field(ProfileFields.Executable, "app.exe"),
            Sequence("environment", "A=1"))));
    }

    /// <summary>ADR-64: the folder for the device is read as one value, like the working directory.</summary>
    [Fact]
    public void TheMountFolderIsRead()
    {
        LaunchProfile profile = LaunchProfileReading.From(Map(
            Field(ProfileFields.Executable, "C:\\Tools\\app.exe"),
            Field(ProfileFields.MountPath, "C:\\Tests\\AppData")));

        Assert.Equal("C:\\Tests\\AppData", profile.MountPath);
        Assert.True(profile.NamesAMountPath);
        Assert.Empty(profile.NotWrittenInFull);
    }

    [Fact]
    public void AMountFolderWrittenAsAListIsOfTheWrongNodeKind() =>
        Assert.Equal(ProfileFields.MountPath, LaunchProfileReading.FieldOfTheWrongNodeKind(Map(
            Field(ProfileFields.Executable, "C:\\Tools\\app.exe"),
            Sequence(ProfileFields.MountPath, "C:\\Tests\\AppData"))));

    /// <summary>
    /// The shape that decides, before anything is opened, whether a folder may be asked about at all
    /// (threat model 5a): a full path below the root of a lettered drive, nothing else.
    /// </summary>
    [Theory]
    [InlineData("C:\\Tests\\AppData", true)]
    [InlineData("C:\\Tests\\AppData\\", true)]
    [InlineData("D:\\x", true)]
    [InlineData("C:\\", false)]
    [InlineData("C:", false)]
    [InlineData("C:Tests", false)]
    [InlineData("Tests\\AppData", false)]
    [InlineData("\\Tests\\AppData", false)]
    [InlineData("\\\\server\\share\\AppData", false)]
    [InlineData("\\\\?\\C:\\Tests", false)]
    [InlineData("\\\\.\\C:\\Tests", false)]
    [InlineData("//server/share/AppData", false)]
    public void OnlyAFolderBelowTheRootOfALetteredDriveIsAccepted(string path, bool accepted)
    {
        Assert.Equal(accepted, LaunchProfile.IsAFolderOnALocalDrive(path));

        LaunchProfile profile = new() { Executable = "C:\\Tools\\app.exe", MountPath = path };
        Assert.Equal(!accepted, profile.NotWrittenInFull.Contains(ProfileFields.MountPath));
    }

    [Fact]
    public void ABlankMountFolderIsNotNamedAndNotRefused()
    {
        LaunchProfile profile = new() { Executable = "C:\\Tools\\app.exe", MountPath = "   " };

        Assert.False(profile.NamesAMountPath);
        Assert.Empty(profile.NotWrittenInFull);
    }
}