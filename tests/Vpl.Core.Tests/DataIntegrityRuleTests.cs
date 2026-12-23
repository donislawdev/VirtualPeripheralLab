using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Verdicts;
using Xunit;

namespace Vpl.Core.Tests;

/// <summary>When an application is told the device lost its data (ADR-75).</summary>
/// <remarks>
/// 🔴 A HARD RULE JUDGED IN EVERY RUN, so the first test says when it breaks and every other one takes away
/// one of the things it needs. Each of those must end in something other than "broken", or the tool would
/// accuse an application on evidence it does not have.
/// </remarks>
public sealed class DataIntegrityRuleTests
{
    [Fact]
    public void LosingFilesNobodyWasToldAboutBreaksTheRule()
    {
        Verdict verdict = Judge(Run(
            Lost("a.bin", MediumFileState.Missing),
            Lost("b.bin", MediumFileState.OtherVersion),
            Lost("c.bin", MediumFileState.Damaged),
            Lost("d.bin", MediumFileState.Damaged)));

        Assert.Equal(
            (VerdictStatus.Failed, VerdictReasons.MediumDiffersFromWhatWasWritten), (verdict.Status, verdict.ReasonKey));
        Assert.Equal(
            [
                new("filesMissing", "1"),
                new("filesInOtherVersion", "1"),
                new("filesDamaged", "2"),
                new("lostFiles", "a.bin, b.bin, c.bin"),
            ],
            verdict.Evidence);
    }

    [Theory]
    [InlineData(MediumCheck.NotNeeded)]
    [InlineData(MediumCheck.Complete)]
    public void ADeviceThatKeptEverythingKeepsTheRule(MediumCheck check)
    {
        VerdictInput run = Run();

        Says(VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten,
            run with { Medium = new MediumEvidence(check, [], 0, []) });
    }

    /// <summary>A file that is there is there whoever wrote it, so a monitor that missed something does not take the answer away.</summary>
    [Fact]
    public void NothingLostIsAnAnswerEvenWhenTheMonitorMissedSomething()
    {
        VerdictInput run = Run();

        Says(VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten, run with { Monitor = null });
        Says(VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten,
            run with { Monitor = run.Monitor! with { Coverage = MonitorCoverage.Incomplete, ApplicationFiles = [] } });
    }

    [Fact]
    public void ACheckNobodyFinishedIsNotAnAnswer()
    {
        VerdictInput run = Run();

        VerdictInput[] unchecked_ =
        [
            run with { Medium = null },
            run with { Medium = Checked(MediumCheck.NotMade, MediumCheckReason.RunInterrupted) },
            run with { Medium = Checked(MediumCheck.Incomplete, MediumCheckReason.TooManyFiles) },
            run with { Launch = LaunchStep.StoppedAt(ExitCode.Data) },
        ];

        Assert.All(unchecked_, input => Says(VerdictStatus.Blocked, VerdictReasons.MediumNotChecked, input));
    }

    /// <summary>What was found stands, however much was left unlooked at.</summary>
    [Fact]
    public void AFileFoundLostBreaksTheRuleEvenWhenTheCheckIsNotWhole()
    {
        VerdictInput run = Run(Lost("a.bin", MediumFileState.Damaged));

        Assert.Equal(
            VerdictStatus.Failed,
            Judge(run with { Medium = run.Medium! with { Check = MediumCheck.Incomplete } }).Status);
    }

    [Fact]
    public void AnApplicationThatLeftNoFileHasNothingToLose()
    {
        VerdictInput run = Run(Lost("theirs.bin", MediumFileState.Missing) with { WrittenByApplication = false });

        Says(VerdictStatus.NotApplicable, VerdictReasons.ApplicationWroteNothing,
            run with { Monitor = run.Monitor! with { ApplicationFiles = [] } });

        // Lost under a name nobody was seen writing, it can be the application's own after all.
        run = Run(Lost("second-name.bin", MediumFileState.Missing) with { WrittenByApplication = null, Writer = null });

        Says(VerdictStatus.Blocked, VerdictReasons.WriterUnknown,
            run with { Monitor = run.Monitor! with { ApplicationFiles = [] } });
    }

