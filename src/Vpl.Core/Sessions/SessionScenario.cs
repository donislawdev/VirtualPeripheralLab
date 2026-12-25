using System.Globalization;
using System.Text;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Core.Sessions;

/// <summary>Writes the faults of a manual session down as a scenario - ADR-78 point 9.</summary>
/// <remarks>
/// A new file from nothing, so the rule against writing a person's file out again (ADR-5) does not come into it:
/// there is no comment of theirs to lose. What it writes is only ever read back by the reader every scenario goes
/// through, and tests hold the two together.
///
/// It says what to break and never what to run, like every scenario (D19).
/// </remarks>
public static class SessionScenario
{
    /// <summary>
    /// What draws one operation in N. The format asks for a seed in every scenario, and the session draws with the
    /// same one, so the saved scenario strikes the same operations.
    /// </summary>
    public const long Seed = 1;

    /// <summary>The text of the scenario.</summary>
    /// <param name="device">The device of the session.</param>
    /// <param name="steps">The faults, from <see cref="SessionJournal.Steps"/>.</param>
    /// <param name="name">What the scenario is called.</param>
    /// <param name="description">What it says about itself.</param>
    public static string Compose(DeviceProperties device, IReadOnlyList<SessionStep> steps, string name, string description)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        var text = new StringBuilder();
        Line(text, $"{SchemaVersion.Field}: {Plain(SchemaVersion.Understood)}");
        Line(text, string.Empty);
        Line(text, "meta:");
        Line(text, $"  name: {Quoted(name)}");
        Line(text, $"  description: {Quoted(description)}");
        Line(text, $"  seed: {Plain(Seed)}");
        Line(text, string.Empty);
        WriteDevice(text, device);
        Line(text, string.Empty);
        WriteTimeline(text, steps);
        return text.ToString();
    }

    private static void WriteDevice(StringBuilder text, DeviceProperties device)
    {
        Line(text, "device:");
        Field(text, "sizeBytes", Plain(device.SizeBytes));
        Field(text, "declaredSizeBytes", Plain(device.DeclaredSizeBytes));
        Field(text, "sectorSize", device.SectorSize?.ToScenarioValue());
        Field(text, "fileSystem", device.FileSystem);
        Field(text, "volumeLabel", device.VolumeLabel is { } label ? Quoted(label) : null);
        Field(text, "removable", device.Removable switch { true => "true", false => "false", null => null });
        Field(text, "driveLetter", device.DriveLetter?.ToScenarioValue());
    }

    private static void WriteTimeline(StringBuilder text, IReadOnlyList<SessionStep> steps)
    {
        if (steps.Count == 0)
        {
            Line(text, "timeline: []");
            return;
        }

        Line(text, "timeline:");

        foreach (SessionStep step in steps)
        {
            Line(text, step.ThresholdBytes == 0
                ? "  - on: { start: true }"
                : $"  - on: {{ {FaultMoment.BytesWritten}: {Plain(step.ThresholdBytes)} }}");
            Line(text, $"    apply: {step.Fault.Name}");

            if (step.Fault.Kind == FaultKind.Latency)
            {
                Line(text, $"    with: {{ {FaultSettings.DelayMs}: {Plain(step.Fault.Parameters.DelayMs)} }}");
            }

            if (step.Fault is { Kind: FaultKind.NoSpace, Parameters.FreeBytes: > 0 })
            {
                Line(text, $"    with: {{ {FaultSettings.FreeBytes}: {Plain(step.Fault.Parameters.FreeBytes)} }}");
            }

            if (!step.Fault.Frequency.IsAlways)
            {
                Line(text, $"    modifiers: {{ frequency: {{ {FaultSettings.OneIn}: {Plain(step.Fault.Frequency.OneIn)} }} }}");
            }
        }
    }

    private static void Field(StringBuilder text, string name, string? value)
    {
        if (value is not null)
        {
            Line(text, $"  {name}: {value}");
        }
    }

    private static string? Plain(long? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static void Line(StringBuilder text, string line) => text.Append(line).Append('\n');

    /// <summary>
    /// The one form of text in which YAML can hold any character at all. A label or a name is a person's own words
    /// and may hold a colon, a quote or a line break.
    /// </summary>
    private static string Quoted(string value)
    {
        var quoted = new StringBuilder(value.Length + 2).Append('"');

        // By whole characters, so that half of one, which no file can hold, comes out as the sign for an unreadable one.
        foreach (Rune character in value.EnumerateRunes())
        {
            _ = character.Value switch
            {
                '"' => quoted.Append("\\\""),
                '\\' => quoted.Append("\\\\"),
                _ when Rune.IsControl(character) || character.Value is 0x2028 or 0x2029 or 0xFEFF or 0xFFFE or 0xFFFF =>
                    quoted.Append("\\u").Append(character.Value.ToString("X4", CultureInfo.InvariantCulture)),
                _ => quoted.Append(character.ToString()),
            };
        }

        return quoted.Append('"').ToString();
    }
}
