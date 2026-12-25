using Vpl.Core.Devices;

namespace Vpl.Core.Sessions;

/// <summary>One number that a fault switched on by hand takes, under the name the scenario format gives it.</summary>
/// <param name="Name">The name, the same in a scenario, in the console and in the window.</param>
/// <param name="Smallest">The smallest value a scenario would accept.</param>
/// <param name="Largest">The largest one.</param>
/// <param name="IsRequired">
/// Whether the fault means nothing without it. Nobody chooses a value for the person: the format has no default
/// there either, because the number is the size of their experiment.
/// </param>
/// <param name="IsBytes">Whether it is an amount of bytes, which may be written with KB, MB or GB after it.</param>
public sealed record FaultSetting(string Name, long Smallest, long Largest, bool IsRequired, bool IsBytes = false);

/// <summary>Which numbers each fault takes - ADR-78.</summary>
/// <remarks>
/// A list, so that the window builds its fields from it and the console names them in a refusal, and a new fault
/// is one line here. The limits are the format's own. A test asks the scenario reader about the edges of every
/// setting, so the two cannot come apart quietly.
/// </remarks>
public static class FaultSettings
{
    /// <summary>How long the device holds every operation back, in milliseconds.</summary>
    public const string DelayMs = "delayMs";

    /// <summary>How much space stays free on the volume, in bytes.</summary>
    public const string FreeBytes = "freeBytes";

    /// <summary>One operation in how many the fault strikes. Without it, every one.</summary>
    public const string OneIn = "oneIn";

    /// <summary>The settings of one fault on one device.</summary>
    /// <param name="fault">The fault.</param>
    /// <param name="deviceSizeBytes">The size of the device, which no free space can exceed.</param>
    public static IReadOnlyList<FaultSetting> Of(FaultKind fault, long? deviceSizeBytes)
    {
        var settings = new List<FaultSetting>(2);

        if (FaultBehaviour.DelaysOperations(fault))
        {
            settings.Add(new FaultSetting(
                DelayMs, FaultLimits.SmallestLatencyDelayMs, FaultLimits.LargestMeasuredLatencyDelayMs, IsRequired: true));
        }

        if (fault == FaultKind.NoSpace)
        {
            settings.Add(new FaultSetting(FreeBytes, 0, deviceSizeBytes ?? long.MaxValue, IsRequired: false, IsBytes: true));
        }

        if (FaultBehaviour.AcceptsFrequency(fault))
        {
            settings.Add(new FaultSetting(
                OneIn, FaultLimits.SmallestFrequencyOneIn, FaultLimits.LargestFrequencyOneIn, IsRequired: false));
        }

        return settings;
    }
}
