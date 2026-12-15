using System.Buffers.Text;
using System.Text;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// The form a window carries to its replacement when it starts again as administrator - written by
/// this program, read as hostile by the next one.
/// </summary>
/// <remarks>
/// 🔴 THE REFUSALS ARE THE POINT. The text arrives on a command line any program can write, in a
/// window that holds administrator rights, so every shape this program does not write has to come
/// back refused rather than half read. <see cref="TheRefusalsCanFail"/> is the canary: the same
/// texts with the version and the member names this program writes are read whole, so a refusal
/// here is about the shape under test and not about a broken reader.
/// </remarks>
public sealed class FormHandoverTests
{
    private const string Scenario = @"C:\Program Files\Virtual Peripheral Lab\scenarios\dying-pendrive.yaml";
    private const string Program = @"D:\Zażółć gęślą\app.exe";
    private const string Folder = @"C:\mnt\vpl\";

    [Fact]
    public void AFormCrossesWhole()
    {
        string text = FormHandover.Of(Scenario, Program, Folder, @"C:\").Encode();

        (FormHandover? carried, bool refused) = FormHandover.Read(["--language=pl", FormHandover.ArgumentPrefix + text]);

        Assert.False(refused);
        Assert.NotNull(carried);
        Assert.Equal(Scenario, carried.Scenario);
        Assert.Equal(Program, carried.Application);
        Assert.Equal(Folder, carried.MountFolder);
        Assert.Empty(carried.LeftBehind);
    }

    /// <summary>Crosses the runas verb without quoting: nothing a command line would split or escape.</summary>
    [Fact]
    public void TheTextHoldsOnlyLettersDigitsDashAndUnderscore()
    {
        string text = FormHandover.Of(Scenario, "\"quoted\" \\ trailing\\", Folder, @"C:\").Encode();

        Assert.All(text, character => Assert.True(char.IsAsciiLetterOrDigit(character) || character is '-' or '_', $"'{character}'"));
    }

    [Fact]
    public void NoFormIsNeitherCarriedNorRefused()
    {
        (FormHandover? carried, bool refused) = FormHandover.Read(["--scenario=a.yaml", "--language=en"]);

        Assert.Null(carried);
        Assert.False(refused);
    }

    /// <summary>The new window starts where the shell puts it, so a relative path is made full where it was typed.</summary>
    [Fact]
    public void ARelativePathIsMadeFullWhereItWasTyped()
    {
        FormHandover form = FormHandover.Of(@"scenarios\a.yaml", string.Empty, null, @"C:\work");

        Assert.Equal(@"C:\work\scenarios\a.yaml", form.Scenario);
        Assert.Equal(string.Empty, form.Application);
        Assert.Equal(string.Empty, form.MountFolder);
    }

    [Fact]
    public void AFormTooLongDropsItsLongestFieldAndSaysSo()
    {
        string longPath = @"C:\" + new string('a', FormHandover.LongestText);

        string text = FormHandover.Of(Scenario, longPath, Folder, @"C:\").Encode();
        (FormHandover? carried, bool refused) = FormHandover.Read([FormHandover.ArgumentPrefix + text]);

        Assert.True(text.Length <= FormHandover.LongestText);
        Assert.False(refused);
        Assert.NotNull(carried);
        Assert.Equal(Scenario, carried.Scenario);
        Assert.Equal(string.Empty, carried.Application);
        Assert.Equal(Folder, carried.MountFolder);
        Assert.Equal([FormField.Application], carried.LeftBehind);
    }

    public static TheoryData<string, string> RefusedShapes => new()
    {
        { "another version", """{"v":2,"scenario":"","application":"","mountFolder":"","left":[]}""" },
        { "a member it does not know", """{"v":1,"scenario":"","application":"","mountFolder":"","left":[],"run":true}""" },
        { "a missing member", """{"v":1,"scenario":"","application":"","left":[]}""" },
        { "a member named twice", """{"v":1,"scenario":"a","scenario":"b","application":"","mountFolder":"","left":[]}""" },
        { "a null path", """{"v":1,"scenario":null,"application":"","mountFolder":"","left":[]}""" },
        { "a control character", """{"v":1,"scenario":"a\u001Bb","application":"","mountFolder":"","left":[]}""" },
        { "an unknown field left behind", """{"v":1,"scenario":"","application":"","mountFolder":"","left":["command"]}""" },
        { "a field left behind twice", """{"v":1,"scenario":"","application":"","mountFolder":"","left":["scenario","scenario"]}""" },
        { "a field left behind that still holds text", """{"v":1,"scenario":"a","application":"","mountFolder":"","left":["scenario"]}""" },
        { "not an object", """["a"]""" },
        { "not JSON", "scenario=a" },
    };

    [Theory]
    [MemberData(nameof(RefusedShapes))]
    public void AShapeThisProgramDoesNotWriteIsRefusedWhole(string shape, string json)
    {
        (FormHandover? carried, bool refused) = FormHandover.Read([FormHandover.ArgumentPrefix + Encoded(json)]);

        Assert.True(refused, shape);
        Assert.Null(carried);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not+base64/url=")]
    public void ATextThatIsNotBase64UrlIsRefused(string text)
    {
        (FormHandover? carried, bool refused) = FormHandover.Read([FormHandover.ArgumentPrefix + text]);

        Assert.True(refused);
        Assert.Null(carried);
    }

    [Fact]
    public void ATextOverTheLimitIsRefusedBeforeItIsDecoded()
    {
        (FormHandover? carried, bool refused) = FormHandover.Read([FormHandover.ArgumentPrefix + new string('A', FormHandover.LongestText + 1)]);

        Assert.True(refused);
        Assert.Null(carried);
    }

    /// <summary>Two forms on one command line is not something this program writes, and taking either would be a guess.</summary>
    [Fact]
    public void TwoFormsAreRefused()
    {
        string text = FormHandover.Of(Scenario, Program, Folder, @"C:\").Encode();

        (FormHandover? carried, bool refused) = FormHandover.Read([FormHandover.ArgumentPrefix + text, FormHandover.ArgumentPrefix + text]);

        Assert.True(refused);
        Assert.Null(carried);
    }

    /// <summary>
    /// The canary: written with the version and the names this program uses, the same kind of text
    /// is read whole - so the refusals above are about the shape, not a reader that refuses everything.
    /// </summary>
    [Fact]
    public void TheRefusalsCanFail()
    {
        (FormHandover? carried, bool refused) = FormHandover.Read(
            [FormHandover.ArgumentPrefix + Encoded("""{"v":1,"scenario":"a","application":"","mountFolder":"","left":["application"]}""")]);

        Assert.False(refused);
        Assert.NotNull(carried);
        Assert.Equal("a", carried.Scenario);
        Assert.Equal([FormField.Application], carried.LeftBehind);
    }

    private static string Encoded(string json) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));
}
