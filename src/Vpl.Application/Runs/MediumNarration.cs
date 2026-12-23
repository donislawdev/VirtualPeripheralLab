using System.Globalization;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Observation;

namespace Vpl.Application.Runs;

/// <summary>Says what the device still held once it was, in effect, unplugged and plugged in again - ADR-75.</summary>
public static class MediumNarration
{
    /// <summary>How many files the log and the result card name. The report lists the rest.</summary>
    public const int FilesNamed = 5;

    /// <summary>Says it, or nothing at all when the device kept everything and there was nothing to look for.</summary>
    internal static void Say(INarrator narrator, MediumEvidence? medium)
    {
        if (medium is null || medium.Check == MediumCheck.NotNeeded)
        {
            return;
        }

        string reasons = ReasonsOf(medium);

        if (medium.Check == MediumCheck.NotMade)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MediumNotChecked, reasons));
            return;
        }

        if (medium.Files.Count > 0)
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.MediumFilesChanged, medium.Files.Count.ToString(CultureInfo.InvariantCulture)));

            foreach (MediumFile file in medium.Files.Take(FilesNamed))
            {
                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MediumFileLine, About(file)));
            }
        }
        else if (medium.Check == MediumCheck.Complete)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MediumWhole));
        }
        else if (WasPulledOut(medium))
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MediumNoneMissing));
        }

        if (medium.Check == MediumCheck.Incomplete)
        {
            narrator.Say(NarratorLine.Of(
                WasPulledOut(medium) ? ApplicationMessageKeys.MediumContentNotCompared : ApplicationMessageKeys.MediumPartlyChecked,
                reasons));
        }
    }

    /// <summary>Whether the scenario pulled the device out, so that only missing files could be looked for - ADR-76.</summary>
    public static bool WasPulledOut(MediumEvidence medium)
    {
        ArgumentNullException.ThrowIfNull(medium);

        return medium.CheckReasons.Contains(MediumCheckReason.PulledOut);
    }

    /// <summary>What became of one file, in a sentence of its own.</summary>
    public static NarratorLine About(MediumFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.State switch
        {
            MediumFileState.Missing => NarratorLine.Of(ApplicationMessageKeys.MediumFileMissing, file.Path),
            MediumFileState.OtherVersion => NarratorLine.Of(ApplicationMessageKeys.MediumFileOtherVersion, file.Path),
            MediumFileState.Damaged => NarratorLine.Of(
                ApplicationMessageKeys.MediumFileDamaged,
                file.Path,
                file.FirstLostByte.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)),
            _ => NarratorLine.Of(ApplicationMessageKeys.MediumFileCameBack, file.Path),
        };
    }

    /// <summary>Why the check is not whole, in the words of the report.</summary>
    public static string ReasonsOf(MediumEvidence medium)
    {
        ArgumentNullException.ThrowIfNull(medium);

        return string.Join(", ", medium.CheckReasons.Select(MediumWords.Of));
    }
}
