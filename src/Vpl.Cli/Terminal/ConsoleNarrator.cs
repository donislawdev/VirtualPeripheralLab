using Vpl.Application.Narration;

namespace Vpl.Cli.Terminal;

/// <summary>The narrator of the command line: English, on the diagnostic channel.</summary>
/// <remarks>
/// Channels are separated and that separation is contract. Everything a person reads goes to
/// standard error, so a pipeline can consume the machine report on standard output without
/// it. Every sentence the command line says goes through here - its own and the use cases'.
/// </remarks>
internal sealed class ConsoleNarrator : INarrator
{
    public void Say(NarratorLine line) => Console.Error.WriteLine(Render(line));

    /// <remarks>
    /// For the paths that speak while something is already going wrong. A full disk under
    /// a redirected channel throws (read in the .NET source), and so may a console that is
    /// closing - and an exception here would replace the report it was trying to make.
    /// </remarks>
    public void TrySay(NarratorLine line)
    {
        string words = Render(line);

        try
        {
            Console.Error.WriteLine(words);
        }
        catch (IOException)
        {
            // Nowhere left to say it.
        }
    }

    /// <remarks>
    /// An argument that is itself a line is rendered first: the reason a rule could not be
    /// judged is a key, and its sentence sits inside the sentence about that rule.
    /// </remarks>
    public string Render(NarratorLine line)
    {
        if (line.AsIs is { } words)
        {
            return words;
        }

        object[] arguments = line.Arguments
            .Select(argument => argument is NarratorLine inner ? Render(inner) : argument!)
            .ToArray();

        return Messages.Render(line.Key!, arguments);
    }
}
