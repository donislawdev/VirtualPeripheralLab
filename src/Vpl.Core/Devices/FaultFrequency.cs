namespace Vpl.Core.Devices;

/// <summary>How often a fault strikes an operation it could touch at all.</summary>
/// <remarks>
/// 🔴 ONE IN N IS A PROBABILITY, NEVER EVERY NTH, AND THE DIFFERENCE IS THE WHOLE TYPE.
/// Each candidate operation is decided on its own, so a run hits roughly one in five and
/// never exactly every fifth. Regular failure is the one thing a dying device does not
/// produce: an application can survive a fixed stride by accident, or fall over on it by
/// accident, and either way the run has measured the stride rather than the application.
/// ADR-55 records that the catalogue could be read both ways and why this reading won.
///
/// ⚠️ ONE IS NOT A VALUE THIS CAN HOLD FROM A SCENARIO. A fault striking every operation
/// is what a step without the modifier already means, so accepting `oneIn: 1` would give
/// one meaning two spellings - the same fault FaultTrigger refuses for `start: true`
/// against `bytesWritten: 0`. The reader turns it away; <see cref="Always"/> exists for
/// the steps that never asked, and is the value the schedule carries for them.
/// </remarks>
public readonly record struct FaultFrequency(int OneIn)
{
    /// <summary>What a step carries when it asked for no frequency at all.</summary>
    public static FaultFrequency Always => new(1);

    /// <summary>
    /// Whether every candidate operation is struck, which is the default behaviour.
    /// </summary>
    /// <remarks>
    /// Asked on the hot path before anything is computed, so a device with no modifier
    /// pays one comparison rather than a hash. Reads as "at most one" rather than
    /// "equals one" so that a value nothing in the product can produce - zero, from a
    /// default constructed struct - means the same as the default rather than dividing
    /// by it.
    /// </remarks>
    public bool IsAlways => OneIn <= 1;
}
