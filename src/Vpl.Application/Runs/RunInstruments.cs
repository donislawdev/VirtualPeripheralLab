using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Application.Runs;

/// <summary>What a run reads the machine with and holds it by, whichever surface started the run.</summary>
/// <remarks>
/// Together because they always come together: the two surfaces hand in the same three, and a test
/// replaces them to run a scenario without a device.
/// </remarks>
/// <param name="Clock">The one clock of the run, which the monitor's events are stamped by too (ADR-67).</param>
/// <param name="MachineLock">Keeps a second run off this machine while this one has a device.</param>
/// <param name="Monitor">Watches which files the application writes, and what became of them (ADR-62).</param>
public sealed record RunInstruments(IRunClock Clock, IRunLock MachineLock, IIoMonitor Monitor);
