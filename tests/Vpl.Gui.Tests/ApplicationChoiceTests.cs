using Vpl.Application.Runs;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>What the application row on the run screen turns into: a program, a launch profile, or no launch.</summary>
public sealed class ApplicationChoiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyRowAsksForNoLaunchAtAll(string? path)
    {
        Assert.Null(ApplicationChoice.SourceFor(path));
        Assert.Null(ApplicationChoice.LaunchFor(path));
    }

    [Theory]
    [InlineData(@"C:\Tools\app.exe")]
    [InlineData(@"C:\Tools\APP.EXE")]
    public void AProgramIsStartedDirectlyAndNeverAgreedToInAdvance(string path)
    {
        RequestedLaunch launch = ApplicationChoice.LaunchFor(path)!;

        Assert.IsType<ProgramLaunchSource>(launch.Profile);
        Assert.Equal(path, launch.Profile.Location);
        Assert.False(launch.ConsentGivenInAdvance);
    }

    [Theory]
    [InlineData(@"C:\Profiles\app.yaml")]
    [InlineData(@"C:\Profiles\app.yml")]
    [InlineData(@"C:\Profiles\app")]
    public void AnythingElseIsReadAsALaunchProfile(string path)
    {
        Assert.IsType<LaunchProfileFileSource>(ApplicationChoice.SourceFor(path));
    }

    /// <summary>
    /// 🔴 The path reaches the profile as one value, exactly: a colon, a hash and a quote in a folder
    /// name would change what YAML text says, and a document carries them as they are.
    /// </summary>
    [Fact]
    public void AProgramBecomesAProfileThatStartsItInItsOwnFolderWithNoArguments()
    {
        const string path = @"C:\Tools\a: b #c 'd'\app.exe";

        ScenarioLoadResult loaded = new ProgramLaunchSource(path).Load();
        LaunchProfile profile = LaunchProfileReading.From(loaded.Document!);

        Assert.Null(LaunchProfileReading.FieldOfTheWrongNodeKind(loaded.Document!));
        Assert.Equal(path, profile.Executable);
        Assert.Equal(@"C:\Tools\a: b #c 'd'", profile.WorkingDirectory);
        Assert.Empty(profile.Arguments);
        Assert.Empty(profile.NotWrittenInFull);
    }

    /// <summary>A program typed without a folder is refused by ADR-61 like any profile, before anything starts.</summary>
    [Fact]
    public void AProgramWithoutAFullPathIsRefusedTheWayAProfileIs()
    {
        ScenarioLoadResult loaded = new ProgramLaunchSource("app.exe").Load();
        LaunchProfile profile = LaunchProfileReading.From(loaded.Document!);

        Assert.False(profile.NamesAWorkingDirectory);
        Assert.Equal(new[] { ProfileFields.Executable }, profile.NotWrittenInFull);
    }

    /// <summary>ADR-64: the folder row goes into the profile built for a program named directly.</summary>
    [Fact]
    public void TheFolderRowBecomesTheMountFolderOfAProgram()
    {
        ILaunchProfileSource source = ApplicationChoice.SourceFor(@"C:\Tools\app.exe", @"C:\Tests\AppData")!;

        LaunchProfile profile = LaunchProfileReading.From(source.Load().Document!);

        Assert.Equal(@"C:\Tests\AppData", profile.MountPath);
        Assert.Empty(profile.NotWrittenInFull);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AnEmptyFolderRowNamesNoFolder(string? folder)
    {
        LaunchProfile profile = LaunchProfileReading.From(ApplicationChoice.SourceFor(@"C:\Tools\app.exe", folder)!.Load().Document!);

        Assert.False(profile.NamesAMountPath);
    }

    /// <summary>A launch profile file names its own folder, so the row is not read - one source per run.</summary>
    [Fact]
    public void AProfileFileIgnoresTheFolderRow()
    {
        Assert.IsType<LaunchProfileFileSource>(ApplicationChoice.SourceFor(@"C:\profiles\app.yaml", @"C:\Tests\AppData"));
        Assert.False(ApplicationChoice.NamesAProgram(@"C:\profiles\app.yaml"));
        Assert.True(ApplicationChoice.NamesAProgram(@"C:\Tools\APP.EXE"));
    }
}