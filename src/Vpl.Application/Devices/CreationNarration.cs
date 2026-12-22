using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Devices;

/// <summary>What creating a device left behind, or what the system said when it failed.</summary>
/// <remarks>
/// One copy for the two use cases that create a device - the loop stood written out in both.
/// </remarks>
internal static class CreationNarration
{
    /// <summary>Refuses a device that cannot be created, naming every missing property at once.</summary>
    /// <remarks>Asked before anything is started. At once rather than one per run.</remarks>
    /// <returns>Whether anything was missing.</returns>
    public static bool PropertiesMissing(DeviceProperties device, INarrator narrator)
    {
        if (device.MissingForCreation.Count == 0)
        {
            return false;
        }

        narrator.Say(NarratorLine.Of(
            DeviceRefusalKeys.PropertiesMissingForCreation,
            string.Join(", ", device.MissingForCreation)));
        return true;
    }

    /// <summary>Says what creating left behind or could not do.</summary>
    /// <remarks>
    /// On a success the removal status follows the notes, because the note about a letter that
    /// would not come off a none device is the one note a number explains (W18). On a failure
    /// <see cref="EvidenceOfAFailedCreation"/> says it with the rest.
    /// </remarks>
    public static void Leftovers(CreateOutcome created, IDeviceReadings readings, INarrator narrator)
    {
        foreach (string leftover in created.LeftoverMessageKeys)
        {
            narrator.Say(NarratorLine.Of(leftover));
        }

        if (created.Succeeded)
        {
            DriveLetterRemovalStatus(readings, narrator);
        }
    }

    /// <summary>Says what the system itself said about a creation that failed.</summary>
    /// <remarks>
    /// 🔴 EVIDENCE AFTER THE SENTENCE, NEVER INSTEAD OF IT. A failure that says only "it
    /// did not work" cannot be acted on by the person it happened to, and the system's
    /// own words are measured to be misleading on their own - so both are said, in
    /// that order.
    ///
    /// The drive letter status is a number from the storage provider's documented table.
    /// It is here because of a measurement: a run reported "the storage layer did not
    /// say why" for a status the storage layer HAD given, and the sentence was really
    /// about our own switch not naming it. A number that can be looked up beats a
    /// sentence that quietly blames the wrong party.
    /// </remarks>
    public static void EvidenceOfAFailedCreation(IDeviceReadings readings, INarrator narrator)
    {
        if (!string.IsNullOrWhiteSpace(readings.CreationTranscript))
        {
            narrator.Say(NarratorLine.Verbatim(readings.CreationTranscript));
        }

        if (readings.LastDriveLetterStatus is { } status)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DriveLetterStatusWas, status));
        }

        DriveLetterRemovalStatus(readings, narrator);

        // The whole exception, stack included, as the entry point printed it before the
        // executor learned to catch it (W12). Only the stack says which call threw, and a
        // failure nobody expected is the one where that matters most.
        if (readings.CreationFailure is { } failure)
        {
            narrator.Say(NarratorLine.Verbatim(failure.ToString()));
        }
    }

    /// <summary>The status of taking a drive letter away, when it was not a success.</summary>
    /// <remarks>
    /// Zero is a letter that came off as asked, and saying it would be noise beside a run
    /// that did what it said.
    /// </remarks>
    private static void DriveLetterRemovalStatus(IDeviceReadings readings, INarrator narrator)
    {
        if (readings.LastDriveLetterRemovalStatus is { } removal and not 0)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DriveLetterRemovalStatusWas, removal));
        }
    }
}
