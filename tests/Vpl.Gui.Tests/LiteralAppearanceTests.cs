using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that appearance is data: a view refers to a named value and never
/// writes a number.
/// </summary>
/// <remarks>
/// Written BEFORE the first screen, and that order is the whole point. A guard added
/// after the views exist finds rules already broken, and then it is something to
/// repair rather than something that protects - so the first screen would decide what
/// the guard has to tolerate instead of the other way round.
///
/// The view layer is prose. A margin of 7 where every sibling uses 8 breaks no build,
/// reddens no test and passes review - and becomes visible only after five screens,
/// by which point every one of them has to be touched to fix it.
///
/// Cut deliberately NARROW. It looks at properties known to carry design values and
/// not at every number in a file. The wide version, hunting for suspicious numbers,
/// is the guard that gets switched off within a week.
/// </remarks>
public sealed class LiteralAppearanceTests
{
    /// <summary>
    /// Properties that carry a design value. A number here belongs in the dictionary,
    /// never in a view.
    /// </summary>
    private static readonly string[] DesignProperties =
    [
        "Margin", "Padding",
        "FontSize", "FontWeight",
        "CornerRadius", "StrokeThickness", "BorderThickness",
        "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight",
        "Opacity", "Duration",
        "Background", "Foreground", "BorderBrush", "Fill", "Stroke",
    ];

    /// <summary>
    /// A value is fine when it points at a named value rather than spelling one out.
    /// </summary>
    private static readonly Regex NamedReference =
        new(@"^\{\s*(Static|Dynamic)Resource\s|^\{\s*TemplateBinding\s|^\{\s*Binding\s|^\{\s*ThemeResource\s",
            RegexOptions.Compiled);

    [Fact]
    public void NoViewSpellsOutADesignValue()
    {
        var offences = new List<string>();

        foreach (string file in ViewScan.Files())
        {
            string[] lines = File.ReadAllLines(file);
            for (int number = 0; number < lines.Length; number++)
            {
                foreach (string property in DesignProperties)
                {
                    foreach (Match match in Regex.Matches(lines[number], property + @"\s*=\s*""([^""]*)"""))
                    {
                        string value = match.Groups[1].Value.Trim();
                        if (value.Length == 0 || NamedReference.IsMatch(value))
                        {
                            continue;
                        }

                        offences.Add($"{Path.GetFileName(file)}:{number + 1} {property}=\"{value}\"");
                    }
                }
            }
        }

        Assert.Empty(offences);
    }

    [Fact]
    public void TheGuardActuallyReadsSomething()
    {
        // A guard scanning an empty set passes for the wrong reason and looks identical
        // to one that works. This project has already measured that failure once, in a
        // canary that read the real repository instead of the copy it was given.
        Assert.NotEmpty(ViewScan.Files());
    }

}
