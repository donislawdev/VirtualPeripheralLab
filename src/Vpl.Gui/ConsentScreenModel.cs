using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>One form of one part of the command: what kind of form it is, and the value in it.</summary>
/// <remarks>Named Field and Value so the shared field and value row draws it.</remarks>
public sealed record CommandFormRow(string Field, string Value);

/// <summary>One part of the command - the program, an argument, the working directory - in its three forms.</summary>
public sealed record CommandPartRow(string Heading, IReadOnlyList<CommandFormRow> Forms);

/// <summary>Everything the consent window shows about a command, already in the window's language.</summary>
/// <param name="Parts">Every part that is a value, in the order the system receives them.</param>
/// <param name="Notes">What the command does NOT carry, said out loud: no arguments, no working directory.</param>
/// <param name="LooksHostile">Whether any part carries characters that can change what a screen shows.</param>
public sealed record ConsentScreenContent(
    IReadOnlyList<CommandPartRow> Parts,
    IReadOnlyList<string> Notes,
    bool LooksHostile);

/// <summary>
/// What the consent window shows about the command it asks about, worked out without a window.
/// </summary>
/// <remarks>
/// 🔴 THE SAME PARTS, IN THE SAME ORDER, AS THE COMMAND LINE SHOWS - ADR-61, S02. One part at a
/// time and never one joined line, because a line joined with spaces shows the profile ["a b"]
/// and the profile ["a", "b"] identically, and no form of it can bring the lost boundary back.
/// The program, each argument by number and the working directory are each a value of their own,
/// which is exactly what the launcher hands to the system.
///
/// THREE FORMS PER PART, and the third is not redundant: a hidden right to left override can make
/// the first two lie at once, and the bytes cannot (VerbatimDisplay says why).
///
/// A working directory the profile does not name is said rather than left out, because then the
/// program starts in whatever folder this tool was started from, and that is a choice a person
/// should see rather than infer.
/// </remarks>
public static class ConsentScreenModel
{
    /// <summary>The parts, the notes and the warning for one command.</summary>
    public static ConsentScreenContent Of(LaunchProfile profile, string culture)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(culture);

        var parts = new List<CommandPartRow> { Part(Text(UiStrings.ConsentProgram), profile.Executable) };
        var notes = new List<string>();

        int count = profile.Arguments.Count;

        if (count == 0)
        {
            notes.Add(Text(UiStrings.ConsentNoArguments));
        }

        for (int index = 0; index < count; index++)
        {
            string argument = profile.Arguments[index];

            // An empty argument is a real one - the program receives it - and three empty forms
            // under a plain heading would read like a fault in this window.
            string heading = UiStrings.Render(
                argument.Length == 0 ? UiStrings.ConsentArgumentEmpty : UiStrings.ConsentArgument,
                culture,
                index + 1,
                count);

            parts.Add(Part(heading, argument));
        }

        if (profile.NamesAWorkingDirectory)
        {
            parts.Add(Part(Text(UiStrings.ConsentWorkingDirectory), profile.WorkingDirectory));
        }
        else
        {
            notes.Add(Text(UiStrings.ConsentNoWorkingDirectory));
        }

        // ADR-64: a folder on this machine the run will change, shown before the question.
        if (profile.NamesAMountPath)
        {
            parts.Add(Part(Text(UiStrings.ConsentMountPath), profile.MountPath));
        }

        // The working directory counts only when it is shown, as on the command line: a warning
        // about a value nobody can see would send the reader looking for it.
        string?[] values =
        [
            profile.Executable,
            .. profile.Arguments,
            profile.NamesAWorkingDirectory ? profile.WorkingDirectory : null,
            profile.NamesAMountPath ? profile.MountPath : null,
        ];

        return new ConsentScreenContent(parts, notes, values.Any(VerbatimDisplay.LooksHostile));

        CommandPartRow Part(string heading, string? value)
        {
            VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(value);

            return new CommandPartRow(heading,
            [
                new CommandFormRow(Text(UiStrings.ConsentFormAsWritten), forms.Source),
                new CommandFormRow(Text(UiStrings.ConsentFormRevealed), forms.Revealed),
                new CommandFormRow(Text(UiStrings.ConsentFormBytes), forms.Bytes),
            ]);
        }

        string Text(string key) => UiStrings.Render(key, culture);
    }
}
