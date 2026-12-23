using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Xunit;
using static Vpl.Core.Tests.Observation.RecordedEvents;

namespace Vpl.Core.Tests.Observation;

/// <summary>
/// What the application wrote after it last asked for a flush - the order of writes and flushes, whose
/// they were, and what became of the file.
/// </summary>
/// <remarks>
/// 🔴 A HARD RULE STANDS ON THIS (ADR-71), so both directions are held: a missed flush accuses an
/// application of losing data it kept, and a missed write clears one that lost it.
/// </remarks>
public sealed class UnflushedFilesTests
{
    private const int Application = 1000;
    private const int Child = 1300;
    private const int Stranger = 77;
    private const int System = 4;

    [Fact]
    public void WhatWasWrittenAndNeverFlushedIsLeftFromTheFirstWriteToTheLast()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\out.bin", 4096),
            On(400, Application, IoOperation.Write, @"\out.bin", 1000));

        Assert.Equal(Left("out.bin", 5096, 300, 400), Assert.Single(flushing.Unflushed));
        Assert.Equal((At(300), At(400)), (flushing.FirstWriteAt, flushing.LastWriteAt));
        Assert.Empty(flushing.FlushedAt);
    }

    [Fact]
    public void AFlushCoversWhatWasWrittenBeforeItAndNothingAfter()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\out.bin", 4096),
            On(310, Application, IoOperation.Flush, @"\out.bin"),
            On(400, Application, IoOperation.Write, @"\out.bin", 7),
            On(410, Application, IoOperation.Write, @"\out.bin", 3));

        Assert.Equal(Left("out.bin", 10, 400, 410), Assert.Single(flushing.Unflushed));
        Assert.Equal([At(310)], flushing.FlushedAt);
    }

    [Fact]
    public void AFlushAtTheEndLeavesNothingAndStillSaysTheApplicationWrote()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\out.bin", 4096),
            On(400, Application, IoOperation.Flush, @"\out.bin"));

        Assert.Empty(flushing.Unflushed);
        Assert.Equal(At(300), flushing.FirstWriteAt);
    }

    [Fact]
    public void AFlushThatFailedCoversNothing()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\out.bin", 4096),
            On(400, Application, IoOperation.Flush, @"\out.bin", status: 0xC0000185));

        Assert.Single(flushing.Unflushed);
        Assert.Empty(flushing.FlushedAt);
    }

    [Fact]
    public void AFlushOfTheVolumeCoversEveryFileOnItAndOneFileCoversOnlyItself()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\a.bin", 1),
            On(301, Application, IoOperation.Write, @"\b.bin", 2),
            On(310, Application, IoOperation.Flush, @"\"),
            On(320, Application, IoOperation.Write, @"\b.bin", 4),
            On(330, Application, IoOperation.Write, @"\c.bin", 8),
            On(340, Application, IoOperation.Flush, @"\b.bin"));

        Assert.Equal(Left("c.bin", 8, 330, 330), Assert.Single(flushing.Unflushed));
        Assert.Equal([At(310), At(340)], flushing.FlushedAt);
    }

    /// <summary>
    /// The later of two flushes wins whoever asked, so a parent may write and leave the flush to a
    /// child, and an earlier flush of its own does not bring the bytes back.
    /// </summary>
    [Fact]
    public void AnyProcessOfTheApplicationMayFlushForAnother()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\a.bin", 10),
            On(310, Application, IoOperation.Flush, @"\a.bin"),
            On(320, Application, IoOperation.Write, @"\a.bin", 20),
            On(330, Child, IoOperation.Flush, @"\a.bin"),
            On(340, Application, IoOperation.Write, @"\a.bin", 5));

        Assert.Equal(Left("a.bin", 5, 340, 340), Assert.Single(flushing.Unflushed));
    }

    /// <summary>
    /// 🔴 A stranger's flush says nothing about what the application asked for. Windows and an antivirus
    /// flush files of their own accord, and counting that would clear an application that never did.
    /// </summary>
    [Fact]
    public void AFlushByAnybodyElseCoversNothing()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\a.bin", 10),
            On(310, Stranger, IoOperation.Flush, @"\a.bin"),
            On(320, Stranger, IoOperation.Flush, @"\"),
            On(330, Stranger, IoOperation.Write, @"\theirs.bin", 99));

        Assert.Equal(Left("a.bin", 10, 300, 300), Assert.Single(flushing.Unflushed));
        Assert.Empty(flushing.FlushedAt);
    }

    /// <summary>
    /// The monitor follows every program this tool starts, and only later knows which one was the
    /// application. A helper of ours that flushes is still a stranger to the application.
    /// </summary>
    [Fact]
    public void AFlushByAnotherProgramOfOursCoversNothing()
    {
        const int Helper = 1700;

        FlushEvidence flushing = ConcludedAfter(builder =>
        {
            builder.Started(Start(260, Helper, 17, Host, 1, "helper.exe"));
            builder.Observed(On(300, Application, IoOperation.Write, @"\a.bin", 10));
            builder.Observed(On(310, Helper, IoOperation.Flush, @"\a.bin"));
            builder.Observed(On(320, Helper, IoOperation.Flush, @"\"));
        });

        Assert.Equal(Left("a.bin", 10, 300, 300), Assert.Single(flushing.Unflushed));
        Assert.Empty(flushing.FlushedAt);
    }

    [Fact]
    public void AFileThatIsGoneHasNothingLeftToLoseAndANewOneOfItsNameStartsAfresh()
    {
        FlushEvidence flushing = ConcludedAfter(builder =>
        {
            builder.Observed(On(300, Application, IoOperation.Write, @"\temporary.tmp", 10));
            builder.Deleted(Application, @"\temporary.tmp");
            builder.Observed(On(300, Application, IoOperation.Write, @"\again.tmp", 500));
            builder.Deleted(Application, @"\again.tmp");
            builder.Observed(On(400, Application, IoOperation.Open, @"\again.tmp"));
            builder.Observed(On(410, Application, IoOperation.Write, @"\again.tmp", 3));
        });

        Assert.Equal(Left("again.tmp", 3, 410, 410), Assert.Single(flushing.Unflushed));
    }

    /// <summary>
    /// 🔴 THE SAFEST WAY TO SAVE THERE IS: write beside the file, flush, rename over it. What the old file
    /// had left unflushed goes with the old file, and what was flushed stays flushed under the new name.
    /// </summary>
    [Fact]
    public void ARenameOverAFileCarriesTheNewOnesFlushesAndForgetsTheOld()
    {
        Assert.Empty(ConcludedAfter(SavedOverTheOldOne).Unflushed);

        FlushEvidence wroteOn = ConcludedAfter(builder =>
        {
            SavedOverTheOldOne(builder);
            builder.Observed(On(400, Application, IoOperation.Write, @"\save.dat", 4));
        });

        Assert.Equal(Left("save.dat", 4, 400, 400), Assert.Single(wroteOn.Unflushed));

        static void SavedOverTheOldOne(MonitorEvidenceBuilder builder)
        {
            builder.Observed(On(290, Application, IoOperation.Write, @"\save.dat", 77));
            builder.Observed(On(300, Application, IoOperation.Write, @"\save.tmp", 10));
            builder.Observed(On(310, Application, IoOperation.Flush, @"\save.tmp"));
            builder.Renamed(Application, @"\save.tmp", @"\save.dat");
        }
    }

    [Fact]
    public void WhoLeftItSaysWhetherAFlushCouldStillCome()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(250, Child, 14, Application, 11, "child.exe"));
        builder.Observed(On(300, Application, IoOperation.Write, @"\parent.bin", 9));
        builder.Observed(On(300, Child, IoOperation.Write, @"\child.bin", 5));
        builder.Ended(End(5_000, Application, 11));

        FlushEvidence flushing = builder.Conclude(Listened, run).Flushing;

        Assert.Equal(
            [FileWriter.Ended, FileWriter.StillRunning],
            flushing.Unflushed.Select(file => file.Writer));
    }

    /// <summary>
    /// Measured 2026-12-22 (OBS-120): a program writing through a mapped file asks for no write at all,
    /// and only the system's paging shows its bytes. A folder it made pages the same way and is no
    /// file of anybody's, and neither is a file the application never opened.
    /// </summary>
    [Fact]
    public void PagesOfAFileNobodyAskedToWriteAreFromAMappingUnlessItIsAFolder()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Open, @"\mapped.db"),
            On(400, System, IoOperation.Write, @"\mapped.db", 8192, route: IoRoute.Paging),
            On(300, Application, IoOperation.Open, @"\logs") with { Folder = true },
            On(400, System, IoOperation.Write, @"\logs", 4096, route: IoRoute.Paging),
            On(300, Application, IoOperation.Open, @"\"),
            On(400, System, IoOperation.Write, @"\", 4096, route: IoRoute.Paging),
            On(400, System, IoOperation.Write, @"\never-opened.bin", 4096, route: IoRoute.Paging));

        Assert.Equal(
            new UnflushedFile("mapped.db", 8192, At(400), At(400), FileWriter.Unknown),
            Assert.Single(flushing.Unflushed));
    }

    [Fact]
    public void AMappedFileFlushedAfterItsPagesWereWrittenIsNotLeft()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Open, @"\mapped.db"),
            On(400, Application, IoOperation.Write, @"\mapped.db", 8192, route: IoRoute.Paging),
            On(410, Application, IoOperation.Flush, @"\mapped.db"));

        Assert.Empty(flushing.Unflushed);
        Assert.Equal(At(400), flushing.FirstWriteAt);
    }

    /// <summary>
    /// A small write on a removable device is paged before its own request ends, so the pages come
    /// first and are still that request's.
    /// </summary>
    [Fact]
    public void PagesArrivingBeforeTheirOwnRequestEndsAreNotAMapping()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Open, @"\a.bin"),
            On(401, Application, IoOperation.Write, @"\a.bin", 4096, route: IoRoute.Paging),
            On(400, Application, IoOperation.Write, @"\a.bin", 100));

        Assert.Equal(Left("a.bin", 100, 400, 400), Assert.Single(flushing.Unflushed));
    }

    [Fact]
    public void WindowsOwnFolderOnTheVolumeIsNotTheApplicationsWork()
    {
        FlushEvidence flushing = Concluded(
            On(300, Application, IoOperation.Write, @"\System Volume Information\WPSettings.dat", 12));

        Assert.Empty(flushing.Unflushed);
        Assert.Null(flushing.FirstWriteAt);
    }

    /// <summary>The report lists a limited number of files, and what was left unflushed must not depend on it.</summary>
    [Fact]
    public void EveryFileLeftIsCountedEvenPastTheReportsLimitTheLargestFirst()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        int files = MonitorEvidence.FileLimit + 5;

        for (int index = 0; index < files; index++)
        {
            builder.Observed(On(300, Application, IoOperation.Write, $@"\many\{index:D5}.bin", 1 + index));
        }

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal(files, evidence.Flushing.Unflushed.Count);
        Assert.Equal(files, evidence.Flushing.Unflushed[0].Bytes);
        Assert.Equal(files, evidence.Files[0].BytesWrittenAfterLastFlush);
    }

    /// <summary>
    /// 🔴 EVERY FILE THE APPLICATION LEFT, FLUSHED OR NOT - ADR-75. A lost file has to be somebody's before a
    /// rule may name the application, so one missing here would clear it and one too many would accuse it.
    /// </summary>
    [Fact]
    public void TheApplicationsFilesAreTheOnesItWroteUnderTheNamesTheyEndedWith()
    {
        MonitorEvidence evidence = EvidenceAfter(builder =>
        {
            builder.Observed(On(300, Application, IoOperation.Write, @"\flushed.bin", 9));
            builder.Observed(On(301, Application, IoOperation.Flush, @"\flushed.bin"));
            builder.Observed(On(302, Application, IoOperation.Write, @"\new.tmp", 9));
            builder.Renamed(Application, @"\new.tmp", @"\saved.txt");
            builder.Observed(On(303, Application, IoOperation.Write, @"\gone.bin", 9));
            builder.Deleted(Application, @"\gone.bin");
            builder.Observed(On(304, Application, IoOperation.Open, @"\mapped.db"));
            builder.Observed(On(305, System, IoOperation.Write, @"\mapped.db", 4096, route: IoRoute.Paging));
            builder.Observed(On(306, Child, IoOperation.Write, @"\refused.bin", 0, status: 0xC0000185));
            builder.Observed(On(307, Child, IoOperation.Write, @"\refused.bin", 9));
            builder.Observed(On(308, Stranger, IoOperation.Write, @"\theirs.bin", 9));
            builder.Observed(On(309, Application, IoOperation.Open, @"\only-read.bin"));
        });

        Assert.Equal(
            [
                new ApplicationFile("flushed.bin", FileWriter.Ended, WasTold: false),
                new ApplicationFile("mapped.db", FileWriter.Unknown, WasTold: false),
                new ApplicationFile("refused.bin", FileWriter.Ended, WasTold: true),
                new ApplicationFile("saved.txt", FileWriter.Ended, WasTold: false),
            ],
            evidence.ApplicationFiles.OrderBy(file => file.Path, StringComparer.Ordinal));
    }

    /// <summary>
    /// 🔴 A FOLDER GETS ITS NAME LAST - the way installers and archivers save. The system reports the folder
    /// alone, so the files inside would keep names no map of the device holds, and their loss would be nobody's.
    /// </summary>
    [Fact]
    public void TheFilesOfARenamedFolderAreFoundUnderItsNewName()
    {
        MonitorEvidence evidence = EvidenceAfter(builder =>
        {
            builder.Observed(On(300, Application, IoOperation.Open, @"\work") with { Folder = true });
            builder.Observed(On(301, Application, IoOperation.Write, @"\work\a.bin", 9));
            builder.Observed(On(302, Application, IoOperation.Write, @"\work\deep\b.bin", 7));
            builder.Observed(On(303, Application, IoOperation.Write, @"\work\gone.tmp", 5));
            builder.Deleted(Application, @"\work\gone.tmp");
            builder.Observed(On(304, Application, IoOperation.Write, @"\workbook.bin", 3));
            Assert.True(builder.Renamed(Application, @"\work", @"\done"));
            builder.Observed(On(305, Application, IoOperation.Write, @"\done\a.bin", 1));
        });

        Assert.Equal(
            [@"done\a.bin", @"done\deep\b.bin", "workbook.bin"],
            evidence.ApplicationFiles.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.Equal(10, evidence.Files.Single(file => file.Path == @"done\a.bin").BytesWrittenByApplication);
        Assert.True(evidence.Files.Single(file => file.Path == @"done\gone.tmp").Deleted);
        Assert.DoesNotContain(evidence.Files, file => file.Path.StartsWith(@"work\", StringComparison.Ordinal));
    }

    /// <summary>
    /// 🔴 Folders are told from files by a list of every folder seen, so it has to follow each rename: a folder
    /// inside a renamed one, one that comes back under its old name, and one written in other letters.
    /// </summary>
    [Fact]
    public void AFolderIsStillKnownAfterTheOneAroundItWasRenamed()
    {
        MonitorEvidence evidence = EvidenceAfter(builder =>
        {
            builder.Observed(On(300, Application, IoOperation.Write, @"\work\deep\a.bin", 9));
            Assert.True(builder.Renamed(Application, @"\work", @"\done"));
            Assert.True(builder.Renamed(Application, @"\DONE\DEEP", @"\done\kept"));
            Assert.False(builder.Renamed(Application, @"\work", @"\again"));

            builder.Observed(On(301, Application, IoOperation.Write, @"\work\b.bin", 4));
            Assert.True(builder.Renamed(Application, @"\work", @"\again"));
        });

        Assert.Equal(
            [@"again\b.bin", @"done\kept\a.bin"],
            evidence.ApplicationFiles.Select(file => file.Path).Order(StringComparer.Ordinal));
    }

    /// <summary>A program that renames a folder need not open it as one, and this one was opened before the monitor.</summary>
    [Fact]
    public void AFolderIsKnownByWhatIsInside()
    {
        MonitorEvidence evidence = EvidenceAfter(builder =>
        {
            builder.Observed(On(300, Application, IoOperation.Write, @"\work\a.bin", 9));
            Assert.True(builder.Renamed(Application, @"\work", @"\done"));
            Assert.False(builder.Renamed(Application, @"\plain.tmp", @"\plain.bin"));
        });

        Assert.Equal(@"done\a.bin", Assert.Single(evidence.ApplicationFiles).Path);
    }

    [Fact]
    public void AFileIsSomebodyElsesOnlyWhenSomebodyElseWasSeenWritingIt()
    {
        MonitorEvidence evidence = EvidenceAfter(builder =>
        {
            builder.Observed(On(300, Stranger, IoOperation.Write, @"\theirs.bin", 9));
            builder.Observed(On(301, System, IoOperation.Write, @"\their-mapped.db", 4096, route: IoRoute.Paging));
            builder.Observed(On(302, Stranger, IoOperation.Write, @"\shared.bin", 9));
            builder.Observed(On(303, Application, IoOperation.Write, @"\shared.bin", 9));
            builder.Observed(On(304, Application, IoOperation.Open, @"\another-name.bin"));
            builder.Observed(On(305, Stranger, IoOperation.Open, @"\only-opened.bin"));
        });

        Assert.Equal(["their-mapped.db", "theirs.bin"], evidence.FilesOfOthers.Order(StringComparer.Ordinal));
    }

    /// <summary>A flush does not end a program's hold on its file: while it runs, it can still go on with it.</summary>
    [Fact]
    public void AFileOfAProgramStillRunningSaysSoEvenAfterAFlush()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Observed(On(300, Application, IoOperation.Write, @"\a.bin", 9));
        builder.Observed(On(310, Application, IoOperation.Flush, @"\a.bin"));

        Assert.Equal(
            new ApplicationFile("a.bin", FileWriter.StillRunning, WasTold: false),
            Assert.Single(builder.Conclude(Listened, run).ApplicationFiles));
    }

    private static RunInstant At(long at) => new(at);

    /// <summary>A file left by a program that had ended, the ordinary case.</summary>
    private static UnflushedFile Left(string path, long bytes, long from, long to) =>
        new(path, bytes, At(from), At(to), FileWriter.Ended);

    /// <summary>These events in this order, from the application, its child and anybody else, all ended by then.</summary>
    private static FlushEvidence Concluded(params IoEvent[] events) => ConcludedAfter(builder =>
    {
        foreach (IoEvent each in events)
        {
            builder.Observed(each);
        }
    });

    private static FlushEvidence ConcludedAfter(Action<MonitorEvidenceBuilder> happened) => EvidenceAfter(happened).Flushing;

    private static MonitorEvidence EvidenceAfter(Action<MonitorEvidenceBuilder> happened)
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(250, Child, 14, Application, 11, "child.exe"));

        happened(builder);

        builder.Ended(End(4_000, Child, 14));
        builder.Ended(End(5_000, Application, 11));
        return builder.Conclude(Listened, run);
    }
}
