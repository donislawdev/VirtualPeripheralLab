namespace Vpl.Core.Devices;

/// <summary>
/// Enforces the rule the whole product depends on: the tool never touches a
/// physical device belonging to the user.
/// </summary>
/// <remarks>
/// The question is CLOSED - "is this a device I created in this run" - and never
/// open, such as "does this look physical". An open question lets through
/// everything nobody thought of, and the list of shapes a physical disk can take is
/// not knowable in advance. A closed question rejects everything unproven, so it
/// errs on the safe side.
///
/// The question is asked of our own claims, never of the target. An object that
/// describes itself as ours is exactly what this guard must reject, not what it
/// should believe.
///
/// The check runs AFTER the adapter has resolved whatever the user pointed at.
/// Checking before resolution would compare a name rather than a device.
/// </remarks>
public static class TargetGuard
{
    /// <summary>
    /// Decides whether an operation may touch the resolved target.
    /// </summary>
    /// <param name="resolvedTarget">Identity produced by an adapter after resolution.</param>
    /// <param name="currentRun">The run asking for permission.</param>
    /// <param name="claimsHeldByThisRun">Every claim this run holds.</param>
    public static TargetDecision Evaluate(
        DeviceId resolvedTarget,
        RunId currentRun,
        IEnumerable<DeviceClaim> claimsHeldByThisRun)
    {
        ArgumentNullException.ThrowIfNull(claimsHeldByThisRun);

        // An identity the adapter could not resolve proves nothing, so it is refused
        // rather than compared. An empty value must never match an empty claim.
        if (string.IsNullOrWhiteSpace(resolvedTarget.Value))
        {
            return TargetDecision.Refuse(TargetRefusalKeys.UnresolvedIdentity);
        }

        foreach (DeviceClaim claim in claimsHeldByThisRun)
        {
            // Both halves matter. A claim from another run is not ours, which is what
            // stops an interrupted run from handing its leftovers to the next one.
            if (claim.RunId == currentRun &&
                string.Equals(claim.DeviceId.Value, resolvedTarget.Value, StringComparison.Ordinal))
            {
                return TargetDecision.Allow();
            }
        }

        return TargetDecision.Refuse(TargetRefusalKeys.NotCreatedByThisRun);
    }
}
