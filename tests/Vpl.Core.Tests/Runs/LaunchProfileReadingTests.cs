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
        // same class of mistake as splitting a string.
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
}
