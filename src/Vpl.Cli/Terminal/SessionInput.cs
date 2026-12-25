using System.Text;
using Vpl.Application.Sessions;
using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Cli.Terminal;

/// <summary>Reads the requests of a manual session from the standard input, one in a line.</summary>
/// <remarks>
/// The input may be a keyboard, a file or another program, and this process has administrator rights. Of a line
/// only so much is kept as a request can need, so an input without an end of line takes no memory.
/// </remarks>
internal static class SessionInput
{
    /// <summary>The most characters a line may have. A path in Windows can be longer, and one typed by hand is not.</summary>
    internal const int LongestLine = 4096;

    /// <summary>Starts reading on a thread of its own, which ends with the input or with the program.</summary>
    /// <param name="device">The device the requests are about.</param>
    /// <param name="inbox">Where they go. It is closed when the input ends.</param>
    public static void Start(DeviceProperties device, SessionInbox inbox)
    {
        // A thread of the background, because nothing can end a read of the keyboard and the program must not wait
        // for a line nobody is going to type.
        new Thread(() => ReadAll(ConsoleLetters.OpenInput(), device, inbox)) { IsBackground = true, Name = "vpl-session-input" }.Start();
    }

    /// <summary>Hands over every line until the input ends or the session takes no more.</summary>
    internal static void ReadAll(TextReader input, DeviceProperties device, SessionInbox inbox)
    {
        try
        {
            while (NextLine(input) is { } line && inbox.Post(Understood(line, device)))
            {
                // The next line.
            }
        }
        catch (IOException)
        {
            // The program at the other end of the pipe is gone, and with it the rest of the input.
        }
        finally
        {
            inbox.Close();
        }
    }

    private static SessionCommand Understood(string line, DeviceProperties device) => line.Length > LongestLine
        ? new SessionCommand(
            SessionRequest.Refused,
            Refusal: new SessionRefusal(SessionRefusalKeys.LineTooLong, [SessionText.Of(LongestLine)]))
        : SessionCommand.Parse(line, device);

    /// <summary>The next line, cut one character past the longest, or null at the end of the input.</summary>
    private static string? NextLine(TextReader input)
    {
        var line = new StringBuilder();
        int read = input.Read();

        if (read < 0)
        {
            return null;
        }

        for (; read is >= 0 and not '\n'; read = input.Read())
        {
            if (line.Length <= LongestLine)
            {
                line.Append((char)read);
            }
        }

        return line.ToString();
    }
}
