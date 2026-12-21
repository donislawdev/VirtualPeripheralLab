namespace Vpl.Core.Devices;

/// <summary>The three shapes a drive letter request can take.</summary>
/// <remarks>
/// Three values rather than a nullable char, because "give it no letter" and "give it
/// any free letter" are both requests and neither is the absence of one. Folded into a
/// char those two would have to share the empty case, and the tool would not be able to
/// tell a scenario that asked for nothing from one that asked for whatever was going.
/// </remarks>
public enum DriveLetterKind
{
    /// <summary>No letter. The device is reachable only by its volume path.</summary>
    None = 0,

    /// <summary>Whichever letter the operating system has free.</summary>
    Auto = 1,

    /// <summary>One named letter, and no other.</summary>
    Specific = 2,
}

/// <summary>
/// The drive letter a scenario asked for, before anything has tried to give it one.
/// </summary>
/// <remarks>
/// 🔴 A REQUEST, NEVER A FACT, and the name says so on purpose. What a scenario asks for
/// and what a machine grants are two different things: `auto` cannot be known in advance,
/// a named letter can be taken by somebody else's disk, and both can fail outright. The
/// report carries the letter that was actually assigned, read back from the partition -
/// this type never travels into it.
///
/// 🔴 ABSENCE OF THE FIELD MEANS NONE, decided 2026-09-01 alongside ADR-27 and for the
/// same reason: a default here would be this tool choosing something visible on somebody
/// else's machine. A drive letter appearing is not a quiet act - Explorer opens, autorun
/// policies fire, backup software notices a new volume. A scenario that wants one says so.
///
/// ⚠️ THE PARSER IS DELIBERATELY STRICT, including about case. Widening a contract later
/// is safe and narrowing it is not (rule 15 section 1), so "e" is refused today and can
/// be accepted tomorrow if it ever proves to be a real obstacle. The reverse order would
/// be a change that breaks scenarios already written against it.
/// </remarks>
public readonly record struct RequestedDriveLetter
{
    private RequestedDriveLetter(DriveLetterKind kind, char letter)
    {
        Kind = kind;
        Letter = letter;
    }

    /// <summary>Which of the three shapes this request is.</summary>
    public DriveLetterKind Kind { get; }

    /// <summary>
    /// The letter asked for. Meaningless unless <see cref="Kind"/> is Specific.
    /// </summary>
    public char Letter { get; }

    /// <summary>No letter at all, which is also what the default value means.</summary>
    public static RequestedDriveLetter None => default;

    /// <summary>Whichever letter is free when the device appears.</summary>
    public static RequestedDriveLetter Auto => new(DriveLetterKind.Auto, '\0');

    /// <summary>One named letter.</summary>
    public static RequestedDriveLetter Exactly(char letter) =>
        new(DriveLetterKind.Specific, letter);

    /// <summary>Whether this request asks for a letter at all.</summary>
    public bool WantsOne => Kind != DriveLetterKind.None;

    /// <summary>
    /// Whether a device carrying this letter, or none when null, is what was asked for.
    /// </summary>
    /// <remarks>
    /// 🔴 NONE IS A REQUEST TOO, AND UNTIL W18 NOTHING ASKED WHETHER IT HELD. Windows gives a
    /// fresh volume a letter of its own, so a scenario that said none, or said nothing, came
    /// up with one and the report said so (B07). Asking this question of every request,
    /// rather than only of the ones that want a letter, is what makes none mean none.
    ///
    /// The letter is compared without regard to case. The parser accepts upper case only,
    /// but the letter read back from the system is not ours to constrain.
    /// </remarks>
    public bool IsSatisfiedBy(char? present) => Kind switch
    {
        DriveLetterKind.None => present is null,
        DriveLetterKind.Auto => present is not null,
        DriveLetterKind.Specific => present is { } letter
            && char.ToUpperInvariant(letter) == char.ToUpperInvariant(Letter),
        _ => throw new InvalidOperationException($"The drive letter request has a kind nobody defined: {Kind}."),
    };

    /// <summary>
    /// Reads the value a scenario wrote, or says it is not one this contract knows.
    /// </summary>
    /// <remarks>
    /// The two keywords are matched exactly, like every other closed vocabulary in the
    /// format. The letter is matched against A to Z and nothing else: no colon, no
    /// trailing backslash, no lower case, no two letter forms.
    ///
    /// ⚠️ A AND B ARE ACCEPTED, and that is a decision rather than an oversight. They
    /// were floppy drives thirty years ago and Windows assigns them like any other
    /// letter today. Refusing them would be this tool inventing a rule the format does
    /// not have, on the strength of a convention that has outlived its hardware.
    /// </remarks>
    public static RequestedDriveLetter? TryParse(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (string.Equals(text, "none", StringComparison.Ordinal))
        {
            return None;
        }

        if (string.Equals(text, "auto", StringComparison.Ordinal))
        {
            return Auto;
        }

        // One character, and it has to be an upper case letter. Everything else - "E:",
        // "E:\", "e", "EE", "5", an empty value - lands here and is refused by name.
        if (text.Length == 1 && text[0] >= 'A' && text[0] <= 'Z')
        {
            return Exactly(text[0]);
        }

        return null;
    }

    /// <summary>How this request is written in a scenario file.</summary>
    /// <remarks>
    /// Written out rather than taken from the enum member names. These are the values of
    /// a public contract, and renaming a C# member is not supposed to be able to change
    /// what a scenario has to say.
    /// </remarks>
    public string ToScenarioValue() => Kind switch
    {
        DriveLetterKind.None => "none",
        DriveLetterKind.Auto => "auto",
        DriveLetterKind.Specific => Letter.ToString(),
        _ => throw new InvalidOperationException($"The drive letter request has a kind nobody defined: {Kind}."),
    };
}
