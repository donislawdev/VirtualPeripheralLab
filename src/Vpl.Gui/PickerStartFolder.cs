using System.IO;

namespace Vpl.Gui;

/// <summary>
/// The folder a file picker opens in - the decision behind Views.FilePathRow, without the dialog.
/// </summary>
/// <remarks>
/// A scenario picker opens in the scenario library that ships next to the program, so a person
/// who has just installed or unpacked the tool finds the ready scenarios on the first click.
/// Once the person picked a file, the next pick in the same row opens where that file was:
/// somebody working through their own scenarios is not sent back to the library each time.
///
/// The dialog is told the folder outright rather than offered it as a default. A default
/// gives way to the folder Windows remembers for the program, and Windows remembers it by the
/// name of the executable - so after a run of the unpacked archive, the installed program
/// opened in the archive's folder rather than in its own library.
///
/// Nothing here comes from the path in the field: it may name a folder on a network share,
/// and asking about it would be file system work on the interface thread (threat model 5a,
/// R11). The folder of a file just picked needs no question, and the library is the
/// program's own folder.
/// </remarks>
public static class PickerStartFolder
{
    /// <summary>
    /// The name of the scenario library folder next to the program. The release packages it
    /// under this name - "library" in packaging/components.json.
    /// </summary>
    public const string LibraryFolderName = "scenarios";

    /// <summary>The scenario library next to the running program, whether or not it exists.</summary>
    public static string Library => Path.Combine(AppContext.BaseDirectory, LibraryFolderName);

    /// <summary>The folder the picker should open in, or null to leave it to Windows.</summary>
    /// <param name="chosenBefore">The folder of the file last picked in this row, or null.</param>
    /// <param name="library">The library to open in when nothing was picked yet, or null for a row that has none.</param>
    /// <param name="exists">Whether a folder exists. A development build has no library next to it.</param>
    public static string? Choose(string? chosenBefore, string? library, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);

        if (!string.IsNullOrEmpty(chosenBefore))
        {
            return chosenBefore;
        }

        return !string.IsNullOrEmpty(library) && exists(library) ? library : null;
    }
}
