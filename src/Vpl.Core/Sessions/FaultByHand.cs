using System.Globalization;
using Vpl.Core.Devices;

namespace Vpl.Core.Sessions;

/// <summary>When a fault switched on by hand is to take effect.</summary>
/// <param name="BytesLater">After this many more bytes have been written to the device. Zero does not wait for any.</param>
/// <param name="SecondsLater">After this many seconds, so that a person can get back to the application they test.</param>
public readonly record struct FaultMoment(long BytesLater, int SecondsLater)
{
    /// <summary>The setting that waits for writes, named as the trigger of a scenario is.</summary>
    public const string BytesWritten = "bytesWritten";

    /// <summary>The setting that waits for the clock. A scenario has none, because a clock differs from machine to machine.</summary>
    public const string Seconds = "seconds";

    /// <summary>A tebibyte. Hundreds of times what a device made here holds, so anything above it is a slip.</summary>
    public const long LargestBytes = 1L << 40;

    /// <summary>An hour. Longer than anybody waits with a hand on the device.</summary>
    public const int LargestSeconds = 3600;

    /// <summary>At once.</summary>
    public static FaultMoment Now => default;
}

/// <summary>A fault a person switches on, with its settings and its moment - ADR-78.</summary>
/// <param name="Name">The name from the catalogue, the same as in a scenario.</param>
/// <param name="Kind">The fault.</param>
/// <param name="Parameters">What the fault takes.</param>
/// <param name="Frequency">How often it strikes.</param>
/// <param name="Moment">When it is to take effect.</param>
public sealed record FaultByHand(
    string Name, FaultKind Kind, FaultParameters Parameters, FaultFrequency Frequency, FaultMoment Moment)
{
    /// <summary>Reads a fault from what a person typed or chose.</summary>
    /// <remarks>
    /// Both surfaces come through here, so a value the window takes is one the console takes, and both are one a
    /// scenario takes. Only the first thing wrong is named: it is one line or one form, corrected in a moment.
    /// </remarks>
    /// <param name="name">The name of the fault.</param>
    /// <param name="settings">Names and values as text. A name given twice is refused.</param>
    /// <param name="device">The device it is for.</param>
    public static FaultByHandReading Read(
        string name, IReadOnlyList<KeyValuePair<string, string>> settings, DeviceProperties device)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(device);

        if (!FaultNames.TryResolve(name, out FaultKind kind))
        {
            return FaultByHandReading.Refused(SessionRefusalKeys.UnknownWord, name);
        }

        if (FaultBehaviour.NeedsAFileSystem(kind) && !device.WillCarryAFileSystem)
        {
            return FaultByHandReading.Refused(SessionRefusalKeys.NeedsAFileSystem, name);
        }

        IReadOnlyList<FaultSetting> taken = [.. FaultSettings.Of(kind, device.SizeBytes), .. Moments];
        var given = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach ((string setting, string text) in settings)
        {
            if (Judge(name, setting, text, taken, given) is { } refusal)
            {
                return new FaultByHandReading(null, refusal);
            }
        }

        if (taken.FirstOrDefault(setting => setting.IsRequired && !given.ContainsKey(setting.Name)) is { } missing)
        {
            return FaultByHandReading.Refused(SessionRefusalKeys.SettingMissing, name, missing.Name);
        }

        if (given.ContainsKey(FaultMoment.BytesWritten) && given.ContainsKey(FaultMoment.Seconds))
        {
            return FaultByHandReading.Refused(SessionRefusalKeys.TwoMoments, FaultMoment.BytesWritten, FaultMoment.Seconds);
        }

        return new FaultByHandReading(Built(name, kind, given), null);
    }

    private static readonly FaultSetting[] Moments =
    [
        new(FaultMoment.BytesWritten, 1, FaultMoment.LargestBytes, IsRequired: false, IsBytes: true),
        new(FaultMoment.Seconds, 1, FaultMoment.LargestSeconds, IsRequired: false),
    ];

    private static SessionRefusal? Judge(
        string fault, string setting, string text, IReadOnlyList<FaultSetting> taken, Dictionary<string, long> given)
    {
        if (taken.FirstOrDefault(known => string.Equals(known.Name, setting, StringComparison.Ordinal)) is not { } limits)
        {
            return new SessionRefusal(
                SessionRefusalKeys.SettingUnknown, [fault, setting, string.Join(", ", taken.Select(known => known.Name))]);
        }

        bool isRead = limits.IsBytes
            ? ByteAmount.TryRead(text, out long value)
            : long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

        if (!isRead || value < limits.Smallest || value > limits.Largest)
        {
            return new SessionRefusal(
                limits.IsBytes ? SessionRefusalKeys.AmountOutOfRange : SessionRefusalKeys.SettingOutOfRange,
                [setting, Plain(limits.Smallest), Plain(limits.Largest)]);
        }

        return given.TryAdd(setting, value) ? null : new SessionRefusal(SessionRefusalKeys.SettingTwice, [setting]);
    }

    private static FaultByHand Built(string name, FaultKind kind, Dictionary<string, long> given)
    {
        FaultParameters parameters = kind switch
        {
            FaultKind.Latency => FaultParameters.ForLatency((int)given[FaultSettings.DelayMs]),
            FaultKind.NoSpace => FaultParameters.ForNoSpace(given.GetValueOrDefault(FaultSettings.FreeBytes)),
            _ => FaultParameters.None,
        };

        FaultFrequency frequency = given.TryGetValue(FaultSettings.OneIn, out long oneIn)
            ? new FaultFrequency((int)oneIn)
            : FaultFrequency.Always;

        return new FaultByHand(
            name,
            kind,
            parameters,
            frequency,
            new FaultMoment(
                given.GetValueOrDefault(FaultMoment.BytesWritten), (int)given.GetValueOrDefault(FaultMoment.Seconds)));
    }

    private static string Plain(long value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A fault that was read, or why it was not.</summary>
/// <param name="Fault">The fault, or null when it was refused.</param>
/// <param name="Refusal">Why, or null when it was read.</param>
public sealed record FaultByHandReading(FaultByHand? Fault, SessionRefusal? Refusal)
{
    internal static FaultByHandReading Refused(string key, params string[] arguments) =>
        new(null, new SessionRefusal(key, arguments));
}
