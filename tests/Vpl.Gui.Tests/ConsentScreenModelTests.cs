using System.Linq;
using Vpl.Core.Runs;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// The consent window shows every part of the command on its own, in three forms - ADR-61, S02.
/// </summary>
public sealed class ConsentScreenModelTests
{
    private static string En(string key, params object[] arguments) => UiStrings.Render(key, "en", arguments);

    [Fact]
    public void AProgramAloneSaysItGetsNoArgumentsAndWhereItStarts()
    {
        var profile = new LaunchProfile { Executable = @"C:\Tools\app.exe" };

        ConsentScreenContent content = ConsentScreenModel.Of(profile, "en");

        Assert.Equal(new[] { En(UiStrings.ConsentProgram) }, content.Parts.Select(part => part.Heading));
        Assert.Equal(new[] { En(UiStrings.ConsentNoArguments), En(UiStrings.ConsentNoWorkingDirectory) }, content.Notes);
        Assert.False(content.LooksHostile);
    }

    /// <summary>
    /// 🔴 S02: one argument holding a space and two arguments are two different commands, and the
    /// window must not show them alike.
    /// </summary>
    [Fact]
    public void ArgumentBoundariesSurviveTheWayTheyAreShown()
    {
        var one = new LaunchProfile { Executable = @"C:\Tools\app.exe", Arguments = ["a b"] };
        var two = new LaunchProfile { Executable = @"C:\Tools\app.exe", Arguments = ["a", "b"] };

        Assert.Equal(2, ConsentScreenModel.Of(one, "en").Parts.Count);
        Assert.Equal(3, ConsentScreenModel.Of(two, "en").Parts.Count);
    }

    [Fact]
    public void EveryPartIsShownInTheThreeFormsOfVerbatimDisplayInOrder()
    {
        var profile = new LaunchProfile
        {
            Executable = @"C:\Tools\app.exe",
            Arguments = ["--fast", string.Empty],
            WorkingDirectory = @"C:\Work",
        };

        ConsentScreenContent content = ConsentScreenModel.Of(profile, "en");

        Assert.Equal(
            new[]
            {
                En(UiStrings.ConsentProgram),
                En(UiStrings.ConsentArgument, 1, 2),
                En(UiStrings.ConsentArgumentEmpty, 2, 2),
                En(UiStrings.ConsentWorkingDirectory),
            },
            content.Parts.Select(part => part.Heading));
        Assert.Empty(content.Notes);

        VerbatimDisplay.ThreeForms expected = VerbatimDisplay.Of("--fast");
        Assert.Equal(
            new[] { expected.Source, expected.Revealed, expected.Bytes },
            content.Parts[1].Forms.Select(form => form.Value));
    }

    [Fact]
    public void APartThatCanRewriteTheScreenIsSaidOutLoud()
    {
        // A right to left override inside the program's name: the first two forms can both lie
        // about it, which is what the warning is for.
        var profile = new LaunchProfile { Executable = @"C:\Tools\" + (char)0x202E + "exe.ppa" };

        Assert.True(ConsentScreenModel.Of(profile, "en").LooksHostile);
    }
}