    /// <summary>Another program's file is that program's, and a file that came back is no content lost.</summary>
    [Fact]
    public void AFileOfSomebodyElseAndOneThatCameBackDoNotCount() =>
        Says(VerdictStatus.Passed, VerdictReasons.MediumMatchesWhatWasWritten, Run(
            Lost("theirs.bin", MediumFileState.Missing) with { WrittenByApplication = false, Writer = null },
            Lost("old.tmp", MediumFileState.CameBack)));

    [Fact]
    public void WithoutAWholeMonitorNobodyIsAccused()
    {
        VerdictInput run = Run(Lost("a.bin", MediumFileState.Missing));

        Says(VerdictStatus.Blocked, VerdictReasons.MonitorMissedEvents, run with { Monitor = null });
        Says(VerdictStatus.Blocked, VerdictReasons.MonitorMissedEvents,
            run with { Monitor = run.Monitor! with { Coverage = MonitorCoverage.Incomplete } });
    }

    /// <summary>An application that says it failed told somebody the work is not safe, and one that was stopped said nothing.</summary>
    [Fact]
    public void OnlyAnApplicationThatEndedByItselfWithCodeZeroIsJudged()
    {
        VerdictInput run = Run(Lost("a.bin", MediumFileState.Missing));

        Says(VerdictStatus.NotApplicable, VerdictReasons.ApplicationDidNotFinish, run with { Launch = LaunchStep.Ran(3) });
        Says(VerdictStatus.NotApplicable, VerdictReasons.ApplicationDidNotFinish,
            run with { Launch = LaunchStep.Interrupted(performed: true, 0, ExitCode.Interrupted) });
    }

    [Fact]
    public void AnErrorOnEveryLostFileMeansTheApplicationKnew()
    {
        MediumFile told = Lost("a.bin", MediumFileState.Missing) with { ApplicationWasTold = true };

        Verdict verdict = Judge(Run(told, told with { Path = "b.bin" }));

        Assert.Equal((VerdictStatus.NotApplicable, VerdictReasons.ApplicationWasTold), (verdict.Status, verdict.ReasonKey));
        Assert.Equal([new("filesLost", "2"), new("lostFiles", "a.bin, b.bin")], verdict.Evidence);

        // One it was not told about is enough, and only that one is named.
        Verdict silent = Judge(Run(told, Lost("c.bin", MediumFileState.Missing)));

        Assert.Equal(VerdictStatus.Failed, silent.Status);
        Assert.Contains(new VerdictEvidence("lostFiles", "c.bin"), silent.Evidence);
    }

    [Fact]
    public void WhoWroteTheFileDecidesBetweenBrokenAndUnknown()
    {
        MediumFile running = Lost("a.bin", MediumFileState.Missing, FileWriter.StillRunning);
        MediumFile mapped = Lost("m.db", MediumFileState.Damaged, FileWriter.Unknown) with { WrittenByApplication = null };

        Says(VerdictStatus.Blocked, VerdictReasons.ApplicationStillRunning, Run(running, mapped));
        Says(VerdictStatus.Blocked, VerdictReasons.WriterUnknown, Run(mapped));

        // One file written by a program that had ended is enough, and only what is certain is counted.
        Verdict verdict = Judge(Run(running, mapped, Lost("c.bin", MediumFileState.Missing)));

        Assert.Equal(VerdictStatus.Failed, verdict.Status);
        Assert.Contains(new VerdictEvidence("lostFiles", "c.bin"), verdict.Evidence);
    }

    private static Verdict Judge(VerdictInput input) =>
        VerdictJudgement.Judge(input, []).Single(verdict => verdict.RuleName == VerdictRules.DataIntegrity);

    private static void Says(VerdictStatus status, string reason, VerdictInput input)
    {
        Verdict verdict = Judge(input);
        Assert.Equal((status, reason), (verdict.Status, verdict.ReasonKey));
    }

    private static MediumEvidence Checked(MediumCheck check, MediumCheckReason why) => new(check, [why], 512, []);

    private static MediumFile Lost(string path, MediumFileState state, FileWriter writer = FileWriter.Ended) =>
        RecordedRun.LostFile(path, state) with { Writer = writer };

    private static VerdictInput Run(params MediumFile[] files) => RecordedRun.WithMedium(files);
}
