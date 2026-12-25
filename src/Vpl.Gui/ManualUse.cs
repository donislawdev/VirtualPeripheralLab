using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Core.Observation;

namespace Vpl.Gui;

/// <summary>One program in the list of the manual screen.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Written">How much it wrote.</param>
/// <param name="Read">How much it read.</param>
/// <param name="Errors">How many errors it got.</param>
/// <param name="IsHeading">Whether this is no program but the words over the columns.</param>
public sealed record ProgramRow(string Name, string Written, string Read, string Errors, bool IsHeading = false);

/// <summary>What the manual screen says about the programs on the device.</summary>
/// <param name="Notes">What the person has to know before believing the lists, or why they are empty.</param>
/// <param name="Programs">The programs.</param>
/// <param name="Errors">The errors, the newest first.</param>
/// <param name="Lost">The files that did not survive the device being pulled out, or nothing.</param>
public sealed record ManualUse(
    IReadOnlyList<string> Notes, IReadOnlyList<ProgramRow> Programs, IReadOnlyList<string> Errors, string Lost)
{
    /// <summary>The most errors shown. The journal and the console have the rest.</summary>
    public const int MostErrors = 100;

    /// <summary>Reads the lists out of the session.</summary>
    /// <param name="state">What the session last said.</param>
    /// <param name="culture">The language of the window.</param>
    public static ManualUse Of(SessionState state, string culture)
    {
        ArgumentNullException.ThrowIfNull(state);

        DeviceUseReading use = state.Use;
        var notes = new List<string>();

        if (!use.IsWatching)
        {
            notes.Add(Say(SessionMessageKeys.NotWatched, use.Problem).TrimEnd());
        }
        else if (use.MissedSome)
        {
            notes.Add(Say(SessionMessageKeys.WatchedInPart));
        }
        else if (use.Programs.Count == 0)
        {
            notes.Add(Say(SessionMessageKeys.NobodyUsedIt));
        }

        long hidden = use.NotListed + Math.Max(0, use.Troubles.Count - MostErrors);

        if (hidden > 0)
        {
            notes.Add(Say(SessionMessageKeys.NotAllListed, SessionText.Of(hidden)));
        }

        return new ManualUse(
            notes,
            [.. use.Programs.Select(Row)],
            [.. use.Troubles.Reverse().Take(MostErrors).Select(Error)],
            state.LostFiles.Count == 0 ? string.Empty : Say(SessionMessageKeys.LostHeading, string.Join(", ", state.LostFiles)));

        ProgramRow Row(ProgramOnDevice program) => new(
            program.Name ?? Say(SessionMessageKeys.SomeProgram),
            SizeText.Of(program.BytesWritten, culture),
            SizeText.Of(program.BytesRead, culture),
            SessionText.Of(program.Failed));

        // How often Windows tried again on its own says nothing to a person.
        string Error(DeviceTrouble trouble)
        {
            NarratorLine sentence = SessionText.Of(trouble);
            return trouble is { Times: > 1, CameLater: false }
                ? Say(ManualStrings.ErrorRepeated, sentence, SessionText.Of(trouble.Times))
                : ScreenNarrator.Render(sentence, culture);
        }

        string Say(string key, params object?[] arguments) =>
            ScreenNarrator.Render(NarratorLine.Of(key, arguments), culture);
    }
}
