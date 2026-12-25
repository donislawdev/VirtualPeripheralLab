using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Gui;

/// <summary>Where the device of a manual session comes from.</summary>
public enum DeviceSort
{
    /// <summary>A drive that can be pulled out, which is what most people save to.</summary>
    UsbDrive,

    /// <summary>A disk that stays in the computer.</summary>
    FixedDisk,

    /// <summary>The device a scenario file describes.</summary>
    FromScenario,
}

/// <summary>What is wrong with the name of the drive, as a sentence to be filled in.</summary>
/// <param name="Key">The sentence.</param>
/// <param name="Arguments">What it names.</param>
public sealed record LabelProblem(string Key, params object[] Arguments);

/// <summary>The device chosen on the manual screen, before it is created - ADR-78 point 2.</summary>
/// <param name="Sort">Where it comes from.</param>
/// <param name="SizeBytes">How big it is, one of <see cref="Sizes"/>.</param>
/// <param name="FileSystem">One of <see cref="FileSystems"/>.</param>
/// <param name="Label">The name Windows shows beside the drive letter. Empty leaves the drive without one.</param>
public sealed record ManualDeviceChoice(DeviceSort Sort, long SizeBytes, string FileSystem, string Label)
{
    /// <summary>The argument that hands the choice to the window started again as administrator.</summary>
    public const string ArgumentPrefix = "--device=";

    private const char Separator = ':';
    private const string WithoutTheShortLimit = "NTFS";
    private const int LongestShortLabel = 11;
    private const int LongestNtfsLabel = 32;

    /// <summary>What a label on FAT32 must not hold, by the documentation of the label command of Windows.</summary>
    private const string NotInALabel = "*?/\\|.,;:+=[]<>\"";

    /// <summary>
    /// The sizes on offer. All of the device is in memory, so the largest is one that an ordinary computer spares
    /// twice: the fault with a write cache keeps a second copy.
    /// </summary>
    public static IReadOnlyList<long> Sizes { get; } = [64L << 20, 128L << 20, 256L << 20, 512L << 20, 1L << 30];

    /// <summary>The file systems on offer, the ones Windows formats a drive with.</summary>
    public static IReadOnlyList<string> FileSystems { get; } = ["exFAT", "FAT32", "NTFS"];

    /// <summary>The device a person gets by changing nothing, the same one the console creates without a file.</summary>
    public static ManualDeviceChoice Usual { get; } = new(
        DeviceSort.UsbDrive,
        SessionDevice.Usual.SizeBytes!.Value,
        SessionDevice.Usual.FileSystem!,
        SessionDevice.Usual.VolumeLabel!);

    /// <summary>What stops the name, or null when Windows will take it.</summary>
    public LabelProblem? LabelProblem
    {
        get
        {
            int longest = FileSystem == WithoutTheShortLimit ? LongestNtfsLabel : LongestShortLabel;

            if (Label.Length > longest)
            {
                return new LabelProblem(ManualStrings.LabelTooLong, FileSystem, longest);
            }

            return Label.Any(letter => char.IsControl(letter) || NotInALabel.Contains(letter, StringComparison.Ordinal))
                ? new LabelProblem(ManualStrings.LabelHasASign, string.Join(' ', NotInALabel.ToCharArray()))
                : null;
        }
    }

    /// <summary>The device to create. A scenario's device comes from its file and not from here.</summary>
    public DeviceProperties ToDevice() => SessionDevice.Usual with
    {
        SizeBytes = SizeBytes,
        FileSystem = FileSystem,
        VolumeLabel = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim(),
        Removable = Sort != DeviceSort.FixedDisk,
    };

    /// <summary>The choice as one argument of a command line.</summary>
    public string ToArgument() => ArgumentPrefix + string.Join(
        Separator, Sort, SizeBytes.ToString(CultureInfo.InvariantCulture), FileSystem, LabelProblem is null ? Label : Usual.Label);

    /// <summary>
    /// Reads the choice back. Only what this window itself writes is taken, and anything else is the usual device:
    /// the person sees on the screen what will be created and can change it there.
    /// </summary>
    /// <param name="text">What stands after <see cref="ArgumentPrefix"/>.</param>
    public static ManualDeviceChoice Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Split(Separator) is [var sort, var size, var fileSystem, var label]
            && Enum.GetValues<DeviceSort>().Any(known => known.ToString() == sort)
            && Sizes.Any(known => known.ToString(CultureInfo.InvariantCulture) == size)
            && FileSystems.Contains(fileSystem, StringComparer.Ordinal)
            && new ManualDeviceChoice(
                Enum.Parse<DeviceSort>(sort), long.Parse(size, CultureInfo.InvariantCulture), fileSystem, label)
                is { LabelProblem: null } choice
            ? choice
            : Usual;
    }
}
