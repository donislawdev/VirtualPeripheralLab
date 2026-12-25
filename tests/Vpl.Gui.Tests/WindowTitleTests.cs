using System.IO;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that a window's title says WHICH window it is.
/// </summary>
/// <remarks>
/// 🔴 THIS IS A GUARD OVER AN INSTRUMENT, NOT OVER A NICETY. `tools/zrzut-okna.ps1`
/// prints the captured window's title as proof of which window it caught. Until
/// 2026-09-05 all three screens answered "Virtual Peripheral Lab", so that proof
/// separated nothing.
///
/// Measured on 2026-08-23 and recorded as OBS-31: a run photographed the GALLERY while
/// asking for the preview screen, and reported full success - handle, title and size all
/// present and all correct. The only thing that differed between the two windows was
/// their SIZE, which nothing compares. A session trusting that printout inspects the
/// wrong screen and marks it checked.
///
/// ⚠️ WHY THE TITLES ARE COMPOSED RATHER THAN WRITTEN OUT THREE TIMES. Three separate
/// title sentences could drift from the screens they name, and two of them could quietly
/// become identical again by a copy and paste - which is the fault this repairs, restored
/// by the repair. Deriving each title from its screen's heading makes disagreement
/// impossible, and leaves this guard one thing to check rather than three.
///
/// WHAT THIS GUARD CANNOT SEE: whether the window on screen really carries the title this
/// function returns. That needs a desktop and an interface thread. It is answered by the
/// screenshot tool, which now refuses a capture whose title is not the one asked for.
/// </remarks>
public sealed class WindowTitleTests
{
    /// <summary>
    /// Every screen, named by the heading its title is built from.
    /// </summary>
    /// <remarks>
    /// A list rather than a count, so a fourth screen has to be written down here. A
    /// count would let a new screen in as long as an old one left.
    /// </remarks>
    private static readonly string[] ScreenHeadings =
    [
        UiStrings.GalleryHeading,
        UiStrings.PreviewHeading,
        UiStrings.CreateHeading,
        UiStrings.RunHeading,
        UiStrings.ConsentHeading,
        ManualStrings.Heading,
    ];

    [Fact]
    public void NoTwoScreensCarryTheSameTitle()
    {
        foreach (string culture in UiStrings.Languages.Keys)
        {
            string[] titles = [.. ScreenHeadings.Select(heading => UiStrings.WindowTitleFor(heading, culture))];

            // Equality on the count, not "more than one". Two screens sharing a title is
            // the whole defect, and a set smaller than the list is exactly that.
            Assert.True(
                titles.Distinct(StringComparer.Ordinal).Count() == titles.Length,
                $"In '{culture}' the screens do not have distinct titles: {string.Join(" | ", titles)}");
        }
    }

    [Fact]
    public void EveryTitleNamesItsOwnScreenAndTheProduct()
    {
        foreach (string culture in UiStrings.Languages.Keys)
        {
            string product = UiStrings.Render(UiStrings.WindowTitle, culture);

            foreach (string heading in ScreenHeadings)
            {
                string title = UiStrings.WindowTitleFor(heading, culture);
                string screen = UiStrings.Render(heading, culture);

                Assert.True(
                    title.Contains(screen, StringComparison.Ordinal),
                    $"The title '{title}' does not name the screen '{screen}' it belongs to.");

                Assert.True(
                    title.Contains(product, StringComparison.Ordinal),
                    $"The title '{title}' does not name the product.");
            }
        }
    }

    [Fact]
    public void ATitleIsRenderedRatherThanLeftAsAPlaceholder()
    {
        // 🔴 THE HALF THAT WOULD HAVE PASSED SILENTLY. Until 2026-09-05 this catalogue's
        // Render never called Format, so a sentence carrying {0} came back carrying {0}.
        // The command line half had the identical hole and the audit named it S-15. W3
        // repaired that side and left this one, because no interface sentence took an
        // argument yet. The window title is the first that does.
        //
        // Without this assertion every other test here still passes: a title reading
        // "{0} - {1}" is distinct from nothing, names no screen, and the Contains checks
        // above would catch the second part but not say why.
        foreach (string culture in UiStrings.Languages.Keys)
        {
            foreach (string heading in ScreenHeadings)
            {
                string title = UiStrings.WindowTitleFor(heading, culture);

                Assert.True(
                    !title.Contains('{') && !title.Contains('}'),
                    $"The title '{title}' still carries a placeholder, so Render did not format it.");
            }
        }
    }

