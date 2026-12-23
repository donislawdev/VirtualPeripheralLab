using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;

namespace Vpl.Core.Tests;

/// <summary>What a run wrote down for the judge, by hand: which faults took effect, and what the device still held.</summary>
/// <remarks>
/// ⚠️ A RECORDING, NOT A SIMULATION. Nothing here pretends to be a device. These are the values a run
/// records, in the shape it records them, and the tests are about what to conclude from them.
/// </remarks>
internal static class RecordedRun
{
    /// <summary>A run that asked for nothing at all.</summary>
    public static VerdictInput NothingAsked() => WithFaults();

    /// <summary>A run whose every named fault took effect, one step after another.</summary>
    public static VerdictInput WithFaults(params string[] faults) => new()
    {
        Steps = [.. faults.Select((fault, index) => Step(index + 1, fault, FaultStepFinding.TookEffect))],
        Launch = LaunchStep.Ran(0),
    };

    /// <summary>
    /// An application that wrote a file, ended well and was watched all along, on a device checked after it
    /// was plugged in again, with these files not as they were.
    /// </summary>
    public static VerdictInput WithMedium(params MediumFile[] files) => WithFaults() with
    {
        Medium = new MediumEvidence(MediumCheck.Complete, [], files.Length * 512L, files),
        Monitor = new MonitorEvidence(
            MonitorCoverage.Complete, [], 0, 0, new RunInstant(1), new RunInstant(2_000), [], [], 0,
            new OutsideDeviceActivity(0, 0, 0))
        {
            ApplicationFiles = [new ApplicationFile("a.bin", FileWriter.Ended, WasTold: false)],
        },
    };

    /// <summary>A file the application wrote, was told nothing about, and that did not survive.</summary>
    public static MediumFile LostFile(string path = "a.bin", MediumFileState state = MediumFileState.Missing) =>
        new(path, state, state == MediumFileState.Damaged ? 0 : null, WrittenByApplication: true, ApplicationWasTold: false)
        {
            Writer = FileWriter.Ended,
        };

    /// <summary>One step in force from its number times a hundred.</summary>
    public static FaultStepEvidence Step(
        int number, string fault, FaultStepFinding finding, long unflushedBytes = 0, long flushRequests = 0) =>
        new(number,
            fault,
            FaultNames.TryResolve(fault, out FaultKind kind) ? kind : FaultKind.None,
            ThresholdBytes: 0,
            FiredAtBytes: 0,
            default(FaultCounters) with { UnflushedBytes = unflushedBytes, FlushRequests = flushRequests },
            finding)
        {
            FiredAt = new RunInstant(number * 100L),
        };
}
