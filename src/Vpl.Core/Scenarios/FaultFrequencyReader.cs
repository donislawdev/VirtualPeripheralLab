using System.Globalization;
using Vpl.Core.Devices;

namespace Vpl.Core.Scenarios;

/// <summary>Reads the `modifiers` block into how often the fault is to strike.</summary>
/// <remarks>
/// 🔴 A CLOSED SET, THE SAME WAY `with` IS ONE - ADR-45, and for the same measured
/// reason. The catalogue gives this block three modifiers. This version applies ONE.
/// Reading `frequency` and passing over `progression` beside it would run a scenario
/// asking for errors that GROW as if it had asked for errors that do not, under the
/// name its author wrote. That is a different experiment, and the report would look
/// perfectly healthy.
///
/// ⚠️ SO AN UNKNOWN MODIFIER REFUSES THE STEP RATHER THAN BEING IGNORED, which is the
/// second recorded exception to the format's "unknown fields are tolerated" rule.
/// Section 3b tolerates unknown fields so a newer file can be read by an older tool.
/// It cannot tolerate them where ignoring one changes what the run DID.
///
/// A step with no modifiers block is not an absence to complain about: it asks for
/// the fault on every operation, which is what Always means.
/// </remarks>
internal static class FaultFrequencyReader
{
    /// <summary>The only modifier this version applies.</summary>
    private const string FrequencyModifier = "frequency";

    /// <summary>The only shape of frequency this version reads.</summary>
    private const string OneInModifierValue = "oneIn";

    /// <summary>Why the block is refused, or null and how often the fault is to strike.</summary>
    public static string? RefusalOf(FaultKind fault, DocumentNode? modifiers, out FaultFrequency read)
    {
        read = FaultFrequency.Always;

        if (modifiers is null)
        {
            return null;
        }

        // progression and scope land here, and so does a typo. One key for all of
        // them, because the message is the same sentence: this version does not apply
        // it, so it will not pretend to.
        if (ClosedBlock.RefusalOf(
            modifiers,
            FrequencyModifier,
            TimelineRefusalKeys.ModifiersAreNotAMapping,
            TimelineRefusalKeys.ModifierNotSupported,
            out DocumentNode? frequency) is { } refusal)
        {
            return refusal;
        }

        if (frequency is null)
        {
            // An empty `modifiers:` block. Refused rather than read as "no modifiers",
            // because somebody wrote the key meaning to put something under it, and a run
            // that silently treats it as absent answers a question they did not ask.
            return TimelineRefusalKeys.ModifierNotSupported;
        }

        // 🔴 ASKED BEFORE THE VALUE IS EVEN LOOKED AT, because the objection is to the
        // pairing rather than to the number. write-protect is a STATE the medium is in,
        // not something done per operation, so there is nothing for one-in-five to count
        // - and a well formed value would make the refusal look like a complaint about
        // the number.
        if (!FaultBehaviour.AcceptsFrequency(fault))
        {
            return TimelineRefusalKeys.FrequencyNotApplicable;
        }

        return RefusalOfOneIn(frequency, out read);
    }

    private static string? RefusalOfOneIn(DocumentNode frequency, out FaultFrequency read)
    {
        read = FaultFrequency.Always;

        // always and a bare probability are the other two shapes the catalogue names.
        // Neither is read here, and neither is quietly skipped.
        if (ClosedBlock.RefusalOf(
            frequency,
            OneInModifierValue,
            TimelineRefusalKeys.FrequencyIsNotAMapping,
            TimelineRefusalKeys.FrequencyNotSupported,
            out DocumentNode? oneInNode) is { } refusal)
        {
            return refusal;
        }

        if (oneInNode is null)
        {
            return TimelineRefusalKeys.FrequencyNotSupported;
        }

        // Parsed wider than the field it lands in, the same way the delay and the
        // threshold are, so that a number too large is complained about as a SIZE rather
        // than as a non number.
        if (!long.TryParse((oneInNode as DocumentScalar)?.Value, CultureInfo.InvariantCulture, out long oneIn))
        {
            return TimelineRefusalKeys.OneInIsNotAWholeNumber;
        }

        if (!FaultLimits.IsFrequencyOneInAllowed(oneIn))
        {
            return TimelineRefusalKeys.OneInOutOfRange;
        }

        // The cast is safe because the range check above is narrower than the field.
        read = new FaultFrequency((int)oneIn);
        return null;
    }
}
