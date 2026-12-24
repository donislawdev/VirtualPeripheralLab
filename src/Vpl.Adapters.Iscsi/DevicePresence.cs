namespace Vpl.Adapters.Iscsi;

/// <summary>Whether this run's device is there at all, which is a question before every other one - ADR-76.</summary>
/// <remarks>
/// One per device, shared by whatever takes the device away or puts it back and by
/// <see cref="PullableTarget"/>, which answers accordingly.
///
/// Volatile because the threads that serve commands read it, while the run's thread or one of theirs
/// writes it. Nothing else has to be seen together with it, so there is no lock.
/// </remarks>
internal sealed class DevicePresence
{
    private volatile bool _isGone;

    /// <summary>Whether every answer now says that there is no such device.</summary>
    public bool IsGone => _isGone;

    /// <summary>From now on every answer says that there is no such device.</summary>
    public void Leave() => _isGone = true;

    /// <summary>The device answers again, with everything it had taken before it went.</summary>
    public void Return() => _isGone = false;
}
