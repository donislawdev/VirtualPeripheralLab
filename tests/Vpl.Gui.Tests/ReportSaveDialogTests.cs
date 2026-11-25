using Microsoft.Win32;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>What the dialog for saving a run report proposes before the person chooses.</summary>
public sealed class ReportSaveDialogTests
{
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

    [Theory]
    [InlineData("en", "run-report.json")]
    [InlineData("pl", "raport-przebiegu.json")]
    public void TheDialogProposesTheReportNameInTheScreenLanguage(string culture, string name)
    {
        SaveFileDialog dialog = ReportSaveDialog.For(culture);

        Assert.Equal(name, dialog.FileName);
        Assert.Contains("*.json", dialog.Filter, StringComparison.Ordinal);
        Assert.True(dialog.OverwritePrompt);
        Assert.True(dialog.AddExtension);
    }
}
