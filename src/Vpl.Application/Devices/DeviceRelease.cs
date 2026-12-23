using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Devices;

/// <summary>The release on the way out, shared by both use cases that create a device.</summary>
public static class DeviceRelease
{
    /// <summary>Releases the device if the use case is leaving without having done so.</summary>
    /// <remarks>
    /// Called from `finally` in both use cases, so it runs on the way out of an exception as
    /// well as after an ordinary end. On the ordinary path the release has already happened and
    /// this only withdraws the last resort.
    ///
    /// 🔴 THROUGH TrySay, because this runs while an exception is on its way out, and an
    /// exception from saying so would replace the one that is leaving.
    /// </remarks>
    public static void ReleaseIfStillHeld(SingleRelease release, RunInterruption interruption, INarrator narrator)
    {
        if (!release.HasReleased)
        {
            _ = interruption.TryEnter(RunPhase.ReleasingDevice);

            foreach (string sentence in SentencesAbout(release, narrator))
            {
                narrator.TrySay(NarratorLine.Verbatim(sentence));
            }
        }

        LastResort.Forget();
    }

    /// <summary>Releases, if nobody has yet, and says what the release left behind.</summary>
    /// <remarks>
    /// Finished sentences rather than lines, because the last resort carries them across
    /// threads to whoever ends the process, and that carrier has no catalogue of its own.
    /// </remarks>
    public static IReadOnlyList<string> SentencesAbout(SingleRelease release, INarrator narrator)
    {
        ReleaseOutcome outcome = release.Release();
        var sentences = new List<string>();

        foreach (NarratorLine line in LinesAbout(outcome, release.FailureDetail))
        {
            sentences.Add(narrator.Render(line));
        }

        // A failed release already names itself in the residue, so only success needs a
        // sentence of its own - otherwise the person would read about a release and not
        // learn whether it happened.
        if (outcome.Succeeded)
        {
            sentences.Add(narrator.Render(NarratorLine.Of(ApplicationMessageKeys.DeviceReleasedAfterFailure)));
        }

        return sentences;
    }

    /// <summary>What a person has to know about a release, whichever way it went, in order.</summary>
    /// <remarks>
    /// First how the device was held and how it went, because it explains what a person may have seen.
    /// Then what stayed on the machine. The words of an exception come last: a release that threw
    /// names itself among the leftovers, and only the exception knows the rest.
    /// </remarks>
    public static IReadOnlyList<NarratorLine> LinesAbout(ReleaseOutcome outcome, string failureDetail)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(failureDetail);

        var lines = new List<NarratorLine>(HowItWent(outcome));

        lines.AddRange(outcome.ResidueMessageKeys.Select(residue => NarratorLine.Of(residue)));

        if (failureDetail.Length > 0)
        {
            lines.Add(NarratorLine.Verbatim(failureDetail));
        }

        return lines;
    }

    /// <summary>What was unusual about holding the device and letting it go. Empty after an ordinary run.</summary>
    public static IReadOnlyList<NarratorLine> HowItWent(ReleaseOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var lines = new List<NarratorLine>();

        if (outcome.ConnectionWasRebuilt)
        {
            lines.Add(NarratorLine.Of(RunMessageKeys.ConnectionRebuilt));
        }

        if (outcome.SurpriseRemoval is { } pulled)
        {
            lines.Add(LineAbout(pulled));
        }

        return lines;
    }

    /// <summary>That the device was pulled out, and because of which program when that is known.</summary>
    private static NarratorLine LineAbout(SurpriseRemoval pulled)
    {
        ArgumentNullException.ThrowIfNull(pulled);

        return pulled.HeldBy is { } program
            ? NarratorLine.Of(RunMessageKeys.SurpriseRemoval, program)
            : NarratorLine.Of(RunMessageKeys.SurpriseRemovalHolderUnknown);
    }
}
