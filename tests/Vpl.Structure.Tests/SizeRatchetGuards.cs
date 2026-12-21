using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// A ceiling on how long a file may get, set at what the longest one is today.
///
/// Added 2026-12-21 on the owner's decision, with the shape guards in <see cref="CodeShapeGuards"/>,
/// on the model of Better Windows Services, which took the idea from a Go codebase. <b>The method
/// transfers, none of the numbers do</b> - these come from measuring this tree.
///
/// <b>The point is the direction, not the number.</b> Nothing here says a file of eight hundred
/// lines of code is a good length - it says the longest file in this product is that long and may
/// not become one line longer. Adding to the longest file means splitting it first, which is the
/// conversation this guard exists to force. Numbers may only ever go down, and lowering one is the
/// reward for doing the work.
///
/// <b>Lines of code, not lines</b>, see <see cref="SizeCeilings"/>: a comment never moves a number.
///
/// <b>Exact, not within a margin.</b> <see cref="TheCeilingsHaveNotBeenLeftBehindByTheCode"/> asks
/// for equality and says the number to set. The project this follows ran its file ratchet with a
/// hundred lines of slack first, and recorded at least five times that a ceiling had been left
/// standing above the file it held - each found by a mutation run, never by the test.
///
/// <b>Why this is worth less than the other guards, said out loud.</b> Length is a poor measure
/// of tangle: a long file of flat, well-named methods is fine and a short one can be impossible.
/// What it does measure exactly is growth, and growth is what nobody notices. The tangle is what
/// the method ceilings in <see cref="CodeShapeGuards"/> are for.
/// </summary>
public sealed class SizeRatchetGuards
{
    private static readonly ShapeAxis ShippedFiles = new(
        SizeCeilings.ShippedFileLength, "lines of code",
        "SizeCeilings." + nameof(SizeCeilings.LongestShippedFile), SizeCeilings.LongestShippedFile,
        "SizeCeilings." + nameof(SizeCeilings.ShippedFilesNearLongest), SizeCeilings.ShippedFilesNearLongest,
        ShapeAxis.Share(SizeCeilings.LongestShippedFile, ShapeCeilings.NearShare),
        "Split it, or move a piece of it somewhere it belongs",
        () => Lengths(CodeShape.Shipped.Files));

    private static readonly ShapeAxis MarkupFiles = new(
        SizeCeilings.ShippedMarkupLength, "lines of markup",
        "SizeCeilings." + nameof(SizeCeilings.LongestShippedMarkupFile), SizeCeilings.LongestShippedMarkupFile,
        "SizeCeilings." + nameof(SizeCeilings.MarkupFilesNearLongest), SizeCeilings.MarkupFilesNearLongest,
        ShapeAxis.Share(SizeCeilings.LongestShippedMarkupFile, ShapeCeilings.NearShare),
        "Markup has no seam a compiler will show you, so the split is a resource dictionary merged in - and " +
        "neither half of the theme can be loaded on its own, so check the window still draws rather than " +
        "trusting a green build",
        () => Lengths(CodeShape.Markup));

    private static readonly ShapeAxis TestFiles = new(
        SizeCeilings.TestFileLength, "lines of code",
        "SizeCeilings." + nameof(SizeCeilings.LongestTestFile), SizeCeilings.LongestTestFile,
        "SizeCeilings." + nameof(SizeCeilings.TestFilesNearLongest), SizeCeilings.TestFilesNearLongest,
        ShapeAxis.Share(SizeCeilings.LongestTestFile, ShapeCeilings.NearShare),
        "A test nobody can read is a test nobody checks, and this project leans on them harder than most - split it",
        () => Lengths(CodeShape.Testing.Files));

    /// <summary>The three file axes, for the exemption check. Declared after them, so they exist when this is built.</summary>
    internal static readonly ShapeAxis[] Axes = [ShippedFiles, MarkupFiles, TestFiles];

    [Fact]
    public void NoShippedFileIsLongerThanTheLongestOneWas()
    {
        var verdict = ShippedFiles.OverVerdict();

        Assert.True(verdict is null, verdict);
    }

    [Fact]
    public void NoShippedMarkupFileIsLongerThanTheLongestOneWas()
    {
        var verdict = MarkupFiles.OverVerdict();

        Assert.True(verdict is null, verdict);
    }

    [Fact]
    public void NoTestFileIsLongerThanTheLongestOneWas()
    {
        var verdict = TestFiles.OverVerdict();

        Assert.True(verdict is null, verdict);
    }

    [Fact]
    public void NotMoreFilesAreLongThanWereLong()
    {
        // The second dial, and the one that catches what the first cannot: everything creeping
        // towards the ceiling at once without any single file crossing it. "Long" is 70% of the
        // ceiling, so the band follows its ceiling down instead of going quiet under it.
        var verdicts = new[] { ShippedFiles, MarkupFiles, TestFiles }.Select(axis => axis.CrowdVerdict()).OfType<string>().ToArray();

        Assert.True(verdicts.Length == 0, string.Join(Environment.NewLine + Environment.NewLine, verdicts));
    }

    [Fact]
    public void TheCeilingsHaveNotBeenLeftBehindByTheCode()
    {
        // A ratchet that is never tightened is a ceiling nobody is under.
        var verdicts = new[] { ShippedFiles, MarkupFiles, TestFiles }.Select(axis => axis.UnderVerdict()).OfType<string>().ToArray();

        Assert.True(verdicts.Length == 0, string.Join(Environment.NewLine + Environment.NewLine, verdicts));
    }

    private static IEnumerable<ShapeItem> Lengths(IEnumerable<ShapeFile> files) =>
        files.Select(file => new ShapeItem(file.Name, file.Name, file.CodeLines));
}
