using Vpl.Core.Devices;

namespace Vpl.Core.Sessions;

/// <summary>What a person can ask of a manual session.</summary>
public enum SessionRequest
{
    /// <summary>An empty line.</summary>
    Nothing,

    /// <summary>A line that was refused.</summary>
    Refused,

    /// <summary>Switch a fault on.</summary>
    SwitchOn,

    /// <summary>Call off the fault that still waits for its moment.</summary>
    Cancel,

    /// <summary>Make the device healthy again, plugging it back in when it was pulled out.</summary>
    MakeHealthy,

    /// <summary>Say how the device is.</summary>
    Status,

    /// <summary>Say which programs used the device and what went wrong for them.</summary>
    Programs,

    /// <summary>Save the faults of the session as a scenario.</summary>
    Save,

    /// <summary>Say what can be asked.</summary>
    Help,

    /// <summary>End the session and take the device away.</summary>
    Release,
}

/// <summary>One line typed into a manual session, understood - ADR-78 point 4.</summary>
/// <param name="Request">What was asked.</param>
/// <param name="Fault">The fault, when one is to be switched on.</param>
/// <param name="Path">The file, when the session is to be saved.</param>
/// <param name="Refusal">Why the line was refused.</param>
public sealed record SessionCommand(
    SessionRequest Request, FaultByHand? Fault = null, string? Path = null, SessionRefusal? Refusal = null)
{
    private const char SettingSign = '=';

    /// <summary>The words that are not faults, with what each asks for.</summary>
    /// <remarks>None is the name of a fault, and a test holds that.</remarks>
    public static IReadOnlyDictionary<string, SessionRequest> Words { get; } =
        new Dictionary<string, SessionRequest>(StringComparer.Ordinal)
        {
            ["healthy"] = SessionRequest.MakeHealthy,
            ["cancel"] = SessionRequest.Cancel,
            ["status"] = SessionRequest.Status,
            ["programs"] = SessionRequest.Programs,
            ["save"] = SessionRequest.Save,
            ["help"] = SessionRequest.Help,
            ["release"] = SessionRequest.Release,
        };

    /// <summary>Understands one line.</summary>
    /// <remarks>
    /// The line comes from a person or from another program through standard input, into a process with
    /// administrator rights, so it may hold anything. It is only ever compared with known words and read as whole
    /// numbers, and nothing in it is run.
    /// </remarks>
    /// <param name="line">The line, without its end.</param>
    /// <param name="device">The device of the session.</param>
    public static SessionCommand Parse(string line, DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(device);

        string text = line.Trim();

        if (text.Length == 0)
        {
            return new SessionCommand(SessionRequest.Nothing);
        }

        // Any white space ends a word, also the hard space that comes with a command copied from a web page.
        string word = string.Concat(text.TakeWhile(letter => !char.IsWhiteSpace(letter)));
        string rest = text[word.Length..].Trim();

        if (!Words.TryGetValue(word, out SessionRequest request))
        {
            return ParseFault(word, rest, device);
        }

        if (request == SessionRequest.Save)
        {
            string path = Unquoted(rest);
            return path.Length == 0
                ? Refused(SessionRefusalKeys.SaveNeedsAPath)
                : new SessionCommand(SessionRequest.Save, Path: path);
        }

        return rest.Length == 0 ? new SessionCommand(request) : Refused(SessionRefusalKeys.TakesNothing, word);
    }

    private static SessionCommand ParseFault(string name, string rest, DeviceProperties device)
    {
        var settings = new List<KeyValuePair<string, string>>();

        foreach (string part in rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            int sign = part.IndexOf(SettingSign, StringComparison.Ordinal);

            if (sign <= 0 && FaultNames.TryResolve(name, out _))
            {
                return Refused(SessionRefusalKeys.SettingWithoutValue, part);
            }

            settings.Add(sign < 0
                ? new KeyValuePair<string, string>(part, string.Empty)
                : new KeyValuePair<string, string>(part[..sign], part[(sign + 1)..]));
        }

        FaultByHandReading read = FaultByHand.Read(name, settings, device);

        return read.Fault is { } fault
            ? new SessionCommand(SessionRequest.SwitchOn, Fault: fault)
            : new SessionCommand(SessionRequest.Refused, Refusal: read.Refusal);
    }

    /// <summary>A path the way the console hands one over, with or without the quotes a space calls for.</summary>
    private static string Unquoted(string path) =>
        path.Length > 1 && path[0] == '"' && path[^1] == '"' ? path[1..^1].Trim() : path;

    private static SessionCommand Refused(string key, params string[] arguments) =>
        new(SessionRequest.Refused, Refusal: new SessionRefusal(key, arguments));
}
