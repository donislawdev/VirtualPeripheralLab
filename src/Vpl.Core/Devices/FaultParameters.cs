namespace Vpl.Core.Devices;

/// <summary>What a scenario asked a fault to be, beyond naming it.</summary>
/// <remarks>
/// 🔴 THE CONTENTS OF THE `with` BLOCK, AND IT IS NOT THE SAME THING AS A MODIFIER.
/// The glossary already separates them and the format keeps them in different keys: a
/// modifier - frequency, progression, scope - is a property applicable to many faults
/// at once and never belongs to one. A parameter is part of the fault's own meaning,
/// so it exists per fault and cannot be described without saying which fault.
///
/// ONE FIELD PER PARAMETER THIS VERSION READS, and each belongs to exactly one fault:
/// DelayMs to latency, FreeBytes to no-space. The catalogue already names the next ones -
/// holdBytes or holdMs for unflushed-write-cache, factor for slow-motion - and they go
/// here too rather than onto the step.
///
/// 🔴 ABSENT IS NOT ZERO FOR latency, AND THE TYPE CANNOT SAY SO ON ITS OWN. A fault that
/// takes no parameter carries None, whose delay is zero, and zero is also a delay a
/// scenario is not allowed to ask for. Those are different states and the difference is
/// kept where it can be acted on: reading refuses "latency without delayMs" before this
/// type is ever built, so a Latency step reaching the executor always carries a delay
/// inside the measured range. Making that an invariant of this struct instead would put a
/// throw on a path whose whole job is to answer with a refusal a person can read.
///
/// ⚠️ FOR no-space ABSENT IS ZERO, AND THAT IS A DECISION RATHER THAN A DEFAULT THAT
/// LEAKED - ADR-65 point 6. "No space" with nothing left free is the fault's own name,
/// not an arbitrary magnitude the tool chose for somebody else's experiment.
/// </remarks>
/// <param name="DelayMs">How long latency holds each data operation back, in milliseconds.</param>
/// <param name="FreeBytes">How many bytes no-space leaves free on the volume.</param>
public readonly record struct FaultParameters(int DelayMs, long FreeBytes = 0)
{
    /// <summary>What a fault that takes no parameters carries.</summary>
    public static FaultParameters None => new(0, 0);

    /// <summary>The parameters of a latency step.</summary>
    public static FaultParameters ForLatency(int delayMs) => new(delayMs, 0);

    /// <summary>The parameters of a no-space step.</summary>
    public static FaultParameters ForNoSpace(long freeBytes) => new(0, freeBytes);
}
