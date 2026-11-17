namespace Vpl.Application.Narration;

/// <summary>One line a use case says: a catalogue key with its arguments, or words to show as they are.</summary>
/// <remarks>
/// 🔴 A KEY, NEVER A SENTENCE - architecture 1d. The command line renders it in English on its
/// diagnostic channel and a screen renders it in the language it was opened in, from the same
/// line. An argument may itself be a line: the reason a rule could not be judged is a key, and
/// it is rendered inside the sentence about that rule.
///
/// THE OTHER KIND IS WORDS THAT ARE NOT OURS - an exception with its stack, what the system said
/// while a device was being created, the reason a launch failed. Those are evidence and are
/// shown exactly as they came, after the sentence and never instead of it.
/// </remarks>
public readonly record struct NarratorLine
{
    private NarratorLine(string? key, object?[] arguments, string? asIs)
    {
        Key = key;
        Arguments = arguments;
        AsIs = asIs;
    }

    /// <summary>The catalogue key, or null for a line shown as it is.</summary>
    public string? Key { get; }

    /// <summary>What the sentence is filled with, in order. Empty for a line shown as it is.</summary>
    public IReadOnlyList<object?> Arguments { get; }

    /// <summary>Words to show exactly as they came, or null for a catalogue line.</summary>
    public string? AsIs { get; }

    /// <summary>A sentence from the catalogue.</summary>
    public static NarratorLine Of(string key, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(arguments);

        return new NarratorLine(key, arguments, null);
    }

    /// <summary>Words that are not ours, to be shown exactly as they came.</summary>
    public static NarratorLine Verbatim(string words)
    {
        ArgumentNullException.ThrowIfNull(words);

        return new NarratorLine(null, [], words);
    }
}
