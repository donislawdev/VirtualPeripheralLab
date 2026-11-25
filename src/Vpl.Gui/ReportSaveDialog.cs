using Microsoft.Win32;

namespace Vpl.Gui;

/// <summary>The dialog that asks where a run report goes: what it proposes before the person chooses.</summary>
/// <remarks>
/// Built here rather than in the run screen so that what it proposes can be checked without a
/// window. The screen only shows it and writes the file the person picked.
///
/// 🔴 THE FIRST SAVE OPENS IN DOCUMENTS, NOT WHERE THE PROCESS STARTED (OBS-110). Without a folder
/// of its own the dialog opened in the working directory - C:\Windows\System32 for a program the
/// task scheduler started, the installation folder for a shortcut - and a run with administrator
/// rights, which creating a device needs, saved its report there without a word.
///
/// DefaultDirectory rather than InitialDirectory: it applies only when Windows has no recently
/// used folder for this program (CommonItemDialog.DefaultDirectory in the .NET documentation, read
/// 2026-11-25), so the folder the person saved to last time still comes first. InitialDirectory
/// would force Documents on every save. An account without a Documents folder gives an empty path
/// here, which leaves the choice to Windows as before.
/// </remarks>
public static class ReportSaveDialog
{
    /// <summary>A save dialog with the report's name and file type in the screen's language.</summary>
    public static SaveFileDialog For(string culture) => new()
    {
        Filter = UiStrings.Render(UiStrings.ReportFileFilter, culture),
        FileName = UiStrings.Render(UiStrings.ReportFileName, culture),
        AddExtension = true,
        OverwritePrompt = true,
        DefaultDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    };
}
