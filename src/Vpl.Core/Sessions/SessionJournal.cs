using Vpl.Core.Devices;

namespace Vpl.Core.Sessions;

/// <summary>One fault that took effect, as a step a scenario can hold.</summary>
/// <param name="Fault">The fault.</param>
/// <param name="ThresholdBytes">The byte count that switches it on in a run, zero for the start of one.</param>
public sealed record SessionStep(FaultByHand Fault, long ThresholdBytes);

/// <summary>The faults of a manual session that a scenario can hold - ADR-78 point 9.</summary>
/// <remarks>
/// 🔴 FROM ONE REPAIR TO THE NEXT. A scenario has no way to say "healthy again", so it holds the faults of one stretch
/// between two repairs, and that is the last one in which any took effect. A repair does not empty it: a person
/// switches a fault on, sees what their program does, repairs the device and saves then.
///
/// 🔴 COUNTED THE WAY A RUN COUNTS. A run starts its count when the device is made, formatting included, and lets
/// the application in after that. A session goes on for as long as a person likes, so what they wrote before the
/// device was last healthy is taken out, and what making the device wrote is put back. The scenario then switches
/// a fault on after the same amount of the application's own writing.
///
/// Not thread safe. The one thread that carries the session out writes and reads it.
/// </remarks>
public sealed class SessionJournal
{
    private readonly List<SessionStep> _steps = [];

    private readonly long _bytesWhenReady;

    private long _healthyAt;

    private bool _isRepaired;

    /// <summary>Starts the journal of a device that has just become usable.</summary>
    /// <param name="bytesWhenReady">How much was written to the device by the time a person could use it.</param>
    public SessionJournal(long bytesWhenReady)
    {
        _bytesWhenReady = bytesWhenReady;
        _healthyAt = bytesWhenReady;
    }

    /// <summary>The faults of the last stretch between two repairs that had any, in order.</summary>
    public IReadOnlyList<SessionStep> Steps => _steps;

    /// <summary>
    /// How many faults took effect before that. They are not in <see cref="Steps"/>, and whoever saves is told.
    /// </summary>
    public int LeftOut { get; private set; }

    /// <summary>Whether the device was repaired after the last of these faults, which the scenario will not do.</summary>
    public bool EndsWithARepair => _isRepaired && _steps.Count > 0;

    private bool TheNextBeginsAnew =>
        _isRepaired || _steps.Count == 0 || FaultBehaviour.EndsTheSchedule(_steps[^1].Fault.Kind);

    /// <summary>The number the step of the next fault will have, which its draws depend on.</summary>
    /// <param name="atBytes">How much will have been written when it takes effect.</param>
    public int NumberOfTheNext(long atBytes)
    {
        // After a repair, and after a protected or a full medium, the next fault begins a scenario of its own.
        if (TheNextBeginsAnew)
        {
            return 1;
        }

        return ThresholdAt(atBytes) <= _steps[^1].ThresholdBytes ? _steps.Count : _steps.Count + 1;
    }

    /// <summary>Notes that another fault was asked for and accepted, before it takes effect.</summary>
    /// <remarks>
    /// Nothing may follow a protected or a full medium in a scenario, and in a session their effect is undone
    /// first, at this moment and not at the one the new fault waits for. From here on the device is healthy.
    /// </remarks>
    /// <param name="bytesNow">How much has been written to the device.</param>
    public void AnotherWasAskedFor(long bytesNow)
    {
        if (!_isRepaired && _steps.Count > 0 && TheNextBeginsAnew)
        {
            MadeHealthy(bytesNow);
        }
    }

    /// <summary>Notes a fault that took effect.</summary>
    /// <param name="fault">The fault.</param>
    /// <param name="atBytes">How much had been written, or was to be written, when it did.</param>
    public void TookEffect(FaultByHand fault, long atBytes)
    {
        ArgumentNullException.ThrowIfNull(fault);

        if (_isRepaired)
        {
            LeftOut += _steps.Count;
            _steps.Clear();
            _isRepaired = false;
        }

        long threshold = ThresholdAt(atBytes);

        // Two faults with nothing written between them: the first was never the state of the device for any
        // write, and a scenario refuses two steps at one threshold.
        if (_steps.Count > 0 && threshold <= _steps[^1].ThresholdBytes)
        {
            _steps.RemoveAt(_steps.Count - 1);
        }

        _steps.Add(new SessionStep(fault, threshold));
    }

    /// <summary>Notes that the device is healthy again, so the next fault begins a new scenario.</summary>
    /// <param name="atBytes">How much had been written by then.</param>
    public void MadeHealthy(long atBytes)
    {
        _isRepaired = true;
        _healthyAt = atBytes;
    }

    private long ThresholdAt(long bytes) => bytes <= _healthyAt ? 0 : _bytesWhenReady + (bytes - _healthyAt);
}
