using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Application.Devices;

/// <summary>The release on the way out, shared by both use cases that create a device.</summary>
internal static class DeviceRelease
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

        foreach (string residue in outcome.ResidueMessageKeys)
        {
            sentences.Add(narrator.Render(NarratorLine.Of(residue)));
        }

        if (release.FailureDetail.Length > 0)
        {
            sentences.Add(release.FailureDetail);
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
}
