using System.Globalization;
using Vpl.Core.Observation;

namespace Vpl.Core.Verdicts;

/// <summary>Judges data-integrity: whether what the application wrote is still on the device once it is plugged in again.</summary>
/// <remarks>
/// 🔴 THE ONLY RULE NO FAULT HAS TO FEED, so it finds damage nobody went looking for. It is also a hard one,
/// so every doubt goes the application's way (ADR-75): it is broken only when a file the application wrote was
/// lost, nothing told the application, it ended by itself with code 0, whoever wrote the file had ended, and
/// the monitor saw everything.
///
/// Nothing lost is an answer of its own. It holds whether or not the monitor saw the whole run, because a file
/// that is there is there whoever wrote it.
/// </remarks>
internal static class DataIntegrityRule
{
    /// <summary>How many file names a verdict carries. The report's own list has the rest.</summary>
    private const int NamesShown = 3;

    public static Verdict Judge(VerdictRule rule, VerdictInput input)
    {
        if (!input.Launch.Performed || input.Medium is not { } medium)
        {
            return Said(rule, VerdictStatus.Blocked, VerdictReasons.MediumNotChecked);
        }

        bool sawEverything = input.Monitor is { Coverage: MonitorCoverage.Complete };

        MediumFile[] lost = medium.Files.Where(file => file.LostContent && file.WrittenByApplication != false).ToArray();

        if (lost.Length == 0)
        {
            if (sawEverything && input.Monitor!.ApplicationFiles.Count == 0)
            {
                return Said(rule, VerdictStatus.NotApplicable, VerdictReasons.ApplicationWroteNothing);
            }

            return medium.Check is MediumCheck.NotNeeded or MediumCheck.Complete
                ? Said(rule, VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten)
                : Said(rule, VerdictStatus.Blocked, VerdictReasons.MediumNotChecked);
        }

        if (!sawEverything)
        {
            return Said(rule, VerdictStatus.Blocked, VerdictReasons.MonitorMissedEvents);
        }

        // A failure of its own is what such an application reported, so nobody was told the work was safe.
        if (input.Launch.EndedByInterruption || input.Launch.ApplicationExitCode != 0)
        {
            return Said(rule, VerdictStatus.NotApplicable, VerdictReasons.ApplicationDidNotFinish);
        }

        return JudgeWhatWasLost(rule, lost);
    }

    /// <summary>An application that ended well lost files. What it knew about them decides.</summary>
    private static Verdict JudgeWhatWasLost(VerdictRule rule, MediumFile[] lost)
    {
        MediumFile[] untold = lost.Where(file => file.ApplicationWasTold != true).ToArray();

        if (untold.Length == 0)
        {
            return Said(rule, VerdictStatus.NotApplicable, VerdictReasons.ApplicationWasTold) with
            {
                Evidence = [Fact("filesLost", lost.Length), NamesOf(lost)],
            };
        }

        MediumFile[] broken = untold.Where(file => file.Writer == FileWriter.Ended).ToArray();

        if (broken.Length == 0)
        {
            return Said(
                rule,
                VerdictStatus.Blocked,
                untold.Any(file => file.Writer == FileWriter.StillRunning)
                    ? VerdictReasons.ApplicationStillRunning
                    : VerdictReasons.WriterUnknown);
        }

        return Said(rule, VerdictStatus.Failed, VerdictReasons.MediumDiffersFromWhatWasWritten) with
        {
            // In the order the sentence reads them.
            Evidence =
            [
                Fact("filesMissing", Count(broken, MediumFileState.Missing)),
                Fact("filesInOtherVersion", Count(broken, MediumFileState.OtherVersion)),
                Fact("filesDamaged", Count(broken, MediumFileState.Damaged)),
                NamesOf(broken),
            ],
        };
    }

    private static int Count(MediumFile[] files, MediumFileState state) => files.Count(file => file.State == state);

    private static VerdictEvidence NamesOf(MediumFile[] files) =>
        new("lostFiles", string.Join(", ", files.Take(NamesShown).Select(file => file.Path)));

    private static Verdict Said(VerdictRule rule, VerdictStatus status, string reason) =>
        new() { RuleName = rule.Name, Status = status, ReasonKey = reason };

    private static VerdictEvidence Fact(string name, long value) =>
        new(name, value.ToString(CultureInfo.InvariantCulture));
}
