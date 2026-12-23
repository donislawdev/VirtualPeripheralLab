namespace Vpl.Core.Observation;

/// <summary>What a run learned about the files on its device: who used them, and which of them are still there.</summary>
/// <param name="Monitor">
/// What the input-output monitor saw, or null when the run never started it - ADR-62, ADR-67. Null without a
/// device, and with a device the run stopped with before arming it: the monitor starts once the layout is in place.
/// </param>
/// <param name="Medium">
/// What the device still held once it was plugged in again, or null when no application ran on it - ADR-75.
/// </param>
/// <remarks>
/// The two are known at the same moment, once the device is gone, because the second is told by the first
/// whose files it is about.
/// </remarks>
public readonly record struct FilesOnDevice(MonitorEvidence? Monitor, MediumEvidence? Medium);