    [Fact]
    public void RenderFormatsWhatItIsGivenAndSurvivesWhatItCannot()
    {
        // The positive half: an argument reaches the sentence.
        Assert.Equal(
            "one - two",
            UiStrings.Render(UiStrings.WindowTitleFormat, "en", "one", "two"));

        // 🔴 THE NEGATIVE HALF, AND IT IS THE ONE THAT MATTERS FOR EVERY OTHER SENTENCE
        // IN THE CATALOGUE. Formatting now runs over text that was never meant for it,
        // so a sentence whose braces are ordinary punctuation must come back whole rather
        // than throwing. Without this, adding formatting would be a change that quietly
        // put every existing message one bad brace away from an exception.
        string plain = UiStrings.Render(UiStrings.GalleryHeading, "en");
        Assert.Equal("Control gallery", plain);
    }

    /// <summary>
    /// Which heading each window actually hands to the title, read from its own file.
    /// </summary>
    /// <remarks>
    /// 🔴 THE GAP THE ASSERTIONS ABOVE LEAVE, AND IT IS THE WHOLE DEFECT IF LEFT OPEN.
    /// They prove the FUNCTION returns three distinct titles. They say nothing about
    /// whether each WINDOW passes its own heading to it - and a window passing the
    /// gallery's heading would put us back exactly where OBS-31 started, with two
    /// screens answering the same name, while every assertion above stayed green.
    ///
    /// Read from the file rather than by constructing the windows: a Window needs a
    /// desktop and a single threaded apartment, and this project has already measured
    /// that a test process cannot bring one forward - it photographed the wallpaper.
    /// </remarks>
    private static readonly (string File, string ExpectedHeading)[] ScreensAndTheirHeadings =
    [
        ("GalleryWindow.xaml.cs", nameof(UiStrings.GalleryHeading)),
        ("PreviewDeviceWindow.xaml.cs", nameof(UiStrings.PreviewHeading)),
        ("CreateDeviceWindow.xaml.cs", nameof(UiStrings.CreateHeading)),
        ("RunScenarioWindow.xaml.cs", nameof(UiStrings.RunHeading)),
        ("ConsentWindow.xaml.cs", nameof(UiStrings.ConsentHeading)),
    ];

    [Fact]
    public void EveryWindowHandsItsOwnHeadingToTheTitle()
    {
        var used = new List<string>();

        foreach ((string file, string expected) in ScreensAndTheirHeadings)
        {
            string path = Path.Combine(
                ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Views", file);

            Assert.True(File.Exists(path), $"{file} was not found, so this guard checked nothing.");

            Match match = Regex.Match(
                File.ReadAllText(path),
                @"WindowTitleFor\(\s*UiStrings\.([A-Za-z0-9_]+)",
                RegexOptions.None,
                RegexLimit.Time);

            Assert.True(match.Success, $"{file} does not build its title through WindowTitleFor.");

            string actual = match.Groups[1].Value;
            Assert.True(
                actual == expected,
                $"{file} titles itself with {actual} rather than with its own {expected}.");

            used.Add(actual);
        }

        // The same equality as above, one layer down: three windows, three headings.
        Assert.True(
            used.Distinct(StringComparer.Ordinal).Count() == used.Count,
            "Two windows title themselves with the same heading: " + string.Join(", ", used));
    }

    [Fact]
    public void TheGuardIsComparingMoreThanOneScreenInMoreThanOneLanguage()
    {
        // Every assertion above loops. A loop over one screen finds no two alike, and a
        // loop over zero finds nothing at all - both look exactly like success. This
        // project has measured that shape twice in its document guards.
        Assert.True(ScreenHeadings.Length >= 5, "This project has five windows.");
        Assert.True(UiStrings.Languages.Count >= 2, "This project carries two languages.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string heading in ScreenHeadings)
        {
            Assert.True(seen.Add(heading), $"The screen list names {heading} twice.");
            Assert.False(
                UiStrings.Render(heading, "en").StartsWith('['),
                $"The heading {heading} has no sentence, so its title proves nothing.");
        }
    }
}
