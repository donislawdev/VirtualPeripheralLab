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
    /// 425 lines of code, Views/RunScenarioWindow.xaml.cs. EtwIoMonitor.cs is next at 368.
    /// Down from 859 on 2026-12-22, when the device's executor and the run were split, and from 441 on
    /// 2026-12-24, when the question before a stop became a component two windows use.
    /// </summary>
    internal const int LongestShippedFile = 425;

    /// <summary>Four at 298 lines of code or more.</summary>
    internal const int ShippedFilesNearLongest = 4;

    /// <summary>
    /// 284 lines of markup, Gui/Theme/Controls.xaml - how the controls look, split on 2026-12-24 from
    /// Appearance.xaml, which keeps every design value the window uses. Blocks.xaml came of the same split.
    /// </summary>
    internal const int LongestShippedMarkupFile = 284;

    /// <summary>One at 199 lines of markup or more: the look of the controls itself.</summary>
    internal const int MarkupFilesNearLongest = 1;

    /// <summary>
    /// 766 lines of code, Vpl.Core.Tests/Scenarios/TimelineTests.cs. ScenarioRunTests.cs is next at 743
    /// and CommandSurfaceTests.cs at 692.
    /// </summary>
    internal const int LongestTestFile = 766;

    /// <summary>Three at 537 lines of code or more.</summary>
    internal const int TestFilesNearLongest = 3;
}
