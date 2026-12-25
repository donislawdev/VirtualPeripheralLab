using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>Faults and numbers of a session as text, the same on both surfaces and in every culture.</summary>
public static class SessionText
{
    private const string NameWithoutFile = "Manual session";

    /// <summary>How many files one sentence names. The rest are counted, and the whole list is a request away.</summary>
    private const int NamedInASentence = 5;

    /// <summary>A fault with its settings, spelled as the command that switches it on, without its moment.</summary>
    /// <param name="fault">The fault.</param>
    public static string Of(FaultByHand fault)
    {
        ArgumentNullException.ThrowIfNull(fault);

        var words = new List<string> { fault.Name };

        if (fault.Kind == FaultKind.Latency)
        {
            words.Add(Setting(FaultSettings.DelayMs, fault.Parameters.DelayMs));
        }

        if (fault is { Kind: FaultKind.NoSpace, Parameters.FreeBytes: > 0 })
        {
            words.Add(Setting(FaultSettings.FreeBytes, fault.Parameters.FreeBytes));
        }

        if (!fault.Frequency.IsAlways)
        {
            words.Add(Setting(FaultSettings.OneIn, fault.Frequency.OneIn));
        }

        return string.Join(' ', words);
    }

    /// <summary>A whole number, never in the way of the machine's culture.</summary>
    /// <param name="number">The number.</param>
    public static string Of(long number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>An error the device gave a program, as a sentence both surfaces word for themselves.</summary>
    /// <param name="trouble">The error.</param>
    public static NarratorLine Of(DeviceTrouble trouble)
    {
        ArgumentNullException.ThrowIfNull(trouble);

        string sentence = trouble switch
        {
            { CameLater: true } => SessionMessageKeys.LostBehindItsBack,
            { Operation: IoOperation.Open } => SessionMessageKeys.CouldNotOpen,
            { Operation: IoOperation.Read } => SessionMessageKeys.CouldNotRead,
            { Operation: IoOperation.Write } => SessionMessageKeys.CouldNotWrite,
            { Operation: IoOperation.Flush } => SessionMessageKeys.CouldNotFlush,
            _ => SessionMessageKeys.CouldNotChange,
        };

        return NarratorLine.Of(
            sentence,
            Program(trouble.Program),
            trouble.IsAboutTheRoot ? NarratorLine.Of(SessionMessageKeys.RootFolder) : trouble.File,
            NarratorLine.Of(SessionMessageKeys.DeviceError(trouble.Code)),
            Of(trouble.Code));
    }

    /// <summary>A program by its name, or the words for one nobody knows.</summary>
    /// <param name="name">Its name, or null.</param>
    public static object Program(string? name) => name ?? (object)NarratorLine.Of(SessionMessageKeys.SomeProgram);

    /// <summary>The first few of these files, in one line.</summary>
    /// <param name="files">The files.</param>
    internal static string SomeOf(IReadOnlyList<string> files)
    {
        string named = string.Join(", ", files.Order(StringComparer.OrdinalIgnoreCase).Take(NamedInASentence));
        return files.Count > NamedInASentence ? named + ", ..." : named;
    }

    /// <summary>
    /// The faults this device can have, each with its settings and their limits. From the same tables the reader of
    /// a request goes by, so a fault added there is in here the same day.
    /// </summary>
    /// <param name="device">The device.</param>
    internal static IEnumerable<string> FaultsFor(DeviceProperties device) => FaultNames.All
        .Select(name => (Name: name, Kind: FaultNames.TryResolve(name, out FaultKind kind) ? kind : FaultKind.None))
        .Where(fault => device.WillCarryAFileSystem || !FaultBehaviour.NeedsAFileSystem(fault.Kind))
        .Select(fault => string.Join(' ', FaultSettings.Of(fault.Kind, device.SizeBytes).Select(Limits).Prepend(fault.Name)));

    /// <summary>The name of a saved scenario: the one its file was given.</summary>
    /// <param name="path">The file.</param>
    internal static string NameFrom(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path).Trim();
        return name.Length == 0 ? NameWithoutFile : name;
    }

    /// <summary>What a saved scenario says about itself. English like every other word of a scenario file.</summary>
    /// <param name="steps">The faults in it.</param>
    internal static string DescriptionOf(IReadOnlyList<SessionStep> steps) => steps.Count == 0
        ? "The device of a manual session, saved without any fault."
        : "Switched on by hand in a manual session: " + string.Join(", ", steps.Select(step => Of(step.Fault))) + ".";

    private static string Setting(string name, long value) => $"{name}={Of(value)}";

    /// <summary>A setting with its limits, in brackets when it may be left out.</summary>
    private static string Limits(FaultSetting setting)
    {
        string limits = $"{Setting(setting.Name, setting.Smallest)}..{Of(setting.Largest)}";
        return setting.IsRequired ? limits : $"[{limits}]";
    }
}
