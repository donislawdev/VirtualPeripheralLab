namespace Vpl.Gui;

/// <summary>
/// When a path in a field counts as settled - the decision behind Views.FilePathRow, without
/// the field.
/// </summary>
/// <remarks>
/// The row has no button that acts on the path, so it decides by itself when the person is
/// done with it: a pick in the dialog, Enter, a quiet moment after an edit, or the keyboard
/// leaving the field. The row's remarks say why each of those. This type holds the one piece of
/// state that decision needs - the path last settled - and answers the two questions the row
/// asks, so the rule is tested on strings rather than on a window.
/// </remarks>
public sealed class PathSettling
{
    private string settled = string.Empty;

    /// <summary>The path last settled.</summary>
    public string Settled => this.settled;

    /// <summary>Records a path the screen put in the field itself, which it reads on its own.</summary>
    public void SetByTheScreen(string? path) => this.settled = path ?? string.Empty;

    /// <summary>Whether an edit leaving this text in the field should wait for a quiet moment to settle it.</summary>
    public bool WaitsAfterEdit(string? text) => !Same(text, this.settled);

    /// <summary>Settles the text when it is new, or always when the person asked again.</summary>
    /// <param name="text">The path in the field now.</param>
    /// <param name="evenIfUnchanged">
    /// True for Enter and for a pick in the dialog: asking again for the same file is how a file
    /// edited in another program is read again.
    /// </param>
    /// <returns>Whether the row says the path is settled.</returns>
    public bool Settle(string? text, bool evenIfUnchanged)
    {
        if (!evenIfUnchanged && Same(text, this.settled))
        {
            return false;
        }

        this.settled = text ?? string.Empty;
        return true;
    }

    private static bool Same(string? text, string settled) =>
        string.Equals(text ?? string.Empty, settled, StringComparison.Ordinal);
}
