namespace Vpl.Adapters.Iscsi;

/// <summary>
/// Decides whether to admit a comer to an already existing device.
/// </summary>
/// <remarks>
/// One session per device, and that is the whole rule (ADR-28). The first comer is
/// admitted, every other one is refused until that one leaves.
///
/// 🔴 THIS IS NOT AUTHENTICATION AND MUST NOT BE DESCRIBED AS ONE. D30 settled that
/// the target does not authenticate anyone in v1, because the library implements no
/// CHAP at all - measured, zero members carrying CHAP, Challenge, Secret, Password or
/// Credential across 149 types. Admission never asks WHO the comer is. It asks only
/// whether somebody is already inside.
///
/// WHY THE SESSION IDENTIFIER AND NOTHING ELSE. The authorization event hands over
/// three facts and only one of them can carry a decision:
///   - InitiatorName is DECLARED BY THE CALLER, so filtering on it guards against a
///     comer who failed to lie,
///   - InitiatorEndPoint is trustworthy, coming from the TCP stack, but every local
///     process shares 127.0.0.1, so it separates nothing that matters here. The socket
///     is already bound to loopback, so a non-local address never arrives at all,
///   - ISID is assigned per session and is not a claim about identity, which is why it
///     is the one thing worth keeping.
///
/// WHAT THIS DOES NOT DEFEND AGAINST, written down rather than discovered later: a
/// process that WINS THE RACE between the target starting and the tool logging in, and
/// a process that waits for the device to be released. Both are real and both are the
/// price recorded in D30.
///
/// The lock is here because logins arrive on the library's own threads. This is not the
/// hot path - a login happens once per device, whereas a command runs tens of thousands
/// of times, and those two live under different rules.
/// </remarks>
public sealed class DeviceAdmission
{
    private readonly object _gate = new();
    private ulong? _inside;

    /// <summary>Whether a comer holds the device right now.</summary>
    /// <remarks>
    /// Reported rather than inferred. A run that refused somebody has to be able to say
    /// so, and "was anyone admitted" is not answerable from the refusal count alone.
    /// </remarks>
    public bool IsOccupied
    {
        get
        {
            lock (_gate)
            {
                return _inside.HasValue;
            }
        }
    }

    /// <summary>Number of comers turned away over the life of this device.</summary>
    public int Refused { get; private set; }

    /// <summary>Decides whether the comer identified by <paramref name="sessionId"/> may in.</summary>
    /// <returns><c>true</c> when admitted.</returns>
    public bool Admit(ulong sessionId)
    {
        lock (_gate)
        {
            // The same session asking twice is a reconnect rather than a second comer.
            // Refusing it would break our own device on a transport hiccup, which is a
            // fault this tool would then report as the application's.
            if (_inside is null || _inside.Value == sessionId)
            {
                _inside = sessionId;
                return true;
            }

            Refused++;
            return false;
        }
    }

    /// <summary>Gives the device back when the admitted session ends.</summary>
    /// <remarks>
    /// Only the session that holds it can release it. A termination arriving for some
    /// other session must not free the slot - otherwise a refused comer could hand
    /// itself the device by disconnecting.
    /// </remarks>
    public void Release(ulong sessionId)
    {
        lock (_gate)
        {
            if (_inside is not null && _inside.Value == sessionId)
            {
                _inside = null;
            }
        }
    }
}
