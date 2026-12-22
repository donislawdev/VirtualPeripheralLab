namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Reads the initiator's printed session list and finds the session for one target.
/// </summary>
/// <remarks>
/// 🔴 A CLASS OF ITS OWN BECAUSE IT IS PURE, and the split is the same one the rest of
/// this adapter already makes. Everything here is text in, text out - no handle, no
/// service, no socket - so it carries no platform attribute and can be tested without
/// a device, without administrator rights and without Windows agreeing to co-operate.
/// The half that talks to the machine stays in <see cref="WindowsStorage"/>.
///
/// 🔴 IT MATCHES ON VALUES AND NEVER ON LABELS, AND THAT IS A MEASUREMENT RATHER THAN
/// A PREFERENCE. Until 2026-09-03 the session was found by comparing the text to the
/// left of the colon against "Session Id" and "Target Name". Measured that day on a
/// Polish Windows 11: the initiator prints "Identyfikator sesji" and "Nazwa obiektu
/// docelowego", so neither comparison ever matched, so the session id was never found,
/// so releasing a device never logged anything out. The tool cleaned up correctly only
/// on machines whose interface language happened to be English - which every live proof
/// so far was run on, which is exactly why nothing caught it.
///
/// ⚠️ THE SAME MEASUREMENT CLEARED sc.exe OF THE SAME CHARGE. Its output is English on
/// that same Polish machine - "STATE : 4  RUNNING" - so the service check that reads it
/// is correct and was deliberately left alone. Two tools from the same vendor on the
/// same machine, one translated and one not.
///
/// The value we look for is one this tool composed itself, so comparing against it is
/// exact rather than shaped like a guess. That matters more than it looks: the list
/// prints the INITIATOR node name too, and it also begins with "iqn.", so a rule like
/// "the value that looks like a target name" would match the wrong line half the time.
/// </remarks>
public static class InitiatorSessionList
{
    /// <summary>
    /// The session id the initiator holds for one target name, or null when there is none.
    /// </summary>
    /// <remarks>
    /// Null means NOT FOUND and never "there is none, so nothing to do". The caller
    /// reports a session it could not find as cleanup that did not happen, rather than
    /// assuming the absence of evidence.
    /// </remarks>
    public static string? SessionIdFor(string listOutput, string targetName)
    {
        ArgumentNullException.ThrowIfNull(listOutput);
        ArgumentNullException.ThrowIfNull(targetName);

        if (targetName.Length == 0)
        {
            // An empty name would match an empty value and hand back whatever session
            // happened to be listed first. Refusing beats answering about a stranger.
            return null;
        }

        foreach ((string session, string value) in ValuesBySession(listOutput))
        {
            if (value.Equals(targetName, StringComparison.OrdinalIgnoreCase))
            {
                return session;
            }
        }

        return null;
    }

    /// <summary>The ids of every session whose target name begins with this prefix, each one once.</summary>
    /// <remarks>
    /// An empty prefix would match every session on the machine, somebody else's disks included, so it
    /// matches none.
    /// </remarks>
    public static IReadOnlyList<string> SessionIdsUnder(string listOutput, string targetNamePrefix)
    {
        ArgumentNullException.ThrowIfNull(listOutput);
        ArgumentNullException.ThrowIfNull(targetNamePrefix);

        return targetNamePrefix.Length == 0
            ? []
            : [.. ValuesBySession(listOutput)
                .Where(entry => entry.Value.StartsWith(targetNamePrefix, StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.Session)
                .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Every printed value with the id of the session whose block it stands in.</summary>
    /// <remarks>
    /// The id opens its block, so it is remembered on the way past and belongs to everything after it
    /// until the next one. What is printed before the first id belongs to no session.
    /// </remarks>
    private static IEnumerable<(string Session, string Value)> ValuesBySession(string listOutput)
    {
        string? candidate = null;

        // Split on the line feed alone, so a list carrying either line ending reads the
        // same. The carriage return, when there is one, is removed by trimming the value.
        foreach (string line in listOutput.Split('\n'))
        {
            int separator = line.IndexOf(':', StringComparison.Ordinal);
            if (separator < 0)
            {
                continue;
            }

            // The FIRST colon only. A target name contains colons of its own, and
            // splitting on all of them would cut the value being looked for in half.
            string value = line[(separator + 1)..].Trim();

            if (LooksLikeSessionId(value))
            {
                candidate = value;
            }
            else if (candidate is not null)
            {
                yield return (candidate, value);
            }
        }
    }

    /// <summary>Whether a value has the shape of an initiator session id.</summary>
    /// <remarks>
    /// Two runs of hexadecimal digits joined by one hyphen, as measured:
    /// ffff928b6828f010-400001370000000e. Deliberately narrow, because every other
    /// value in the list has to fall outside it - the initiator node name carries
    /// dots and a colon, the session identifiers carry spaces, and a connection count
    /// carries no hyphen at all.
    ///
    /// Written out rather than expressed as a pattern, so that reading someone else's
    /// printed output never runs a matcher over it.
    /// </remarks>
    private static bool LooksLikeSessionId(string value)
    {
        int hyphen = value.IndexOf('-', StringComparison.Ordinal);

        if (hyphen <= 0 || hyphen == value.Length - 1)
        {
            return false;
        }

        if (value.IndexOf('-', hyphen + 1) >= 0)
        {
            return false;
        }

        foreach (char character in value)
        {
            if (character != '-' && !Uri.IsHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}
