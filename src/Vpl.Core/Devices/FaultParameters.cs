namespace Vpl.Core.Devices;

/// <summary>What a scenario asked a fault to be, beyond naming it.</summary>
/// <remarks>
/// 🔴 THE CONTENTS OF THE `with` BLOCK, AND IT IS NOT THE SAME THING AS A MODIFIER.
/// The glossary already separates them and the format keeps them in different keys: a
/// modifier - frequency, progression, scope - is a property applicable to many faults
/// at once and never belongs to one. A parameter is part of the fault's own meaning,
/// so it exists per fault and cannot be described without saying which fault.
///
/// WHY A TYPE FOR ONE FIELD. Three of the four faults this version injects take no
/// parameter at all, so an int on the step would be a field named after the only fault
/// that uses it. The catalogue already names the parameters the next faults need -
/// freeBytes for no-space, holdBytes or holdMs for unflushed-write-cache, factor for
/// slow-motion - and every one of them would add another such field. This is where
/// they go.
///
/// 🔴 ABSENT IS NOT ZERO, AND THE TYPE CANNOT SAY SO ON ITS OWN. A fault that takes no
/// parameter carries None, whose delay is zero, and zero is also a delay a scenario is
/// not allowed to ask for. Those are different states and the difference is kept where
/// it can be acted on: reading refuses "latency without delayMs" before this type is
/// ever built, so a Latency step reaching the executor always carries a delay inside
/// the measured range. Making that an invariant of this struct instead would put a
/// throw on a path whose whole job is to answer with a refusal a person can read.
/// </remarks>
public readonly record struct FaultParameters(int DelayMs)
{
    /// <summary>What a fault that takes no parameters carries.</summary>
    public static FaultParameters None => new(0);
}
