namespace Vpl.Structure.Tests;

/// <summary>
/// The six numbers the file ratchet holds, and the record of why each stands where it does.
///
/// Lines of code, not lines: comments and blank lines are free, in C# and in markup alike, and
/// <see cref="CodeShape"/> says exactly what counts. This project keeps its reasons beside its code
/// on purpose, and a ceiling on raw lines would be a ceiling on explaining - the project these
/// guards come from recorded sessions shortening a fresh comment to fit under its number.
///
/// The ceilings are the largest file in each pool on 2026-12-21, the day the ratchet was added, with
/// the two text catalogues named in <see cref="ShapeCeilings.Exemptions"/> left out. The counts are
/// how many files stood within 70% of that ceiling - <see cref="ShapeCeilings.NearShare"/> - so the
/// band follows its ceiling down instead of going quiet under it.
/// </summary>
internal static class SizeCeilings
{
    internal const string ShippedFileLength = "shipped file length";
    internal const string ShippedMarkupLength = "shipped markup file length";
    internal const string TestFileLength = "test file length";

    /// <summary>
    /// 859 lines of code, Iscsi/IscsiDeviceExecutor.cs. WindowsStorage.cs is next at about 700 and
    /// Runs/ScenarioRun.cs at 528.
    /// </summary>
    internal const int LongestShippedFile = 859;

    /// <summary>Two at 616 lines of code or more: IscsiDeviceExecutor.cs and WindowsStorage.cs.</summary>
    internal const int ShippedFilesNearLongest = 2;

    /// <summary>
    /// 323 lines of markup, Gui/Theme/Appearance.xaml - every design value the window uses, in one
    /// dictionary. The longest view, GalleryWindow.xaml, is at 165.
    /// </summary>
    internal const int LongestShippedMarkupFile = 323;

    /// <summary>One at 227 lines of markup or more: the theme itself.</summary>
    internal const int MarkupFilesNearLongest = 1;

    /// <summary>
    /// 766 lines of code, Vpl.Core.Tests/Scenarios/TimelineTests.cs. ScenarioRunTests.cs is next at 743
    /// and CommandSurfaceTests.cs at 692.
    /// </summary>
    internal const int LongestTestFile = 766;

    /// <summary>Three at 537 lines of code or more.</summary>
    internal const int TestFilesNearLongest = 3;
}
