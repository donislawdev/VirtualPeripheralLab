using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Vpl.Tests;

namespace Vpl.Structure.Tests;

/// <summary>One line somebody wrote for a person to read, where it stands and what it says.</summary>
internal sealed record ProseLine(string File, int Line, string Text);

/// <summary>
/// Takes the prose out of a published file: the comments of code, markup and scripts, and the text of
/// a document.
/// </summary>
/// <remarks>
/// Comments in C# come from the syntax tree, because a search for two slashes finds them inside a
/// string. What stands inside prose without being prose - code, a quotation, an entity, an address -
/// is taken out by <see cref="WithoutQuotations"/>, and always over a whole comment. A quotation
/// wrapped onto the next line, read one line at a time, turns the text between two quotations into a
/// quotation of its own. One semicolon had hidden that way until 2026-12-21.
///
/// NOT READ: a comment that follows something on the same line of a script, a Python docstring, and
/// the text of the website's templates.
/// </remarks>
internal static partial class Prose
{
    private static readonly string[] Markup = [".xaml", ".csproj", ".props", ".targets", ".slnx", ".wxs", ".html"];

    /// <summary>What a file says, comment by comment, or document by document, each as numbered lines.</summary>
    internal static IEnumerable<ProseLine[]> In(PublishedFile file)
    {
        string kind = Path.GetExtension(file.Name.EndsWith(".in", StringComparison.Ordinal) ? file.Name[..^3] : file.Name);

        return kind switch
        {
            ".cs" => InCode(file),
            ".md" => [InMarkdown(file)],
            _ when Markup.Contains(kind, StringComparer.Ordinal) => Blocks(file, MarkupComment()),
            ".ps1" => Blocks(file, PowerShellBlock()).Concat(InScript(file)),
            _ => InScript(file),
        };
    }

    /// <summary>The same lines with code, quotations, entities and addresses blanked, line numbers kept.</summary>
    internal static IEnumerable<ProseLine> WithoutQuotations(ProseLine[] lines)
    {
        string whole = string.Join('\n', lines.Select(line => line.Text));
        string[] left = NotProse().Replace(whole, found => new string('\n', found.Value.Count(character => character == '\n'))).Split('\n');

        return lines.Zip(left, (line, text) => line with { Text = text });
    }

    private static IEnumerable<ProseLine[]> InCode(PublishedFile file)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(file.Text, CodeShape.Language);

        return Together(tree.GetRoot().DescendantTrivia().Where(IsComment).SelectMany(comment =>
            comment.ToFullString().TrimEnd('\n').Split('\n').Select((text, offset) => new ProseLine(
                file.Name, tree.GetLineSpan(comment.FullSpan).StartLinePosition.Line + 1 + offset, text.TrimStart().TrimStart('/').Trim()))));
    }

    private static IEnumerable<ProseLine[]> InScript(PublishedFile file) =>
        Together(file.Text.Split('\n').Select((text, index) => new ProseLine(file.Name, index + 1, text.Trim()))
            .Where(line => line.Text.StartsWith('#'))
            .Select(line => line with { Text = line.Text.TrimStart('#').Trim() }));

    private static IEnumerable<ProseLine[]> Blocks(PublishedFile file, Regex comment) =>
        comment.Matches(file.Text).Select(found => found.Value.Split('\n')
            .Select((text, offset) => new ProseLine(file.Name, file.Text.AsSpan(0, found.Index).Count('\n') + 1 + offset, text.Trim())).ToArray());

    /// <summary>
    /// The lines of a document outside its code. A fence closes on its own marker only: the same
    /// character, at least as many of them, and nothing after it.
    /// </summary>
    private static ProseLine[] InMarkdown(PublishedFile file)
    {
        string? open = null;
        var prose = new List<ProseLine>();

        foreach ((int index, string text) in file.Text.Split('\n').Index())
        {
            string marker = Fence().Match(text).Groups["marker"].Value;

            if (open is null && marker.Length == 0 && !text.StartsWith("    ", StringComparison.Ordinal))
            {
                prose.Add(new ProseLine(file.Name, index + 1, text));
            }
            else if (open is null && marker.Length > 0)
            {
                open = marker;
            }
            else if (open is not null && marker.StartsWith(open, StringComparison.Ordinal) && text.Trim() == marker)
            {
                open = null;
            }
        }

        return [.. prose];
    }

    /// <summary>Lines that follow one another, put together as the one comment they are.</summary>
    private static IEnumerable<ProseLine[]> Together(IEnumerable<ProseLine> lines)
    {
        var comment = new List<ProseLine>();

        foreach (ProseLine line in lines)
        {
            if (comment.Count > 0 && line.Line > comment[^1].Line + 1)
            {
                yield return [.. comment];
                comment.Clear();
            }

            comment.Add(line);
        }

        if (comment.Count > 0)
        {
            yield return [.. comment];
        }
    }

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline, RegexLimit.Milliseconds)]
    private static partial Regex MarkupComment();

    [GeneratedRegex("<#.*?#>", RegexOptions.Singleline, RegexLimit.Milliseconds)]
    private static partial Regex PowerShellBlock();

    [GeneratedRegex("^ {0,3}(?<marker>`{3,}|~{3,})", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex Fence();

    [GeneratedRegex("""<code>.*?</code>|<c>.*?</c>|`[^`]*`|"[^"]*"|&#?\w+;|https?://\S+""", RegexOptions.Singleline, RegexLimit.Milliseconds)]
    private static partial Regex NotProse();
}
