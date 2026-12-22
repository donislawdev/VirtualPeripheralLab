using System.Globalization;
using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>Reads the `with` block against the fault it is supposed to describe.</summary>
/// <remarks>
/// 🔴 A CLOSED VOCABULARY PER FAULT, WHICH NARROWS SECTION 3b OF THE FORMAT, and the
/// tension is named here rather than left for somebody to discover. That section
/// promises unknown FIELDS are ignored, so that a file written for a later version
/// still runs. Its own exception already says an unknown fault or rule NAME is not
/// ignored, because those are closed value vocabularies. A fault's parameters are
/// the same kind of thing one level down: every key inside `with` is part of what
/// the fault does, so ignoring one does not degrade the experiment, it replaces it.
///
/// The concrete case is in the catalogue today. latency takes delayMs AND
/// operations. This version reads the first. A file saying both, honoured halfway,
/// would delay every operation instead of the ten it asked for, report success, and
/// carry the name of the experiment it did not run. That is the same argument the
/// modifiers block rests on, and inviolable rule 1 decides it the same way.
///
/// ⚠️ SAFE TO DO NOW AND NOT LATER. Narrowing a contract is only free before it
/// ships, and D16 keeps this format changeable until the first scenario arrives from
/// outside. Widening later - accepting a key this version ignores - stays available.
/// </remarks>
internal static class FaultParametersReader
{
    /// <summary>The parameter latency takes: how long each data operation waits.</summary>
    private const string DelayMsParameter = "delayMs";

    /// <summary>The parameter no-space takes: how much of the volume stays free.</summary>
    private const string FreeBytesParameter = "freeBytes";

    /// <summary>Why the block is refused, or null and what it says.</summary>
    public static string? RefusalOf(FaultKind kind, DocumentNode? parameters, long? deviceSizeBytes, out FaultParameters read)
    {
        switch (kind)
        {
            case FaultKind.NoSpace:
                return RefusalOfFreeBytes(parameters, deviceSizeBytes, out read);

            case FaultKind.Latency:
                return RefusalOfDelay(parameters, out read);

            default:
                // Every other fault this version injects is described completely by its
                // name: write-error has had no parameters since ADR-12, and
                // silent-corruption's range is chosen by ADR-29 rather than by the file.
                read = FaultParameters.None;
                return parameters is null ? null : TimelineRefusalKeys.ParametersNotSupported;
        }
    }

    /// <summary>Reads the `with` block of a latency step.</summary>
    private static string? RefusalOfDelay(DocumentNode? parameters, out FaultParameters read)
    {
        read = FaultParameters.None;

        if (parameters is null)
        {
            return TimelineRefusalKeys.LatencyNeedsDelay;
        }

        if (ClosedBlock.RefusalOf(
            parameters,
            DelayMsParameter,
            TimelineRefusalKeys.ParametersAreNotAMapping,
            TimelineRefusalKeys.ParameterNotSupported,
            out DocumentNode? delay) is { } refusal)
        {
            return refusal;
        }

        if (delay is null)
        {
            return TimelineRefusalKeys.LatencyNeedsDelay;
        }

        // A block rather than a scalar lands here too, and the message is right for it:
        // whatever it is, it is not a whole number of milliseconds.
        //
        // 🔴 PARSED WIDER THAN THE FIELD IT ENDS UP IN, so that a number too large to fit
        // is complained about as a SIZE rather than as a non number. Parsing straight
        // into the narrower width made "delayMs: 99999999999" come back as "not a whole
        // number of milliseconds", which is a sentence somebody would read twice while
        // looking at a perfectly good integer. Both values are refused either way - this
        // only decides which sentence a person is sent away with.
        if (!long.TryParse((delay as DocumentScalar)?.Value, CultureInfo.InvariantCulture, out long delayMs))
        {
            return TimelineRefusalKeys.DelayIsNotAWholeNumber;
        }

        if (!FaultLimits.IsLatencyDelayAllowed(delayMs))
        {
            return TimelineRefusalKeys.DelayOutOfRange;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = FaultParameters.ForLatency((int)delayMs);
        return null;
    }

    /// <summary>Reads the `with` block of a no-space step.</summary>
    /// <remarks>
    /// 🔴 THE ONE PARAMETER WITH A DEFAULT, AND THE DEFAULT IS THE FAULT'S OWN NAME - ADR-65
    /// point 6. latency refuses a missing delay because every value the tool could pick would
    /// decide the size of somebody else's experiment. "No space" with nothing left free is not
    /// a magnitude the tool picked - it is what the scenario already said by naming the fault.
    ///
    /// The block is otherwise as closed as latency's: a key other than freeBytes refuses the
    /// step rather than being skipped (format 3b, second exception).
    ///
    /// ⚠️ THE UPPER BOUND IS THE DEVICE'S REAL SIZE, NOT ITS DECLARED ONE. A volume cannot have
    /// more free space than the medium behind it, so a larger number would arm a fault that
    /// can only ever find the volume already "full enough" - a step that asks for nothing.
    /// When the size is unknown the device cannot be created anyway, and that is refused on
    /// its own, and only the sign is judged here then.
    /// </remarks>
    private static string? RefusalOfFreeBytes(DocumentNode? parameters, long? deviceSizeBytes, out FaultParameters read)
    {
        read = FaultParameters.ForNoSpace(0);

        if (parameters is null)
        {
            return null;
        }

        if (ClosedBlock.RefusalOf(
            parameters,
            FreeBytesParameter,
            TimelineRefusalKeys.ParametersAreNotAMapping,
            TimelineRefusalKeys.ParameterNotSupported,
            out DocumentNode? free) is { } refusal)
        {
            return refusal;
        }

        // `with: {}` says no more than leaving the block out, and the default answers both.
        if (free is null)
        {
            return null;
        }

        // 🔴 PARSED WIDER THAN THE FIELD IT LANDS IN, for the reason delayMs gives above: a
        // number too large to fit is complained about as a SIZE rather than as a non number.
        if (!Int128.TryParse(
            (free as DocumentScalar)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out Int128 freeBytes))
        {
            return TimelineRefusalKeys.FreeBytesIsNotAWholeNumber;
        }

        if (freeBytes < 0 || freeBytes > (deviceSizeBytes ?? long.MaxValue))
        {
            return TimelineRefusalKeys.FreeBytesOutOfRange;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = FaultParameters.ForNoSpace((long)freeBytes);
        return null;
    }
}
