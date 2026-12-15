using System.IO;
using System.Text.Json;
using Vpl.Gui;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>Where a file picker opens - the scenario library first, then where the person last picked.</summary>
public sealed class PickerStartFolderTests
{
    private const string Library = @"C:\Program Files\Virtual Peripheral Lab\scenarios";
    private const string Chosen = @"D:\work\my-scenarios";

    /// <summary>
    /// The installed program opened its scenario picker somewhere other than its own library
    /// (2026-12-15, after the first release): with no folder named, Windows used the one it
    /// remembered for an executable of that name, which was the unpacked archive's.
    /// </summary>
    [Fact]
    public void AFirstPickOpensInTheLibrary() =>
        Assert.Equal(Library, PickerStartFolder.Choose(null, Library, _ => true));

    [Fact]
    public void APickAfterAPickOpensWhereTheLastFileWas() =>
        Assert.Equal(Chosen, PickerStartFolder.Choose(Chosen, Library, _ => true));

    /// <summary>A development build has no library next to it, and then Windows chooses.</summary>
    [Fact]
    public void AMissingLibraryLeavesTheFolderToWindows() =>
        Assert.Null(PickerStartFolder.Choose(null, Library, _ => false));

    /// <summary>A row for another kind of file - the application under test - has no library.</summary>
    [Fact]
    public void ARowWithoutALibraryLeavesTheFolderToWindows() =>
        Assert.Null(PickerStartFolder.Choose(null, null, _ => throw new InvalidOperationException("nothing to ask about")));

    /// <summary>The folder just picked is not asked about: it may be a network share, and it existed a moment ago.</summary>
    [Fact]
    public void TheFolderOfAPickedFileIsNotAskedAbout() =>
        Assert.Equal(Chosen, PickerStartFolder.Choose(Chosen, Library, _ => throw new InvalidOperationException("asked about the folder")));

    [Fact]
    public void TheLibraryIsTheFolderNextToTheProgram() =>
        Assert.Equal(
            Path.Combine(AppContext.BaseDirectory, PickerStartFolder.LibraryFolderName),
            PickerStartFolder.Library);

    /// <summary>The release puts the library under the name the register gives it, and the picker looks for that name.</summary>
    [Fact]
    public void TheLibraryNameIsTheOneTheReleasePackagesItUnder()
    {
        string register = Path.Combine(ViewScan.RepositoryRoot(), "packaging", "components.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(register));

        Assert.Equal(PickerStartFolder.LibraryFolderName, document.RootElement.GetProperty("library").GetString());
    }
}
