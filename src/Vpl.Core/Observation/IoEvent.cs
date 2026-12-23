using Vpl.Core.Runs;

namespace Vpl.Core.Observation;

/// <summary>What an observed file operation did, in the kinds the monitor tells apart.</summary>
/// <remarks>
/// Fewer kinds than the kernel reports, on purpose. The report counts bytes, flushes and failures,
/// and every other request made of an open file - closing it, setting its size, asking for a
/// rename - matters only as something the application did to that file and as a status that may
/// have failed. A failed size change is how a full volume first shows itself.
/// </remarks>
public enum IoOperation
{
    /// <summary>The file was opened or created.</summary>
    Open,

    /// <summary>Bytes were read from the file.</summary>
    Read,

    /// <summary>Bytes were written to the file.</summary>
    Write,

    /// <summary>The file's cached data was asked to reach the device.</summary>
    Flush,

    /// <summary>Anything else asked of an open file.</summary>
    Other,
}

/// <summary>How an observed operation reaches the volume - ioRoute in the glossary.</summary>
/// <remarks>
/// 🔴 ONE WRITE OF AN APPLICATION IS SEEN TWICE WHEN IT GOES THROUGH THE CACHE - measured in M1 and
/// again by probe a4b2 on 2026-12-09. The request lands in the system's cache, and the system
/// later moves the same bytes to the volume as paging, in the application's own context when it
/// flushes or writes through, and in the System process otherwise. Counting both doubled every
/// cached write. So the requests say who asked and how much, and only what reaches the volume -
/// paging and uncached requests - says when the device received it.
/// </remarks>
public enum IoRoute
{
    /// <summary>A request the system serves from its cache. A write reaches the volume later, as paging.</summary>
    Cached,

    /// <summary>A request that goes to the volume itself, past the cache.</summary>
    Uncached,

    /// <summary>
    /// The system moving a file's cached or mapped pages to or from the volume, in whatever
    /// process's context it happens. Nobody's request.
    /// </summary>
    Paging,
}

/// <summary>One observed file operation - ioEvent in the glossary.</summary>
/// <remarks>
/// 🔴 A NAME FROM ANYWHERE BUT OUR VOLUME NEVER GETS THIS FAR - architecture 5e, threat model 8.4.
/// The kernel session sees the file names of the whole machine, so the adapter drops every name
/// outside our volume while decoding, and an operation elsewhere arrives here with no path at all.
/// That is enough for the numbers the report keeps about the application's work outside the device.
/// </remarks>
/// <param name="At">When the operation was issued, on the run's clock.</param>
/// <param name="ProcessId">
/// The process it was made for. That is the one it was issued in, or the one that opened the file when
/// the system copies it on that process's behalf. For paging it says nothing about who asked for the bytes.
/// </param>
/// <param name="Operation">What it did.</param>
/// <param name="DevicePath">
/// Where on our volume, from its root and with the leading separator (`\logs\out.bin`, the root
/// folder itself is `\`), or null when the file is somewhere else or its name was never seen.
/// </param>
/// <param name="Bytes">How many bytes it moved, as the system said when it ended. Zero when it moves none.</param>
/// <param name="Status">The status the operation ended with, as the kernel gives it.</param>
/// <param name="Route">How it reaches the volume. Only reads and writes have a route other than a cached request.</param>
/// <param name="Folder">For an open, whether it asked for a folder. False for everything else.</param>
public readonly record struct IoEvent(
    RunInstant At,
    int ProcessId,
    IoOperation Operation,
    string? DevicePath,
    long Bytes,
    uint Status,
    IoRoute Route = IoRoute.Cached,
    bool Folder = false);

/// <summary>A process that started while the monitor was listening.</summary>
/// <param name="At">When it started, on the run's clock.</param>
/// <param name="ProcessId">Its id. Ids come back after a process ends, so it is never the identity.</param>
/// <param name="SequenceNumber">A number no other process of the session was given, which is the identity. Never zero.</param>
/// <param name="ParentProcessId">The id of the process that started it.</param>
/// <param name="ParentSequenceNumber">The sequence number of the process that started it, or zero when that one was running before the session began.</param>
/// <param name="Image">The program it runs. The monitor keeps only the file name.</param>
public readonly record struct ProcessStart(
    RunInstant At,
    int ProcessId,
    long SequenceNumber,
    int ParentProcessId,
    long ParentSequenceNumber,
    string Image);

/// <summary>A process that ended while the monitor was listening.</summary>
/// <param name="At">When it ended, on the run's clock.</param>
/// <param name="ProcessId">Its id.</param>
/// <param name="SequenceNumber">Its sequence number, which is how the end finds its start.</param>
/// <param name="ExitCode">The code it ended with.</param>
public readonly record struct ProcessEnd(RunInstant At, int ProcessId, long SequenceNumber, int ExitCode);
