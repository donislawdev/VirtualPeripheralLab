namespace Vpl.Core.Devices;

/// <summary>
/// How a verifying read reached the device, and whether it could have been answered
/// from the system cache instead.
/// </summary>
/// <remarks>
/// 🔴 THIS EXISTS BECAUSE OF A MEASUREMENT, and without it the evidence in this
/// product is worth nothing. The same content read from the same device by two routes
/// gave 0 differing bytes through the file system and 8 by a raw sector read that
/// bypassed the cache. The system masked a fault we had injected ourselves (ADR-2).
///
/// So a read is not evidence until it says how it was taken. Architecture 5b makes
/// this binding: a route the cache may have served earns verdictStatus blocked and
/// exit code 11, never "passed". The tool never says the data is intact when it
/// cannot tell - a silently passed integrity verdict is worse than none.
///
/// FOUR VALUES BECAUSE THERE ARE FOUR STATES, and collapsing any two of them loses a
/// distinction somebody has to act on. "I did not need to read" is not "I did not
/// read", and "I read and it means nothing" is neither of those.
/// </remarks>
public enum ReadPath
{
    /// <summary>This fault's proof does not rest on reading at all.</summary>
    /// <remarks>
    /// The write-error case: the evidence is the error code the system delivered, and
    /// no verifying read is owed. Distinct from <see cref="Missing"/> on purpose - one
    /// is a complete answer, the other is a hole.
    /// </remarks>
    NotNeeded = 0,

    /// <summary>The proof rests on reading, and no read happened.</summary>
    /// <remarks>
    /// Blocked rather than failed. A missing read says nothing about the device, so
    /// reporting it as "the fault did not bite" would be inventing a finding.
    /// </remarks>
    Missing = 1,

    /// <summary>Read by a route the system may have answered from its own cache.</summary>
    /// <remarks>
    /// 🔴 THE WHOLE POINT OF THIS TYPE. A result taken this way looks exactly like a
    /// clean device and is not one. Blocked, never "passed".
    /// </remarks>
    SystemBuffered = 2,

    /// <summary>Read by a route known to reach the device itself.</summary>
    DeviceDirect = 3,
}
