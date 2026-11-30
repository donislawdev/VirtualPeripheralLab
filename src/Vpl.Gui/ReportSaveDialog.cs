using System.IO;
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
///
/// TWO KINDS OF FILE SINCE 2026-11-30 (ADR-63): the JSON run report, and the same run as a JUnit
/// XML test report - the one `vpl run --junit` writes. The proposed name carries no extension, so
/// the dialog adds the one of the type the person picks (FileDialog.DefaultExt in the .NET
/// documentation, read 2026-11-30: the extension comes from the selected filter, DefaultExt only
/// when the filter has none).
/// </remarks>
public static class ReportSaveDialog
{
    /// <summary>What a saved report is written as.</summary>
    public enum Format
    {
        /// <summary>The JSON run report, the same document `vpl run` writes to its data channel.</summary>
        Json,

        /// <summary>The run as a JUnit XML test report.</summary>
        JUnit,
    }

    /// <summary>The position of the JUnit type in the filter, counted from one as the dialog counts.</summary>
    private const int JUnitFilterIndex = 2;

    /// <summary>A save dialog with the report's name and file types in the screen's language.</summary>
    public static SaveFileDialog For(string culture) => new()
    {
        Filter = UiStrings.Render(UiStrings.ReportFileFilter, culture),
        FileName = UiStrings.Render(UiStrings.ReportFileName, culture),
        DefaultExt = ".json",
        AddExtension = true,
        OverwritePrompt = true,
        DefaultDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    };

    /// <summary>What to write, from the type the person picked and the name they ended with.</summary>
    /// <remarks>
    /// 🔴 THE EXTENSION OF THE NAME WINS OVER THE TYPE IN THE LIST. A person who typed results.xml
    /// with the JSON type still selected would otherwise get JSON in a file every CI system opens as
    /// JUnit and rejects. The file has to be what its name says. Only a name with neither extension -
    /// under "All files" - falls back to the type picked, and an unknown type to JSON, the report the
    /// screen has always saved.
    /// </remarks>
    public static Format FormatOf(int filterIndex, string path)
    {
        string extension = Path.GetExtension(path ?? string.Empty);

        if (string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase))
        {
            return Format.JUnit;
        }

        if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
        {
            return Format.Json;
        }

        return filterIndex == JUnitFilterIndex ? Format.JUnit : Format.Json;
    }
}
