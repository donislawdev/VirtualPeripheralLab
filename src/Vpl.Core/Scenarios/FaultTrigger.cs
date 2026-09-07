namespace Vpl.Core.Scenarios;

/// <summary>When a timeline step becomes active.</summary>
/// <remarks>
/// 🔴 START IS A THRESHOLD OF ZERO RATHER THAN A SEPARATE CASE, and that is the whole
/// reason this type exists instead of a bool on the step. The executor compares a byte
/// counter against the next threshold once per write (architecture 15b), and a second
/// shape would mean a second branch on that path for a case that is already expressible.
/// A device that has accepted zero bytes has already reached zero, so a step written as
/// `start: true` fires before the first write without anything special happening.
///
/// ⚠️ THIS IS WHY A THRESHOLD OF ZERO IS REFUSED WHEN SPELLED OUT. `bytesWritten: 0`
/// and `start: true` would otherwise be two spellings of one thing, and the report would
/// have to pick one of them to say back. Reading refuses the numeric zero, so the value
/// zero inside this type always came from `start` and nothing else.
///
/// 🔴 WHAT THIS TYPE DELIBERATELY CANNOT EXPRESS: every trigger from section 7a of the
/// format that is not a count of bytes written. `fileCreated`, `handleOpened`,
/// `processExited` and `afterMs` ask about things the device executor cannot see at all -
/// names, handles, processes and a clock. Widening this into "some condition" would
/// produce a type that promises them, and inviolable rule 16 makes an unbacked promise
/// worse than its absence. They stay refused by name, with their own reason, until
/// something exists that can observe them.
/// </remarks>
public readonly record struct FaultTrigger
{
    private FaultTrigger(long thresholdBytes) => ThresholdBytes = thresholdBytes;

    /// <summary>How many bytes the medium must have accepted before the step fires.</summary>
    /// <remarks>
    /// 🔴 BYTES ACCEPTED BY THE MEDIUM, NEVER BYTES THE APPLICATION WROTE, and the two
    /// differ by a measured amount. ADR-47 settled which one this is: on exFAT the medium
    /// takes 17408 bytes more than the application asked for, per file, regardless of how
    /// large the file is. A 4 KiB file therefore costs 5.25 times its own size and a 4 MiB
    /// file 1.004 times. The scenario format says so in section 7a rather than leaving a
    /// reader to discover it.
    /// </remarks>
    public long ThresholdBytes { get; }

    /// <summary>The step fires as soon as the device exists.</summary>
    public static FaultTrigger AtStart => new(0);

    /// <summary>The step fires once the medium has accepted this many bytes.</summary>
    public static FaultTrigger AfterBytesWritten(long thresholdBytes) => new(thresholdBytes);

    /// <summary>Whether this step fires before the application writes anything.</summary>
    public bool IsAtStart => ThresholdBytes == 0;
}
