using Vpl.Application.Narration;
using Vpl.Core.Runs;

namespace Vpl.Application.Devices;

/// <summary>Says why a run did not get the run lock - ADR-67 point 4.</summary>
/// <remarks>
/// One place for both use cases that create a device, so the scenario run and the create command
/// cannot word the same refusal two ways. The surface's code for it is Runtime (1), the code a
/// port already in use has always ended with.
/// </remarks>
internal static class RunLockRefusal
{
    /// <summary>Says the refusal. Only for an answer that does not let the run go on.</summary>
    public static void Say(INarrator narrator, RunLockTaking taking)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(taking);

        if (taking.Answer == RunLockAnswer.CouldNotAsk)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.RunLockUnavailable));

            // Evidence after the sentence, never instead of it - the system's own words are the
            // half that says what is wrong with this machine.
            if (taking.Detail.Length > 0)
            {
                narrator.Say(NarratorLine.Verbatim(taking.Detail));
            }

            return;
        }

        narrator.Say(NarratorLine.Of(ApplicationMessageKeys.RunLockHeldByAnotherRun));
    }
}
