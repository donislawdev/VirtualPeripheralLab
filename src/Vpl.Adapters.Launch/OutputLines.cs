using System.Text;

namespace Vpl.Adapters.Launch;

/// <summary>Cuts a stream of characters into lines and hands each one on as soon as it ends.</summary>
/// <remarks>
/// 🔴 NOT StreamReader.ReadLine, and the difference is a program that redraws one line. After a
/// carriage return that method waits for the next character to see whether a line feed follows, so
/// "50%" would reach the person only when "60%" is printed. Here a line is handed on at the
/// carriage return, and a line feed right after it is taken as the other half of the same ending.
/// </remarks>
internal sealed class OutputLines(Action<string> deliver)
{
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
