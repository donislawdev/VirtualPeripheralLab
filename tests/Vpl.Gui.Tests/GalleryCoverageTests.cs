using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the rule that the gallery really is the catalogue it claims to be.
/// </summary>
/// <remarks>
/// Rule 13 section 8 sends every new control to the gallery in all its states, and
/// section 3 lists the states: normal, hovered, active, disabled, WITH AN ERROR, IN
/// PROGRESS, empty and overlong. Two of those eight arrived with W6 and went to the
/// device screen without reaching this one, which is how the catalogue came to be
/// missing exactly the states the rule that created it names.
///
/// 🔴 WHY A GUARD RATHER THAN THE HABIT OF REMEMBERING. Nothing about a missing entry
/// is visible: the gallery still renders, still looks right, and still passes every
/// other test. A catalogue that has quietly stopped matching the thing it catalogues
/// is worse than no catalogue, because the screenshot taken from it reads as proof.
///
/// ⚠️ WHAT THIS GUARD CANNOT SEE, written down rather than left to be discovered. It
/// compares VOCABULARY - which roles and which controls appear on both sides - and not
/// appearance. A gallery entry showing the right control with the wrong words, or the
/// right words in a layout that comes apart, passes here and is caught only by a person
/// looking at a screenshot. That is deliberate: section 4 rejects pixel comparison,
/// because a guard that cries wolf teaches people to switch it off.
/// </remarks>
public sealed class GalleryCoverageTests
{
    /// <summary>
    /// The named text roles a device screen wears.
    /// </summary>
    /// <remarks>
    /// A LIST rather than a count or a floor, so that adding a role is a decision
    /// somebody writes down here. A count would let a new role in as long as an old one
    /// left, which is the shape of a threshold that stops measuring what it was for.
    /// </remarks>
    /// <remarks>
    /// ⚠️ ToolWindow JOINED THE LIST ON 2026-09-12 AND IT IS NOT A TEXT ROLE. It is the
    /// window's own style - how a window sizes itself, how far it may grow, and what it
    /// is painted with - and it is named here because this guard reads every named style
    /// a device screen wears, not only the ones about text. 🔴 The catalogue shows it in
    /// the one way a window style CAN be shown: the gallery is itself a window wearing
    /// it. A window is not a control that can be placed inside a catalogue of controls,
    /// so an entry for it would have to be a picture of a window inside a window.
    /// </remarks>
    private static readonly string[] NamedTextRoles = ["TextReadingBlock", "TextResidueLine", "ToolWindow"];

    /// <summary>
    /// The controls a person can tell apart by looking, and therefore the ones a
    /// catalogue is about.
    /// </summary>
    /// <remarks>
    /// Deliberately not every element in the file. A StackPanel, a Border or a
    /// DataTemplate has no appearance of its own to catalogue, so requiring them here
    /// would be noise, and noise is what gets a guard switched off.
    /// </remarks>
    private static readonly string[] CatalogueableControls = ["Button", "TextBox", "TextBlock", "ItemsControl"];

    /// <summary>Controls that can go inert, and so have a disabled look to show.</summary>
    private static readonly string[] InputsWithADisabledLook = ["Button", "TextBox"];

    [Fact]
    public void EveryNamedTextRoleADeviceScreenWearsIsInTheGallery()
    {
        HashSet<string> onDeviceScreens = NamedStyles(DeviceScreens());
        HashSet<string> inTheGallery = NamedStyles([GalleryFile()]);

        // Equality, not containment. If a screen stops using a role the list has to
        // lose it too, otherwise this guard slowly becomes a list of things that used
        // to matter while still reading as current.
        Assert.True(
            onDeviceScreens.SetEquals(NamedTextRoles),
            "The device screens wear: " + Join(onDeviceScreens)
            + " - this guard expects exactly: " + Join(NamedTextRoles)
            + ". Add the new role to NamedTextRoles AND to the gallery.");

        string[] missing = [.. onDeviceScreens.Except(inTheGallery).Order()];
        Assert.True(
            missing.Length == 0,
            "A device screen wears a text role the gallery does not show: " + Join(missing)
            + ". Rule 13 section 8 puts every new control on the gallery in all its states.");
    }

