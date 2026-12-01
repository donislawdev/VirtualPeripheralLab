namespace Vpl.Gui;

/// <summary>
/// What a screen does with the answer to a read once the path field may have moved on.
/// </summary>
/// <remarks>
/// 🔴 THE FIELD STAYS OPEN WHILE ITS FILE IS READ. A screen reads the path when the person
/// settles on it (Views.FilePathRow), and a pause in typing settles it - so a read can start
/// while somebody is still typing. Sending the field inert for the read, as the screens did
/// while a Load button started every read, would swallow the next keystrokes.
///
/// So two things can happen during a read, and both are answered here rather than in each
/// screen. The field names another path by the time the answer comes: the answer is not shown,
/// because beside that path it would describe the wrong file, and the path now in the field is
/// read next. A second read is asked for while the first is under way: ScenarioReading refuses
/// it, and the first one, when it ends, finds the field changed and reads it.
///
/// A read that answered nothing - refused, or its screen closed - starts nothing. The read
/// under way answers for the field, and a closed screen has nothing to read for.
///
/// It touches no WPF type, so it is decided without a desktop.
/// </remarks>
public static class SettledRead
{
    /// <summary>Whether the field still names the path that was read.</summary>
    /// <param name="readPath">The path the read was asked for.</param>
    /// <param name="fieldPath">The path in the field now.</param>
    public static bool StillNamed(string? readPath, string? fieldPath) =>
        string.Equals(readPath ?? string.Empty, fieldPath ?? string.Empty, StringComparison.Ordinal);

    /// <summary>Whether the screen reads again, once a read has ended.</summary>
    /// <param name="answered">Whether the read gave an answer - false when it was refused or its screen closed.</param>
    /// <param name="readPath">The path the read was asked for.</param>
    /// <param name="fieldPath">The path in the field now.</param>
    public static bool ReadAgain(bool answered, string? readPath, string? fieldPath) =>
        answered && !StillNamed(readPath, fieldPath);
}
