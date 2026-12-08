using System.Linq;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// What the run screen shows under the scenario row: the scenario's name and description, and
/// whether a program saving files will find its device (docs/urlop.txt points 2 and 8).
/// </summary>
public sealed class ScenarioSummaryModelTests
{
    private static readonly DeviceProperties Pendrive = new() { FileSystem = "exFAT", DriveLetter = RequestedDriveLetter.Auto };

    private static ScenarioSummaryModel Summary(string description, DeviceProperties? device = null, string? folder = null, string name = "dying-pendrive") =>
        ScenarioSummaryModel.Of(new ScenarioMeta(name, description, 1), device ?? Pendrive, folder, "en")!;

    [Fact]
    public void NothingReadIsNothingShown()
    {
        Assert.Null(ScenarioSummaryModel.Of(null, Pendrive, null, "en"));
    }

    [Fact]
    public void TheNameAndTheDescriptionAreShownUnderTheirFieldsInTheScreensLanguage()
    {
        ScenarioSummaryModel english = Summary("A pendrive wearing out.");
        ScenarioSummaryModel polish = ScenarioSummaryModel.Of(new ScenarioMeta("dying-pendrive", "A pendrive wearing out.", 1), Pendrive, null, "pl")!;

        Assert.Equal(new ScenarioFact("Scenario", "dying-pendrive"), english.Name);
        Assert.Equal(new ScenarioFact("Description", "A pendrive wearing out."), english.Description);
        Assert.Equal([english.Name, english.Description], english.Facts);

        // The field names follow the screen, the description stays in the file's language.
        Assert.Equal("Opis", polish.Description.Field);
        Assert.Equal("A pendrive wearing out.", polish.Description.Value);
        Assert.Null(english.Warning);
    }

    /// <summary>A block scalar's line breaks and indentation mean nothing on a screen of another width.</summary>
    [Fact]
    public void ABlockScalarIsFoldedIntoOneParagraph()
    {
        Assert.Equal(
            "A medium that accepts a megabyte and then has no space.",
            Summary("\n  A medium that accepts\r\n  a megabyte   and then\thas no space.\n\n").Description.Value);
    }

    /// <summary>
    /// 🔴 THE DESCRIPTION IS SOMEBODY'S FILE. A reversal of the writing direction or a control
    /// character shows as a visible stand in rather than rearranging the line - in the name too.
    /// </summary>
    [Fact]
    public void CharactersThatRewriteTextShowAsAStandIn()
    {
        string reverse = ((char)0x202E).ToString();
        string escape = ((char)0x1B).ToString();
        string standIn = ((char)0xFFFD).ToString();

        ScenarioSummaryModel summary = Summary("safe" + reverse + "txt.exe" + escape + "[31m", name: "n" + reverse + "ame");

        Assert.Equal("safe" + standIn + "txt.exe" + standIn + "[31m", summary.Description.Value);
        Assert.Equal("n" + standIn + "ame", summary.Name.Value);
    }

    [Fact]
    public void ADescriptionLongerThanTheScreenShowsIsCutAndSaysWhereTheRestIs()
    {
        string sentence = "A pendrive wearing out while the application writes to it. ";
        string longDescription = string.Concat(Enumerable.Repeat(sentence, 20));

        string shown = Summary(longDescription).Description.Value;
        string kept = longDescription[..ScenarioSummaryModel.DescriptionShownLength].TrimEnd();

        Assert.Equal(UiStrings.Render(UiStrings.ScenarioDescriptionShortened, "en", kept), shown);

        // The control: one exactly at the limit is shown whole.
        string atTheLimit = new string('a', ScenarioSummaryModel.DescriptionShownLength);
        Assert.Equal(atTheLimit, Summary(atTheLimit).Description.Value);
    }

    [Fact]
    public void TheCutEndsAtAWholeWord()
    {
        int limit = ScenarioSummaryModel.DescriptionShownLength;

        // The limit falls inside "megabyte": the screen keeps the words before it, never "mega".
        string words = new string('a', limit - 5);
        Assert.Equal(
            UiStrings.Render(UiStrings.ScenarioDescriptionShortened, "en", words),
            Summary(words + " megabyte and more").Description.Value);

        // The controls: with no space, or with the only space in the first half, the cut stays at
        // the limit rather than shrinking the description to almost nothing.
        string oneWord = new string('b', limit + 20);
        Assert.Equal(
            UiStrings.Render(UiStrings.ScenarioDescriptionShortened, "en", oneWord[..limit]),
            Summary(oneWord).Description.Value);

        string shortWordThenPath = "x " + new string('b', limit + 20);
        Assert.Equal(
            UiStrings.Render(UiStrings.ScenarioDescriptionShortened, "en", shortWordThenPath[..limit]),
            Summary(shortWordThenPath).Description.Value);
    }

    [Fact]
    public void TheCutNeverSplitsACharacterWrittenAsTwoCodeUnits()
    {
        // An emoji straddling the limit: its first half is the last unit the screen would keep.
        string emoji = char.ConvertFromUtf32(0x1F4BE);
        string description = new string('a', ScenarioSummaryModel.DescriptionShownLength - 1) + emoji + "tail";

        string shown = Summary(description).Description.Value;

        Assert.False(shown.Contains(emoji[0]), "The cut left half of a character on the screen.");
        Assert.StartsWith(new string('a', ScenarioSummaryModel.DescriptionShownLength - 1) + "...", shown);
    }

    [Theory]
    [InlineData(null, ApplicationMessageKeys.DeviceWithoutVolume)]
    [InlineData("RAW", ApplicationMessageKeys.DeviceWithoutVolume)]
    [InlineData("exFAT", ApplicationMessageKeys.DeviceWithoutPath)]
    public void ADeviceNoProgramSavingFilesFindsIsWarnedAboutInTheRunsOwnWords(string? fileSystem, string key)
    {
        ScenarioSummaryModel summary = Summary("d", new DeviceProperties { FileSystem = fileSystem });

        Assert.Equal(UiStrings.Render(key, "en"), summary.Warning);
    }

    /// <summary>A folder chosen on the screen is a path, so a volume without a letter is found by it.</summary>
    [Fact]
    public void AFolderForTheDeviceTakesTheWarningAboutNoPathAway()
    {
        var volumeWithoutLetter = new DeviceProperties { FileSystem = "exFAT" };

        Assert.Null(Summary("d", volumeWithoutLetter, folder: @"C:\Tests\AppData").Warning);
        Assert.NotNull(Summary("d", volumeWithoutLetter, folder: "  ").Warning);

        // A folder does not give a device without a volume anything to mount.
        Assert.Equal(
            UiStrings.Render(ApplicationMessageKeys.DeviceWithoutVolume, "en"),
            Summary("d", new DeviceProperties(), folder: @"C:\Tests\AppData").Warning);
    }

    /// <summary>A device section the run will refuse has nothing to warn about here - the run says why.</summary>
    [Fact]
    public void NoDeviceSectionMeansNoWarning()
    {
        ScenarioSummaryModel summary = ScenarioSummaryModel.Of(new ScenarioMeta("n", "d", 1), null, null, "en")!;

        Assert.Null(summary.Warning);
    }

    /// <summary>The screen shows a summary again only when it changed, which needs it to compare by value.</summary>
    [Fact]
    public void TwoSummariesOfTheSameScenarioAreEqual()
    {
        Assert.Equal(Summary("d"), Summary("d"));
        Assert.NotEqual(Summary("d"), Summary("d", new DeviceProperties()));
    }
}