    [Fact]
    public void EveryControlADeviceScreenShowsIsInTheGallery()
    {
        HashSet<string> onDeviceScreens = ControlsUsed(DeviceScreens());
        HashSet<string> inTheGallery = ControlsUsed([GalleryFile()]);

        string[] missing = [.. onDeviceScreens.Except(inTheGallery).Order()];
        Assert.True(
            missing.Length == 0,
            "A device screen shows a control the gallery does not: " + Join(missing)
            + ". The catalogue has to carry it before a screenshot of the catalogue proves anything.");
    }

    [Fact]
    public void TheGalleryShowsEveryInputInItsDisabledState()
    {
        string gallery = File.ReadAllText(GalleryFile());

        // 🔴 THE STATE THIS PROJECT HAS MEASURED TWICE AND GOT WRONG BOTH TIMES. A
        // disabled Button came out WHITE beside two dark siblings, because a trigger
        // inside the stock template outranks a Setter on the control. A disabled TextBox
        // came out IDENTICAL to an enabled one - measured 2026-09-05 as zero differing
        // pixels out of 27880 - which is the same fault wearing the opposite disguise.
        // Neither was visible to any test. Both were obvious on one screenshot.
        var absent = new List<string>();
        foreach (string input in InputsWithADisabledLook)
        {
            if (!Regex.IsMatch(gallery, "<" + input + @"\b[^>]*?IsEnabled\s*=\s*""False""", RegexOptions.Singleline))
            {
                absent.Add(input);
            }
        }

        Assert.True(
            absent.Count == 0,
            "The gallery shows no disabled " + Join(absent)
            + ". A disabled control is the state this project has twice rendered wrongly "
            + "without a single test noticing.");

        // The floor that stops this passing for the wrong reason: an input shown ONLY
        // disabled proves nothing, because the fault is always a DIFFERENCE that failed
        // to appear. Both states have to be on the screen to be compared.
        var neverEnabled = new List<string>();
        foreach (string input in InputsWithADisabledLook)
        {
            string[] tags = [.. Regex.Matches(gallery, "<" + input + @"\b[^>]*>", RegexOptions.Singleline)
                .Select(match => match.Value)];

            if (!tags.Any(tag => !tag.Contains("IsEnabled", StringComparison.Ordinal)))
            {
                neverEnabled.Add(input);
            }
        }

        Assert.True(
            neverEnabled.Count == 0,
            "The gallery shows no ordinary, enabled " + Join(neverEnabled)
            + ", so the disabled one has nothing to be compared against.");
    }

    [Fact]
    public void TheGuardIsLookingAtBothSidesBeforeItFindsNothingWrong()
    {
        // Every assertion above is a set difference, and a set difference over nothing
        // is empty. This project has measured that failure twice: a canary reading the
        // real repository instead of the copy it was handed, and a guard whose floor
        // stood on a count that one class satisfied on its own.
        string[] screens = DeviceScreens();
        Assert.True(screens.Length >= 2, "Fewer device screens than this project has.");
        Assert.True(File.Exists(GalleryFile()), "The gallery view was not found.");

        Assert.True(
            NamedStyles(screens).Count > 0,
            "No device screen names a style at all, so the role comparison compares nothing.");
        Assert.True(
            ControlsUsed([GalleryFile()]).Count >= CatalogueableControls.Length,
            "The gallery carries fewer control kinds than this guard knows about.");
    }

    private static readonly Regex NamedStyle =
        new(@"Style\s*=\s*""\{\s*StaticResource\s+([A-Za-z0-9_]+)\s*\}""", RegexOptions.Compiled);

    private static HashSet<string> NamedStyles(IEnumerable<string> files)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in files)
        {
            foreach (Match match in NamedStyle.Matches(File.ReadAllText(file)))
            {
                found.Add(match.Groups[1].Value);
            }
        }

        return found;
    }

    private static HashSet<string> ControlsUsed(IEnumerable<string> files)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            foreach (string control in CatalogueableControls)
            {
                if (Regex.IsMatch(text, "<" + control + @"[\s>]"))
                {
                    found.Add(control);
                }
            }
        }

        return found;
    }

    /// <summary>Every view except the catalogue itself.</summary>
    private static string[] DeviceScreens() =>
        [.. ViewScan.Files().Where(path =>
            !Path.GetFileName(path).Equals("GalleryWindow.xaml", StringComparison.OrdinalIgnoreCase))];

    private static string GalleryFile() =>
        Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "Views", "GalleryWindow.xaml");

    private static string Join(IEnumerable<string> names) =>
        string.Join(", ", names.DefaultIfEmpty("(nothing)"));
}
