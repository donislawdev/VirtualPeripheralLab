using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;

namespace Vpl.Core.Tests;

/// <summary>What a run wrote down for the judge, by hand: which faults took effect, and what the medium read back as.</summary>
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

    /// <summary>The same with the medium read back.</summary>
    public static VerdictInput ReadBack(ReadPath path, long differingBytes) =>
        WithFaults(FaultNames.SilentCorruption) with { Medium = new MediumReading(path, differingBytes, 4096, 512) };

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
