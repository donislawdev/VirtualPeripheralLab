using System.Buffers;
using System.Globalization;
using System.Text;

namespace Vpl.Core.Runs;

/// <summary>
/// Shows a value that may carry rendering hostile characters, in three forms at once.
/// </summary>
/// <remarks>
/// 🔴 WHAT IS DISPLAYED MUST BE WHAT IS USED, and a terminal makes that harder than it
/// sounds. A control sequence passed through from somebody else's file can render a
/// refusal as a green approval, and neither of the two colour switches a program
/// usually offers notices - because the program is not adding the colour, it is
/// forwarding it. So the presentation channel is sanitised unconditionally, whatever
/// those switches say.
///
/// THREE FORMS, AND THE THIRD IS NOT REDUNDANT. A name carrying a hidden
/// right-to-left override visually scrambles every editor, including the one somebody
/// reads the report about it in. When that happens the first two forms can both lie at
/// once and the byte form cannot, which is why it is there to settle arguments rather
/// than to look thorough.
///
/// This exists BEFORE anything can be launched, on purpose. ADR-30 puts the display
/// ahead of the execution for the same reason K7 puts masking ahead of the generator it
/// protects: protection built after the thing it protects leaves a real window in which
/// the thing exists unprotected.
///
/// NOT A SANITISER. A sanitiser removes the dangerous characters and hands back one
/// value that looks safe. This hands back three and treats none of them as sufficient
/// alone.
///
/// 🔴 EVERY CODEPOINT BELOW IS WRITTEN AS A NUMBER, NEVER AS THE CHARACTER ITSELF.
/// A file about invisible characters that carries them literally is unreadable in the
/// editor of whoever maintains it next, and a reviewer cannot see what they are
/// approving. This was written the other way first and corrected. Numbers rather than
/// escape sequences, because an escape is still text that some tool along the way can
/// turn back into the character - which is exactly what happened while writing this.
/// </remarks>
public static class VerbatimDisplay
{
    /// <summary>What replaces a control character in the readable form.</summary>
    /// <remarks>
    /// A visible stand in rather than deletion. Removing the character silently would
    /// make a hostile value and an innocent one render identically, which is the whole
    /// failure this type exists to prevent.
    /// </remarks>
    private const char Placeholder = (char)0xFFFD;

    /// <summary>The three forms of one value, in the order they are meant to be read.</summary>
    /// <param name="Source">
    /// The value as it reads, with every control character replaced by a visible stand
    /// in. Safe to print: nothing here can move the cursor, set a colour or reverse the
    /// writing direction.
    /// </param>
    /// <param name="Revealed">
    /// The same value with control characters spelled out as escapes, so that what is
    /// hidden becomes something a person can read and count.
    /// </param>
    /// <param name="Bytes">
    /// The UTF-8 bytes in hexadecimal. The form that settles an argument when the other
    /// two disagree with each other or with the reader's editor.
    /// </param>
    public readonly record struct ThreeForms(string Source, string Revealed, string Bytes);

    /// <summary>Renders one value in all three forms.</summary>
    /// <remarks>
    /// A null value is rendered as an empty value rather than refused. This runs on the
    /// way to showing somebody what is about to happen, and throwing there would replace
    /// a readable warning with a stack trace.
    /// </remarks>
    public static ThreeForms Of(string? value)
    {
        string text = value ?? string.Empty;

        return new ThreeForms(SourceForm(text), RevealedForm(text), ByteForm(text));
    }

    /// <summary>The values a sentence repeats, with every text among them in its source form.</summary>
    /// <remarks>
    /// Each surface asks this in the one place that fills its sentences in, so no sentence has to
    /// remember that the path, the name or the system's own message it repeats came from outside.
    /// </remarks>
    public static object[] InASentence(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);

        return [.. values.Select(value => value is string text && LooksHostile(text) ? SourceForm(text) : value)];
    }

    /// <summary>Whether a value carries anything that could rewrite what a terminal shows.</summary>
    /// <remarks>
    /// Offered so a caller can say "this value is not what it looks like" out loud,
    /// rather than leaving the reader to compare three forms and notice on their own.
    ///
    /// 🔴 IT ASKS ABOUT CATEGORIES, NOT ABOUT A LIST OF KNOWN BAD CHARACTERS. A list
    /// loses to the first codepoint whose author nobody thought of, and this is the same
    /// shape of question as the target guard: a closed question about what the value IS,
    /// never an open one about what it might be trying to do.
    /// </remarks>
    public static bool LooksHostile(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return Pieces(value).Any(piece => piece.Hides);
    }

    /// <summary>
    /// One character of the value, whole, and whether it is one a reader would not see for what it is.
    /// </summary>
    /// <remarks>
    /// Four categories hide: control characters, the invisible formatting ones, and the two
    /// separators that break a line without being a line ending. The formatting ones are the half
    /// a naive check misses. A right-to-left override is not a control character - it is a
    /// perfectly ordinary formatting codepoint - and it is the one that scrambled an editor in the
    /// measured case. The same category holds a space of no width, which makes one program's path
    /// look exactly like another's, and the tag characters above U+E0000, which spell out whole
    /// sentences nobody sees.
    ///
    /// Half of a surrogate pair hides too. Windows allows one in a file name and draws the same
    /// box for every one of them, so two different names look alike.
    ///
    /// THE PRICE is a visible stand in inside an emoji made of several, which is held together by
    /// a joiner of no width. WHAT IT DOES NOT SEE: a letter that is drawn as nothing, such as the
    /// Hangul filler, and two letters that merely look the same. The byte form shows both.
    /// </remarks>
    private readonly record struct Piece(string Text, int Code, bool Hides);

    private static IEnumerable<Piece> Pieces(string text)
    {
        int at = 0;

        while (at < text.Length)
        {
            bool whole = Rune.DecodeFromUtf16(text.AsSpan(at), out Rune rune, out int length) == OperationStatus.Done;

            yield return new Piece(
                text.Substring(at, length), whole ? rune.Value : text[at], !whole || IsHiddenCategory(Rune.GetUnicodeCategory(rune)));
            at += length;
        }
    }

    private static bool IsHiddenCategory(UnicodeCategory category) =>
        category is UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    private static string SourceForm(string text) =>
        string.Concat(Pieces(text).Select(piece => piece.Hides ? Placeholder.ToString() : piece.Text));

    /// <summary>Spelled out rather than named. A name like ESC would need a table that is itself a second copy of the character set.</summary>
    private static string RevealedForm(string text) =>
        string.Concat(Pieces(text).Select(piece => piece.Hides ? EscapeOf(piece.Code) : piece.Text));

    private static string EscapeOf(int code) => code > char.MaxValue ? $"\\U{code:X8}" : $"\\u{code:X4}";

    private static string ByteForm(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        var builder = new StringBuilder(bytes.Length * 3);

        foreach (byte value in bytes)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(value.ToString("X2"));
        }

        return builder.ToString();
    }
}
