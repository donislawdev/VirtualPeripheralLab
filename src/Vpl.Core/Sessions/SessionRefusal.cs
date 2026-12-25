namespace Vpl.Core.Sessions;

/// <summary>Why something typed or chosen in a manual session was not done.</summary>
/// <param name="MessageKey">The sentence.</param>
/// <param name="Arguments">What it names.</param>
public sealed record SessionRefusal(string MessageKey, IReadOnlyList<string> Arguments);

/// <summary>The sentences behind the refusals of a manual session.</summary>
public static class SessionRefusalKeys
{
    /// <summary>Neither a fault nor a command.</summary>
    public const string UnknownWord = "error.session.unknownWord";

    /// <summary>A fault that fills a volume, on a device without one.</summary>
    public const string NeedsAFileSystem = "error.session.needsAFileSystem";

    /// <summary>The fault has no such setting.</summary>
    public const string SettingUnknown = "error.session.settingUnknown";

    /// <summary>The value is not a whole number within the limits.</summary>
    public const string SettingOutOfRange = "error.session.settingOutOfRange";

    /// <summary>The value is not an amount of bytes within the limits.</summary>
    public const string AmountOutOfRange = "error.session.amountOutOfRange";

    /// <summary>The same setting twice, where only one could count.</summary>
    public const string SettingTwice = "error.session.settingTwice";

    /// <summary>The fault means nothing without this setting.</summary>
    public const string SettingMissing = "error.session.settingMissing";

    /// <summary>Waiting for writes and for the clock at once.</summary>
    public const string TwoMoments = "error.session.twoMoments";

    /// <summary>A setting without a value.</summary>
    public const string SettingWithoutValue = "error.session.settingWithoutValue";

    /// <summary>The command takes nothing after its name.</summary>
    public const string TakesNothing = "error.session.takesNothing";

    /// <summary>Saving without saying where.</summary>
    public const string SaveNeedsAPath = "error.session.saveNeedsAPath";

    /// <summary>A line no request can be as long as. Argument: how many characters are read of one.</summary>
    public const string LineTooLong = "error.session.lineTooLong";
}
