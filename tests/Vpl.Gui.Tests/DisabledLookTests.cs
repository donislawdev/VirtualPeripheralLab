using System.IO;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that a control which can go inert LOOKS inert.
/// </summary>
/// <remarks>
/// 🔴 THIS PROJECT HAS RENDERED THE DISABLED STATE WRONGLY TWICE, IN OPPOSITE
/// DIRECTIONS, AND NEITHER TIME DID A TEST NOTICE.
///
///   2026-08-18, OBS-14: a disabled Button came out WHITE beside two dark siblings.
///   2026-09-05, W6: a disabled TextBox came out IDENTICAL to an enabled one -
///   measured as ZERO differing pixels out of 27880 across the two controls.
///
/// Both have the same cause. The stock template answers IsEnabled=False with a trigger
/// of its own, and a Setter on the control cannot outrank a trigger inside the template
/// it is handed to. The value is set and never reaches the pixel.
///
/// ⚠️ THE SECOND ONE IS THE MORE DANGEROUS AND IT IS WHY THIS GUARD EXISTS. White is
/// ugly and obvious. Indistinguishable is invisible: the screen says every input has
/// gone inert while showing an input that looks perfectly ready to type into, and the
/// person clicks, types, and gets nothing. It went unseen for as long as it did because
/// there was no state on any screen where a text box was disabled - W6 created the
/// first one, and created it without a picture.
///
/// WHAT THIS GUARD CANNOT SEE. It reads the dictionary, so it settles that the trigger
/// is THERE and dims through our own named values. Whether the result is legible, and
/// whether it matches its nearest sibling, is a screenshot and a person - rule 13
/// section 8, and section 4 on why pixel comparison is refused.
/// </remarks>
public sealed class DisabledLookTests
{
    /// <summary>
    /// Control types this dictionary styles that a screen can put beyond use.
    /// </summary>
    /// <remarks>
    /// A list, so that styling a third control type is a decision written down here
    /// rather than a gap nobody meets until the screenshot that would have shown it is
    /// never taken.
    /// </remarks>
    private static readonly string[] InputsWeStyle = ["Button", "TextBox", "ListBox", "CheckBox"];

    /// <summary>
    /// The named values a disabled control is allowed to be dimmed with.
    /// </summary>
    /// <remarks>
    /// The trigger existing is not enough on its own: one that swapped in a colour of
    /// its own would satisfy "there is a trigger" and quietly leave the closed scale.
    /// </remarks>
    private static readonly string[] DimmingValues = ["OpacityDisabled", "TextDisabled"];

    [Fact]
    public void EveryInputWeStyleAnswersBeingDisabled()
    {
        foreach (string input in InputsWeStyle)
        {
            string block = StyleBlock(input);

            Assert.True(
                Regex.IsMatch(block, @"<Trigger\s+Property\s*=\s*""IsEnabled""\s+Value\s*=\s*""False""", RegexOptions.None, RegexLimit.Time),
                $"The {input} style answers IsMouseOver and not IsEnabled=False, so a disabled "
                + $"{input} keeps the look of one that is ready to use. That is how a disabled "
                + "TextBox came out pixel for pixel identical to an enabled one.");
        }
    }

    [Fact]
    public void ADisabledInputIsDimmedThroughTheClosedScale()
    {
        foreach (string input in InputsWeStyle)
        {
            string block = StyleBlock(input);
            int start = block.IndexOf("IsEnabled", StringComparison.Ordinal);
            string trigger = block[start..];

            string[] used = [.. DimmingValues.Where(name => trigger.Contains(name, StringComparison.Ordinal))];

            Assert.True(
                used.Length > 0,
                $"The disabled {input} is dimmed with something that is not "
                + string.Join(" or ", DimmingValues)
                + ". A control leaving the closed scale to say it is disabled is how a scale of "
                + "forty nine names becomes a scale of a thousand.");
        }
    }

    [Fact]
    public void TheBlocksThisGuardReadsAreReallyOneStyleEach()
    {
        // 🔴 THE FLOOR THAT MATTERS MOST HERE. Both blocks end up carrying a trigger
        // written with the SAME words, so an extraction that quietly returned the whole
        // file would find them for every control and pass while covering nothing. This
        // project has measured that exact shape: an anchor that occurred twice stopped
        // mutating anything and reported itself as tidy.
        foreach (string input in InputsWeStyle)
        {
            string block = StyleBlock(input);

            Assert.True(block.Length > 0, $"No style for {input} was found at all.");

            foreach (string other in InputsWeStyle.Where(name => name != input))
            {
                Assert.True(
                    !block.Contains($@"TargetType=""{other}""", StringComparison.Ordinal),
                    $"The block read for {input} also contains the {other} style, so one "
                    + "trigger would satisfy the assertions for both.");
            }
        }

        // And the dictionary really is on disk and really parsed, rather than read as an
        // empty string that nothing can violate.
        Assert.True(Dictionary().Contains("<ResourceDictionary", StringComparison.Ordinal));
    }

    /// <summary>
    /// The text of one type keyed style, from its opening tag to its own closing tag.
    /// </summary>
    /// <remarks>
    /// The first closing tag is the right one because no style in this dictionary
    /// contains another. A Setter.Value here holds a ControlTemplate, never a Style, and
    /// the one style referred to by name is defined earlier in the file rather than
    /// nested inside. The floor above is what keeps that assumption honest.
    /// </remarks>
    private static string StyleBlock(string targetType)
    {
        string text = Dictionary();
        var opening = new Regex($@"<Style\s+TargetType\s*=\s*""{targetType}""\s*>", RegexOptions.None, RegexLimit.Time);
        Match match = opening.Match(text);
        if (!match.Success)
        {
            return string.Empty;
        }

        int start = match.Index;
        int end = text.IndexOf("</Style>", start, StringComparison.Ordinal);

        return end < 0 ? string.Empty : text[start..(end + "</Style>".Length)];
    }

    private static string Dictionary() =>
        File.ReadAllText(Path.Combine(
            ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Theme", "Controls.xaml"));
}
