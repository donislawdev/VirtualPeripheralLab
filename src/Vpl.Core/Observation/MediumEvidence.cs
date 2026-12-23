using Vpl.Core.Devices;

namespace Vpl.Core.Observation;

/// <summary>What the device still held once it was, in effect, unplugged and plugged in again - the report's `medium` object.</summary>
/// <remarks>
/// 🔴 "NOT CHECKED" IS AN ANSWER THIS OWES, as the monitor owes its own (<see cref="MonitorCoverage"/>). An
/// empty list of files from a check nobody made would read as "nothing was lost" (ADR-75).
/// </remarks>
/// <param name="Check">How much of the device was checked.</param>
/// <param name="CheckReasons">Why it is not whole, each once, in the order of the enum. Empty when it is.</param>
/// <param name="BytesNotKept">
/// Bytes the device was given last for a place and does not hold there, in whole sectors, once Windows had written
/// out everything it still had. Not a count of lost file content: some of these places belong to no file.
/// </param>
/// <param name="Files">
/// Every file that is not as it was when the application ended, the ones the application wrote first.
/// </param>
public sealed record MediumEvidence(
    MediumCheck Check,
    IReadOnlyList<MediumCheckReason> CheckReasons,
    long BytesNotKept,
    IReadOnlyList<MediumFile> Files)
{
    /// <summary>The most files a report lists. The rest is counted, as in the `monitor` object (ADR-67 point 2).</summary>
    public const int FileLimit = MonitorEvidence.FileLimit;
}

/// <summary>How much of the device was checked for lost files.</summary>
public enum MediumCheck
{
    /// <summary>The device kept every byte it was given and turned no write away, so there was nothing to look for.</summary>
    NotNeeded,

    /// <summary>Every file was compared.</summary>
    Complete,

    /// <summary>Files were compared, and some may be missing from the list - the reasons say why.</summary>
    Incomplete,

    /// <summary>The check was needed and was not made - the reasons say why.</summary>
    NotMade,
}

/// <summary>One file that is not as it was when the application ended.</summary>
/// <param name="Path">From the root of the volume, without the leading separator.</param>
/// <param name="State">What became of it.</param>
/// <param name="FirstLostByte">The first byte of its content that is not on the device, for a damaged file. Null for the others.</param>
/// <param name="WrittenByApplication">Whether the application's tree wrote it, or null when that is not known.</param>
/// <param name="ApplicationWasTold">Whether the application got an error from this file, or null when that is not known.</param>
public sealed record MediumFile(
    string Path, MediumFileState State, long? FirstLostByte, bool? WrittenByApplication, bool? ApplicationWasTold)
{
    /// <summary>What is known about who wrote it, or null when nothing says the application did.</summary>
    /// <remarks>For the rule and not for the report, which says it as <see cref="WrittenByApplication"/>.</remarks>
    public FileWriter? Writer { get; init; }

    /// <summary>Whether content was lost with it. A file that came back lost nothing: its removal did not last.</summary>
    public bool LostContent => State != MediumFileState.CameBack;
}

/// <summary>What became of a file once the volume had been mounted again.</summary>
public enum MediumFileState
{
    /// <summary>It is not there any more.</summary>
    Missing,

    /// <summary>Another version of it is there, usually the one from before the application saved it.</summary>
    OtherVersion,

    /// <summary>It is there, and the device does not hold all of its content.</summary>
    Damaged,

    /// <summary>It was removed or renamed away, and it is there again.</summary>
    CameBack,
}

/// <summary>The words of the `medium` object as the report spells them, never as the enums happen to.</summary>
/// <remarks>One spelling for every surface, for the reason <see cref="MonitorWords"/> gives.</remarks>
public static class MediumWords
{
    /// <summary>How much was checked, as the report spells it.</summary>
    public static string Of(MediumCheck check) => check switch
    {
        MediumCheck.NotNeeded => "notNeeded",
        MediumCheck.Complete => "complete",
        MediumCheck.Incomplete => "incomplete",
        _ => "notMade",
    };

    /// <summary>A reason as the report spells it.</summary>
    public static string Of(MediumCheckReason reason) => reason switch
    {
        MediumCheckReason.RunInterrupted => "runInterrupted",
        MediumCheckReason.NoFileSystem => "noFileSystem",
        MediumCheckReason.VolumeDidNotComeBack => "volumeDidNotComeBack",
        MediumCheckReason.TooManyFiles => "tooManyFiles",
        MediumCheckReason.FilesUnreadable => "filesUnreadable",
        MediumCheckReason.FileGoneBeforeCheck => "fileGoneBeforeCheck",
        MediumCheckReason.TooManyPlaces => "tooManyPlaces",
        _ => "pulledOut",
    };

    /// <summary>What became of a file, as the report spells it.</summary>
    public static string Of(MediumFileState state) => state switch
    {
        MediumFileState.Missing => "missing",
        MediumFileState.OtherVersion => "otherVersion",
        MediumFileState.Damaged => "damaged",
        _ => "cameBack",
    };
}
