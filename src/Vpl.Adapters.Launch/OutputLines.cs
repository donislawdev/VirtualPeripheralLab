using System.Text;

namespace Vpl.Adapters.Launch;

/// <summary>Cuts a stream of characters into lines and hands each one on as soon as it ends.</summary>
/// <remarks>
/// 🔴 NOT StreamReader.ReadLine, and the difference is a program that redraws one line. After a
/// carriage return that method waits for the next character to see whether a line feed follows, so
/// "50%" would reach the person only when "60%" is printed. Here a line is handed on at the
/// carriage return, and a line feed right after it is taken as the other half of the same ending.
///
/// ⚠️ A LINE LONGER THAN <see cref="LongestLine"/> ARRIVES AS SEVERAL. A program that never ends its line
/// would otherwise fill the memory of this one: 64 MB of output with no ending took 128 MB, measured
/// 2026-12-23.
/// </remarks>
internal sealed class OutputLines(Action<string> deliver)
{
    /// <summary>How many characters one line can have, far above anything written to be read.</summary>
    internal const int LongestLine = 16_384;

    private readonly StringBuilder unfinished = new();
    private bool afterCarriageReturn;

    /// <summary>Takes the next characters, in the order the program wrote them.</summary>
    public void Add(ReadOnlySpan<char> characters)
    {
        foreach (char character in characters)
        {
            bool restOfAnEnding = character == '\n' && this.afterCarriageReturn;
            this.afterCarriageReturn = character == '\r';

            if (restOfAnEnding)
            {
                continue;
            }

            if (character is '\r' or '\n')
            {
                this.HandOn();
            }
            else
            {
                // Cut only when more of the line comes, so one of exactly this length stays whole, and never
                // between the two halves of one character.
                if (this.unfinished.Length >= LongestLine && !char.IsLowSurrogate(character))
                {
                    this.HandOn();
                }

                this.unfinished.Append(character);
            }
        }
    }

    /// <summary>Hands on a last line that never got its ending.</summary>
    public void End()
    {
        if (this.unfinished.Length > 0)
        {
            this.HandOn();
        }
    }

    private void HandOn()
    {
        string line = this.unfinished.ToString();
        this.unfinished.Clear();
        deliver(line);
    }
}
