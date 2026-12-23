using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>What the input-output monitor saw during a run - the report's `monitor` object.</summary>
/// <remarks>
/// The shape and every name were decided by the owner on 2026-12-09 (ADR-67). File names come only
/// from our device and the application's work anywhere else is numbers, because the session hears
/// the whole machine (threat model 8.4).
/// </remarks>
/// <param name="Coverage">How much of the run the monitor saw.</param>
/// <param name="CoverageReasons">Why it is not whole, each once, in the order of the enum. Empty when complete.</param>
/// <param name="EventsLost">Events the session counted as lost.</param>
/// <param name="BuffersLost">Buffers the session counted as lost.</param>
/// <param name="StartedAt">When the session started listening, or null when it never did.</param>
/// <param name="StoppedAt">When it stopped, or null when it never started.</param>
/// <param name="Processes">The application's tree, its first process first. Empty when no application ran or none was seen.</param>
/// <param name="Files">Files on our device, most of the application's bytes first, at most <see cref="FileLimit"/>.</param>
/// <param name="FilesOmitted">How many more files were left out of the list.</param>
/// <param name="OutsideDevice">What the application's tree did everywhere else, as numbers.</param>
public sealed record MonitorEvidence(
    MonitorCoverage Coverage,
    IReadOnlyList<MonitorCoverageReason> CoverageReasons,
    long EventsLost,
    long BuffersLost,
    RunInstant? StartedAt,
    RunInstant? StoppedAt,
    IReadOnlyList<MonitoredProcess> Processes,
    IReadOnlyList<MonitoredFile> Files,
    int FilesOmitted,
    OutsideDeviceActivity OutsideDevice)
{
    /// <summary>The most files a report lists - ADR-67 point 2.</summary>
    /// <remarks>
    /// A program that writes a cache of a million small files would otherwise make the report
    /// longer than anybody reads and slower than a pipeline waits for. The rest is counted, never
    /// dropped without a number.
    /// </remarks>
    public const int FileLimit = 1000;

    /// <summary>What the system said when the session did not start or could not read, in its own words. Empty when nothing.</summary>
    /// <remarks>
    /// For the sentence beside the report, not for the report: the words are the system's, in the
    /// language of the machine, and the coverage reasons are what a pipeline filters on.
    /// </remarks>
    public string Problem { get; init; } = string.Empty;

    /// <summary>What the application's tree did on our device, over every file seen.</summary>
    public ApplicationOnDevice OnDevice { get; init; } = ApplicationOnDevice.Nothing;

    /// <summary>What the application's tree wrote to our device and what of it nobody there flushed.</summary>
    public FlushEvidence Flushing { get; init; } = FlushEvidence.Nothing;

    /// <summary>The files on our device the application's tree wrote and did not delete, over every file seen.</summary>
    /// <remarks>
    /// Not a key of the report, for the reason <see cref="FlushEvidence"/> gives: a rule about a lost file
    /// has to know whose it was even when the report's own list was too short to hold it.
    /// </remarks>
    public IReadOnlyList<ApplicationFile> ApplicationFiles { get; init; } = [];

    /// <summary>The files on our device that somebody else was seen writing and the application's tree was not.</summary>
    /// <remarks>
    /// 🔴 A FILE IN NEITHER LIST HAS AN UNKNOWN WRITER, however much the monitor saw. It can be the application's
    /// own under a name the monitor never met - a hard link, or the short name of a long one - and calling it
    /// somebody else's would call a device whole that lost it.
    /// </remarks>
    public IReadOnlySet<string> FilesOfOthers { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A file on our device the application's tree wrote - applicationFile in the glossary.</summary>
/// <param name="Path">From the root of our volume, without the leading separator, under the name it ended the run with.</param>
/// <param name="Writer">What is known about who wrote it.</param>
/// <param name="WasTold">Whether an operation of the application's tree on this file failed, so the application got an error from it.</param>
public sealed record ApplicationFile(string Path, FileWriter Writer, bool WasTold);

/// <summary>One process of the application's tree.</summary>
/// <param name="ProcessId">Its id while it ran.</param>
/// <param name="ParentProcessId">The id of the process that started it.</param>
/// <param name="Image">The file name of the program it ran, without its folder.</param>
/// <param name="Root">Whether it is the process the run itself started.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="EndedAt">When it ended, or null when the monitor never saw it end.</param>
/// <param name="ExitCode">The code it ended with, or null when the monitor never saw it end.</param>
/// <param name="AliveAtEvidenceClose">Whether it was still running when the device's evidence closed.</param>
/// <param name="AliveAtRelease">Whether it was still running when the device was released.</param>
public sealed record MonitoredProcess(
    int ProcessId,
    int ParentProcessId,
    string Image,
    bool Root,
    RunInstant StartedAt,
    RunInstant? EndedAt,
    int? ExitCode,
    bool AliveAtEvidenceClose,
    bool AliveAtRelease);

/// <summary>One file on our device and what was done to it.</summary>
/// <remarks>
/// ⚠️ THE THREE WRITE COUNTS ARE NOT A SPLIT. The application's and everybody else's add up to every
/// byte written, and the bytes written after the application ended are a cut across both. A write
/// the application left in the system's cache reaches the device later as a write of the system, so
/// the same data is counted once for each, which is exactly what the device was given.
/// </remarks>
/// <param name="Path">From the root of our volume, without the leading separator. The root folder itself is `\`.</param>
/// <param name="BytesWrittenByApplication">Bytes the application's tree asked to write to it, from requests that succeeded.</param>
/// <param name="BytesReadByApplication">Bytes the application's tree asked to read from it, from requests that succeeded.</param>
/// <param name="FailedOperationsOfApplication">Operations of the application's tree on it that failed.</param>
/// <param name="FirstFailureStatus">The status of the first of them, or null when none failed.</param>
/// <param name="FlushesByApplication">Flushes of the application's tree on it that succeeded.</param>
/// <param name="BytesWrittenByOthers">Bytes any other process asked to write to it, the system included.</param>
/// <param name="BytesWrittenAfterApplicationEnded">
/// Bytes of it that reached the volume after the application's first process ended - the system
/// moving cached writes, the application's own among them, and writes that skip the cache - or null
/// when that end was not seen. The same bytes may also be counted above, at their request.
/// </param>
/// <param name="Deleted">Whether it was gone when the monitor stopped.</param>
public sealed record MonitoredFile(
    string Path,
    long BytesWrittenByApplication,
    long BytesReadByApplication,
    int FailedOperationsOfApplication,
    uint? FirstFailureStatus,
    int FlushesByApplication,
    long BytesWrittenByOthers,
    long? BytesWrittenAfterApplicationEnded,
    bool Deleted)
{
    /// <summary>
    /// Bytes the application's tree asked to write after the last flush, by any process of the tree,
    /// of this file or of the whole volume. All of its bytes when there was no such flush.
    /// </summary>
    public long BytesWrittenAfterLastFlush { get; init; }
}

/// <summary>What the application's tree did on our device, over every file - the listed ones and the omitted ones.</summary>
/// <remarks>
/// Not a key of the report, which lists the files themselves. The sentence beside the report and the
/// result card say these totals, and a total taken from the list alone would come up short whenever
/// more than <see cref="MonitorEvidence.FileLimit"/> files were seen.
/// </remarks>
/// <param name="BytesWritten">Bytes the tree asked to write to files on the device, from requests that succeeded.</param>
/// <param name="BytesRead">Bytes the tree asked to read from files on the device, from requests that succeeded.</param>
/// <param name="FilesWritten">Files on the device the tree wrote at least one byte to.</param>
/// <param name="FailedOperations">Operations of the tree on files on the device that failed.</param>
/// <param name="FilesTouched">Files on the device the tree did anything to, an open included.</param>
public sealed record ApplicationOnDevice(
    long BytesWritten, long BytesRead, int FilesWritten, long FailedOperations, int FilesTouched)
{
    /// <summary>Nothing at all, for evidence without an application.</summary>
    public static ApplicationOnDevice Nothing { get; } = new(0, 0, 0, 0, 0);

    /// <summary>Whether the tree did not so much as open a file on the device.</summary>
    /// <remarks>
    /// 🔴 NOT "NO BYTES COUNTED". A program that writes through a file mapped into memory leaves
    /// its bytes to the system's paging, which counts for nobody (IoRoute), so its counted bytes
    /// are zero while it wrote all along. It still opened the file, and only a tree that opened
    /// nothing here can be said to have left the device alone - the finding OBS-117 asked for.
    /// </remarks>
    public bool DeviceLeftAlone => FilesTouched == 0;
}

/// <summary>What the application's tree wrote to our device, when it asked for a flush, and what no flush covered.</summary>
/// <remarks>
/// Not a key of the report: the report says the bytes beside each file, and the verdict says what they
/// come to. Over every file seen, so a run with more files than the report lists is judged whole.
/// </remarks>
/// <param name="FirstWriteAt">When the tree first wrote to a file that is still there, or null when it never did.</param>
/// <param name="LastWriteAt">When it last did, or null when it never did.</param>
/// <param name="FlushedAt">When the tree asked for a file or the volume to be flushed and it was, in time order.</param>
/// <param name="Unflushed">The files it wrote to after that, most bytes first.</param>
public sealed record FlushEvidence(
    RunInstant? FirstWriteAt,
    RunInstant? LastWriteAt,
    IReadOnlyList<RunInstant> FlushedAt,
    IReadOnlyList<UnflushedFile> Unflushed)
{
    /// <summary>Nothing written, for evidence without an application.</summary>
    public static FlushEvidence Nothing { get; } = new(null, null, [], []);
}

/// <summary>What the application's tree did off our device, without a single name.</summary>
/// <param name="FilesOpened">Files and folders it opened successfully.</param>
/// <param name="BytesWritten">Bytes it wrote, from operations that succeeded.</param>
/// <param name="BytesRead">Bytes it read, from operations that succeeded.</param>
public sealed record OutsideDeviceActivity(long FilesOpened, long BytesWritten, long BytesRead);
