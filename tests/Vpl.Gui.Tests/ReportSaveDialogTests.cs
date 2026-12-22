using Microsoft.Win32;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>What the dialog for saving a run report proposes before the person chooses.</summary>
public sealed class ReportSaveDialogTests
{
    /// <summary>
    /// A character that turns the writing direction round could make the sentence under the button
    /// name another file than the one written, so it is shown as a visible stand in.
    /// </summary>
    [Fact]
    public void TheSentenceAboutASavedReportCannotBeRearrangedByThePath()
    {
        string path = "C:/reports/a" + (char)0x202E + "nosj.txt";

        foreach (string culture in (string[])["en", "pl"])
        {
            string shown = UiStrings.Render(UiStrings.ReportSaved, culture, path);

            Assert.Contains("C:/reports/a" + (char)0xFFFD + "nosj.txt", shown, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// OBS-110, measured on the test machine: with no folder of its own the dialog opened in the
    /// process's working directory - C:\Windows\System32 for a program started by the task
    /// scheduler - and a run with administrator rights saved its report there without a word.
    /// </summary>
    [Fact]
    public void TheFirstSaveOpensInTheDocumentsFolderRatherThanWhereTheProcessStarted()
    {
        SaveFileDialog dialog = ReportSaveDialog.For("en");

        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), dialog.DefaultDirectory);
    }

    /// <summary>
    /// The folder the person saved to last time wins over the default. InitialDirectory would
    /// force one folder on every save and throw that memory away.
    /// </summary>
    [Fact]
    public void TheFolderThePersonUsedLastTimeIsNotOverridden() =>
        Assert.True(string.IsNullOrEmpty(ReportSaveDialog.For("en").InitialDirectory));

    /// <summary>
    /// The name carries no extension, so the dialog adds the one of the type the person picks -
    /// JSON first, the JUnit report second (ADR-63).
    /// </summary>
    [Theory]
    [InlineData("en", "run-report")]
    [InlineData("pl", "raport-przebiegu")]
    public void TheDialogProposesTheReportNameInTheScreenLanguage(string culture, string name)
    {
        SaveFileDialog dialog = ReportSaveDialog.For(culture);

        Assert.Equal(name, dialog.FileName);
        // WPF keeps the extension without its dot, whatever it was given.
        Assert.Equal("json", dialog.DefaultExt);
        Assert.StartsWith(UiStrings.Render(UiStrings.ReportFileFilter, culture).Split('|')[0], dialog.Filter, StringComparison.Ordinal);
        Assert.Equal("*.json", dialog.Filter.Split('|')[1]);
        Assert.Equal("*.xml", dialog.Filter.Split('|')[3]);
        Assert.True(dialog.OverwritePrompt);
        Assert.True(dialog.AddExtension);
    }

    /// <summary>The file is what its name says. Only a name with neither extension follows the type picked.</summary>
    [Theory]
    [InlineData(1, @"C:\r\run-report.json", ReportSaveDialog.Format.Json)]
    [InlineData(2, @"C:\r\run-report.xml", ReportSaveDialog.Format.JUnit)]
    [InlineData(1, @"C:\r\results.XML", ReportSaveDialog.Format.JUnit)]
    [InlineData(2, @"C:\r\results.json", ReportSaveDialog.Format.Json)]
    [InlineData(3, @"C:\r\results.txt", ReportSaveDialog.Format.Json)]
    [InlineData(2, @"C:\r\results.txt", ReportSaveDialog.Format.JUnit)]
    [InlineData(3, @"C:\r\results", ReportSaveDialog.Format.Json)]
    public void TheFormatFollowsTheExtensionThenTheTypePicked(int filterIndex, string path, ReportSaveDialog.Format expected) =>
        Assert.Equal(expected, ReportSaveDialog.FormatOf(filterIndex, path));
}
