using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>A file on our device the application wrote to after it last asked for a flush - unflushedFile in the glossary.</summary>
/// <remarks>
/// 🔴 THE APPLICATION'S REQUESTS, NOT WHAT THE DEVICE LOST. The device can hold nothing back while a
/// file here has a million bytes, because NTFS sends a flush of its own (measured 2026-12-22,
/// ADR-71). What this says is that nobody in the application's tree asked for these bytes to be kept.
///
/// A flush counts for whoever asked, so a child that flushes the file covers what its parent wrote,
/// and a flush of the whole volume covers every file on it. A file deleted, or replaced by another
/// one renamed over it, has nothing left to lose and is not here.
/// </remarks>
/// <param name="Path">From the root of our volume, without the leading separator.</param>
/// <param name="Bytes">How many bytes were written after the flush that last covered the file.</param>
/// <param name="From">When the first of them was written.</param>
/// <param name="To">When the last of them was written.</param>
/// <param name="Writer">What is known about who wrote them.</param>
public sealed record UnflushedFile(string Path, long Bytes, RunInstant From, RunInstant To, UnflushedWriter Writer);

/// <summary>What is known about the process that left a file unflushed.</summary>
public enum UnflushedWriter
{
    /// <summary>A process of the application that had ended when the device's evidence closed, so no flush could still come.</summary>
    Ended,

    /// <summary>A process of the application that was still running then, and could still have flushed.</summary>
    StillRunning,

    /// <summary>
    /// Nobody asked to write: the bytes came from a file mapped into memory, which the system moves
    /// for whoever mapped it. The application had the file open, and that is all that is known.
    /// </summary>
    Unknown,
}
