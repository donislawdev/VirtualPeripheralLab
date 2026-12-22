using System.Diagnostics;
using System.Text;

namespace Vpl.Adapters.Launch;

/// <summary>
/// Writes a start request as the one line of text Windows hands to a program.
/// </summary>
/// <remarks>
/// 🔴 WINDOWS PASSES A LINE, NEVER A LIST, so the boundaries between arguments exist only as
/// quotes the program reads back. The person approved a list on the consent screen (ADR-61), and
/// this is the one place where an item of it could become two. The rules written out here are the
/// documented ones CommandLineToArgvW reads by, and the tests hold them by asking that function.
///
/// Pure, so every awkward value can be checked without starting anything.
/// </remarks>
internal static class WindowsCommandLine
{
    /// <summary>The line for a request: the program first, then every argument as one item.</summary>
    /// <remarks>
    /// The program is named again here although Windows is told which file to run separately. By
    /// convention the first item of the line is the program's own name, and a program that reads
    /// its arguments skips it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A value carries a null character. Windows reads the line up to the first one, so the rest
    /// of what the person approved would be dropped without a word.
    /// </exception>
    public static string For(ProcessStartInfo request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = Whole(request.WorkingDirectory);

        // A path cannot contain a quote, so quoting it needs none of the rules below.
        var line = new StringBuilder().Append('"').Append(Whole(request.FileName)).Append('"');

        foreach (string argument in request.ArgumentList)
        {
            line.Append(' ');
            AppendArgument(line, Whole(argument));
        }

        return line.ToString();
    }

    private static string Whole(string value) =>
        value.Contains('\0', StringComparison.Ordinal)
            ? throw new InvalidOperationException(
                "The program, its folder or one of its arguments contains a null character, and Windows would drop everything after it.")
            : value;

    /// <summary>One argument, quoted when its own characters would break it apart.</summary>
    /// <remarks>
    /// A backslash is an ordinary character except in front of a quote, where each one has to be
    /// doubled. That covers a quote inside the argument and the closing one this adds, which is why
    /// a folder ending in a backslash is the classic value that swallows its neighbour.
    /// </remarks>
    private static void AppendArgument(StringBuilder line, string argument)
    {
        if (argument.Length > 0 && !argument.Any(character => char.IsWhiteSpace(character) || character == '"'))
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        int backslashes = 0;

        foreach (char character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                line.Append('\\', (backslashes * 2) + 1);
            }
            else
            {
                line.Append('\\', backslashes);
            }

            backslashes = 0;
            line.Append(character);
        }

        line.Append('\\', backslashes * 2).Append('"');
    }
}
