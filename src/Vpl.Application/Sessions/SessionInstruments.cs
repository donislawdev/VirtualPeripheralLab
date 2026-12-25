using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>What a manual session needs from the machine beside the device.</summary>
/// <param name="MachineLock">Keeps a second device of this program off this machine.</param>
/// <param name="Time">Counts the seconds a fault waits.</param>
/// <param name="Store">Writes the scenario a session is saved as.</param>
/// <param name="Watcher">Tells which programs use the device and what goes wrong for them.</param>
public sealed record SessionInstruments(IRunLock MachineLock, TimeProvider Time, ISessionStore Store, IDeviceWatcher Watcher);
