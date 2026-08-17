namespace Vpl.Core.Devices;

/// <summary>
/// The answer to the closed question "is this a device I created in this run".
/// </summary>
/// <remarks>
/// A refusal is a returned value, not an exception. Refusing an unsafe target is a
/// normal answer to a normal question, and an exception thrown routinely stops
/// meaning anything.
///
/// The refusal carries its own exit code rather than leaving the caller to pick
/// one, because a code chosen at the entry point silently defaults every new
/// failure mode to the generic one.
/// </remarks>
public sealed record TargetDecision
{
    private TargetDecision(bool isAllowed, string? refusalMessageKey, ExitCode exitCode)
    {
        IsAllowed = isAllowed;
        RefusalMessageKey = refusalMessageKey;
        ExitCode = exitCode;
    }

    /// <summary>True only when the target is proven to belong to this run.</summary>
    public bool IsAllowed { get; }

    /// <summary>
    /// Translation key describing the refusal, never the message itself. User facing
    /// text is never a literal in code.
    /// </summary>
    public string? RefusalMessageKey { get; }

    /// <summary>How a run ends if it stops here.</summary>
    public ExitCode ExitCode { get; }

    public static TargetDecision Allow() =>
        new(isAllowed: true, refusalMessageKey: null, exitCode: ExitCode.Ok);

    public static TargetDecision Refuse(string refusalMessageKey) =>
        new(isAllowed: false, refusalMessageKey, ExitCode.UnsafeTarget);
}

/// <summary>Translation keys used when a target is refused.</summary>
public static class TargetRefusalKeys
{
    /// <summary>No claim held by this run matches the resolved target.</summary>
    public const string NotCreatedByThisRun = "error.target.notCreatedByThisRun";

    /// <summary>The adapter produced an empty identity, so nothing can be proven.</summary>
    public const string UnresolvedIdentity = "error.target.unresolvedIdentity";
}
