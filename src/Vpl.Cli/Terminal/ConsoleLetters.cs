using System.Text;

namespace Vpl.Cli.Terminal;

/// <summary>Lets a console show every letter, whatever its code page can hold.</summary>
/// <remarks>
/// 🔴 A CONSOLE CODE PAGE HOLDS 256 CHARACTERS, AND A PATH HOLDS ANY. Written through the code page, a
/// letter it lacks comes out as another letter or a question mark, so the screen names a folder that
/// does not exist - on the consent screen too, where a person decides about exactly that path. Written
/// as UTF-16 the console takes the text as it is.
///
/// ONLY WHAT A PERSON SEES CHANGES. A channel sent to a file or a pipe keeps the encoding it had, because
/// whoever reads it already expects that one. The code page itself stays too: it belongs to the console,
/// so the application under test and the shell would both inherit a change to it.
/// </remarks>
internal static class ConsoleLetters
{
    /// <summary>Called once, before the first line is written.</summary>
    public static void ShowEveryLetter()
    {
        bool resultGoesElsewhere = Console.IsOutputRedirected;
        bool messagesGoElsewhere = Console.IsErrorRedirected;

        if (!OperatingSystem.IsWindows() || (resultGoesElsewhere && messagesGoElsewhere))
        {
            return;
        }

        Encoding asBefore = Console.OutputEncoding;

        // For UTF-16 .NET calls the console's own wide function and leaves the code page alone. It sets
        // this for both channels at once, so the one that goes elsewhere is given its encoding back.
        Console.OutputEncoding = Encoding.Unicode;

#pragma warning disable CA2000 // the console owns both writers from here on, until the process ends
        if (resultGoesElsewhere)
        {
            Console.SetOut(WriterOf(Console.OpenStandardOutput(), asBefore));
        }

        if (messagesGoElsewhere)
        {
            Console.SetError(WriterOf(Console.OpenStandardError(), asBefore));
        }
#pragma warning restore CA2000
    }

    /// <summary>
    /// The standard input, read so that a name with Polish letters arrives whole. A keyboard is read as UTF-16, like
    /// the screen above, and everything else as UTF-8, which is what this program writes and what PowerShell 7 sends.
    /// </summary>
    public static TextReader OpenInput()
    {
        if (Console.IsInputRedirected)
        {
            return new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        if (OperatingSystem.IsWindows())
        {
            Console.InputEncoding = Encoding.Unicode;
        }

        return Console.In;
    }

    /// <summary>The writer .NET itself makes for a channel: nothing waits in it, so a program killed later loses no line.</summary>
    private static StreamWriter WriterOf(Stream channel, Encoding encoding) => new(channel, encoding) { AutoFlush = true };
}
