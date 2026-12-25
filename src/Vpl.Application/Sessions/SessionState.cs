using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>How the device of a manual session is, for whoever shows it.</summary>
/// <param name="Acting">The fault that acts now, with its settings.</param>
/// <param name="Waiting">The fault that waits for its moment.</param>
/// <param name="IsPulledOut">Whether the device is away. Making it healthy plugs it back in.</param>
/// <param name="DriveLetter">Its drive letter, or null when it has none or is away.</param>
/// <param name="BytesWritten">How much was written to it since it was made ready.</param>
/// <param name="BytesRead">How much was read from it since then.</param>
/// <param name="Counters">What the faults did since it was made ready.</param>
/// <param name="FaultsToSave">How many faults a saved scenario would hold now.</param>
/// <param name="FaultsLeftOut">How many came before an earlier repair, so that it would not hold them.</param>
/// <param name="RequestsDone">How many requests were carried out or refused so far.</param>
/// <param name="HasUnsavedFaults">Whether a scenario saved now would hold faults that no saved one holds.</param>
/// <param name="Trouble">Why the last request was not carried out, or nothing when it was.</param>
/// <param name="Use">Which programs used the device, and what went wrong for them.</param>
/// <param name="News">The last thing that went wrong for a program since a fault was switched on or taken back, or nothing.</param>
/// <param name="LostFiles">The files that were not on the device any more when it was plugged in again.</param>
public sealed record SessionState(
    FaultByHand? Acting,
    SessionWait? Waiting,
    bool IsPulledOut,
    char? DriveLetter,
    long BytesWritten,
    long BytesRead,
    FaultCounters Counters,
    int FaultsToSave,
    int FaultsLeftOut,
    int RequestsDone,
    bool HasUnsavedFaults,
    IReadOnlyList<NarratorLine> Trouble,
    DeviceUseReading Use,
    NarratorLine? News,
    IReadOnlyList<string> LostFiles);

/// <summary>A fault that waits, and what is left of its wait. One of the two numbers is there, never both.</summary>
/// <param name="Fault">The fault.</param>
/// <param name="BytesLeft">How much is still to be written to the device.</param>
/// <param name="SecondsLeft">How many seconds are left, rounded up.</param>
public sealed record SessionWait(FaultByHand Fault, long? BytesLeft, int? SecondsLeft);
