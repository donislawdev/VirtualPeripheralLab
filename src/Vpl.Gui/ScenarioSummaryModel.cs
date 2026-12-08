using System.Text;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Gui;

/// <summary>One line of the scenario summary: a field and its value, both ready to show.</summary>
/// <remarks>
/// A record of its own beside the run's facts, for the reason RunFactRow gives: the shared row
/// template asks only for the two names, and a type borrowed from the result card would teach it a
/// second meaning.
/// </remarks>
public sealed record ScenarioFact(string Field, string Value);

/// <summary>What a scenario says about itself, and whether a program saving files will find its device.</summary>
/// <param name="Name">The scenario's name, as its file writes it.</param>
/// <param name="Description">The scenario's description, flattened into one paragraph.</param>
/// <param name="Warning">The sentence about a device no program saving files finds, or null when there is none.</param>
/// <remarks>Every value is already text, and the whole record compares by value, so a screen can tell when it changed.</remarks>
public sealed record ScenarioSummaryModel(ScenarioFact Name, ScenarioFact Description, string? Warning)
{
    /// <summary>How many characters of a description are shown before it is cut short.</summary>
    /// <remarks>
    /// A choice, not a measurement. A description answers "what real problem does this reproduce"
    /// in a sentence or two (D14), which the shipped library does in under two hundred characters.
    /// A file can carry far more, and the rest of the screen should not move off it for prose the
    /// file itself still holds - so the cut says where the rest is.
    /// </remarks>
    public const int DescriptionShownLength = 500;

    /// <summary>The two lines in the order they are shown.</summary>
    public IReadOnlyList<ScenarioFact> Facts => [this.Name, this.Description];

    /// <summary>The summary of a scenario that was read, or null when there is nothing to summarise.</summary>
    /// <param name="meta">What the scenario said about itself, or null when it was not read.</param>
    /// <param name="device">The device section, or null when it is missing or refused - the run says why.</param>
    /// <param name="folder">The folder the screen will mount the device in, or null when it names none.</param>
    /// <param name="culture">The language the screen was opened in.</param>
    /// <remarks>
    /// 🔴 THE NAME AND THE DESCRIPTION COME FROM SOMEBODY'S FILE, so they reach the screen in the form
    /// that hides nothing: a control character or a reversal of the writing direction shows as a
    /// visible stand in (VerbatimDisplay) instead of rearranging what is around it. The description
    /// stays in the file's language in every interface language - it is data, not the interface.
    ///
    /// 🔴 THE WARNING IS THE SENTENCE THE RUN SAYS, by the same key, so the screen and the log cannot
    /// word one device two ways. The run says it again once the launch profile is read, and only the
    /// run knows a folder a profile names - so with a profile this may warn where the run will not.
    /// </remarks>
    public static ScenarioSummaryModel? Of(ScenarioMeta? meta, DeviceProperties? device, string? folder, string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (meta is null)
        {
            return null;
        }

        DeviceProperties? planned = device is not null && !string.IsNullOrWhiteSpace(folder)
            ? device with { MountPath = folder }
            : device;

        string? warningKey = planned?.VolumeReach switch
        {
            VolumeReach.NoVolume => ApplicationMessageKeys.DeviceWithoutVolume,
            VolumeReach.NoPath => ApplicationMessageKeys.DeviceWithoutPath,
            _ => null,
        };

        return new ScenarioSummaryModel(
            new ScenarioFact(UiStrings.Render(UiStrings.ScenarioNameField, culture), VerbatimDisplay.Of(meta.Name).Source),
            new ScenarioFact(UiStrings.Render(UiStrings.ScenarioDescriptionField, culture), Shown(meta.Description, culture)),
            warningKey is null ? null : UiStrings.Render(warningKey, culture));
    }

    /// <summary>The description as one paragraph, cut short when it is longer than the screen shows.</summary>
    /// <remarks>
    /// Line breaks and runs of spaces are folded into one space first: a block scalar keeps the
    /// file's own line breaks and indentation, which mean nothing on a screen of another width.
    /// The cut never splits a character written as two code units, and it ends at a whole word
    /// when the last space keeps at least half of what could be shown. Without that floor a
    /// description opening with a short word and a long path would shrink to the first word.
    /// </remarks>
    private static string Shown(string description, string culture)
    {
        string flat = Flattened(description);

        if (flat.Length <= DescriptionShownLength)
        {
            return VerbatimDisplay.Of(flat).Source;
        }

        int cut = char.IsHighSurrogate(flat[DescriptionShownLength - 1])
            ? DescriptionShownLength - 1
            : DescriptionShownLength;

        // Flattened text has no whitespace but single spaces, so a space is the only word boundary.
        if (flat[cut] != ' ' && flat.LastIndexOf(' ', cut - 1) is var space && space >= DescriptionShownLength / 2)
        {
            cut = space;
        }

        return UiStrings.Render(
            UiStrings.ScenarioDescriptionShortened, culture, VerbatimDisplay.Of(flat[..cut].TrimEnd()).Source);
    }

    /// <summary>Folds every run of spaces, tabs and line breaks into one space, and trims both ends.</summary>
    private static string Flattened(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool spacePending = false;

        foreach (char character in text)
        {
            if (character is ' ' or '\t' or '\r' or '\n')
            {
                spacePending = builder.Length > 0;
                continue;
            }

            if (spacePending)
            {
                builder.Append(' ');
                spacePending = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
