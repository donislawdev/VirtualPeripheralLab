namespace Vpl.Core.Runs;

/// <summary>The clock every moment of a run is read from - runInstant in the glossary.</summary>
/// <remarks>
/// Defined by the core and implemented by an adapter, like every other way a run touches the
/// world. The core itself never calls it (architecture 5e): the use cases read it and hand the
/// instants down as data, so a test can drive a run with a clock that answers what it is told.
/// </remarks>
public interface IRunClock
{
    /// <summary>Reads the counter and the wall clock together, once, at the start of a run.</summary>
    RunClockAnchor Start();

    /// <summary>Reads the counter.</summary>
    RunInstant Now();
}
