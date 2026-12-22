using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Xunit;
using static Vpl.Core.Tests.Observation.RecordedEvents;

namespace Vpl.Core.Tests.Observation;

/// <summary>
/// The monitor's rules - whose process is the application's, what a file went through, whether the
/// view is whole - driven by events written here, without a kernel session.
/// </summary>
/// <remarks>
/// 🔴 EVERY RULE HERE WAS MEASURED BEFORE IT WAS WRITTEN (M1, A2). The host starts processes of its
/// own, a program reaches the device through a middleman that has ended, the system writes the
/// application's cached data later under its own name, and one write can arrive as a refused fast
/// route followed by the real one. A test per measurement keeps each from being lost to a tidy-up.
/// </remarks>
public sealed class MonitorEvidenceBuilderTests
{
    private const uint WriteProtected = 0xC00000A2;
    private const uint DiskFull = 0xC000007F;
    private const uint FastIoDisallowed = 0xC01C0004;
    private const uint BufferOverflow = 0x80000005;

    [Fact]
    public void TheTreeFollowsAProgramStartedThroughAMiddlemanThatHasEnded()
    {
        var builder = new MonitorEvidenceBuilder(Host);

        // The host's own tool, before the application and after it, never belongs to the tree.
        builder.Started(Start(50, 700, 7, Host, 1, @"C:\Windows\System32\iscsicli.exe"));
        builder.Ended(End(60, 700, 7));
        builder.Started(Start(200, 1000, 11, Host, 1, @"C:\Users\someone\app\launcher.cmd"));
        builder.Started(Start(300, 1100, 12, 1000, 11, "cmd.exe"));
        builder.Started(Start(400, 1200, 13, 1100, 12, "writer.exe"));
        builder.Ended(End(450, 1100, 12));
        builder.Ended(End(460, 1000, 11, code: 3));
        builder.Started(Start(5_500, 701, 8, Host, 1, "sc.exe"));
        builder.Observed(On(500, 1200, IoOperation.Write, @"\out.bin", 4096));

        MonitorEvidence evidence = builder.Conclude(Listened, Ran(1000));

        Assert.Equal(MonitorCoverage.Complete, evidence.Coverage);
        Assert.Equal([1000, 1100, 1200], evidence.Processes.Select(process => process.ProcessId));
        Assert.Equal(["launcher.cmd", "cmd.exe", "writer.exe"], evidence.Processes.Select(process => process.Image));
        Assert.True(evidence.Processes[0].Root);
        Assert.False(evidence.Processes[2].Root);
        Assert.Equal(3, evidence.Processes[0].ExitCode);
        Assert.Equal(4096, Assert.Single(evidence.Files).BytesWrittenByApplication);
    }

    [Fact]
    public void TheApplicationIsTheChildWithItsIdThatStartedInsideTheLaunchWindow()
    {
        var builder = new MonitorEvidenceBuilder(Host);

        // An earlier child of the host left the same id behind before the launch was asked for.
        builder.Started(Start(50, 1000, 5, Host, 1, "iscsicli.exe"));
        builder.Ended(End(60, 1000, 5));
        builder.Observed(On(55, 1000, IoOperation.Write, @"\early.bin", 10));
        builder.Started(Start(200, 1000, 11, Host, 1, "app.exe"));
        builder.Observed(On(300, 1000, IoOperation.Write, @"\late.bin", 20));

        MonitorEvidence evidence = builder.Conclude(Listened, Ran(1000, requested: 100));

        MonitoredProcess root = Assert.Single(evidence.Processes);
        Assert.Equal("app.exe", root.Image);
        Assert.Equal(10, evidence.Files.Single(file => file.Path == "early.bin").BytesWrittenByOthers);
        Assert.Equal(20, evidence.Files.Single(file => file.Path == "late.bin").BytesWrittenByApplication);
    }

    [Fact]
    public void AnIdTakenOverByAnotherProgramStopsCountingAsTheApplication()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(300, 1300, 14, 1000, 11, "child.exe"));
        builder.Ended(End(400, 1300, 14));

        // An operation that completes after its process ended is still its own.
        builder.Observed(On(390, 1300, IoOperation.Write, @"\a.bin", 1));
        builder.Started(Start(500, 1300, 99, 4, 2, "indexer.exe"));
        builder.Observed(On(600, 1300, IoOperation.Write, @"\a.bin", 100));

        MonitoredFile file = Assert.Single(builder.Conclude(Listened, run).Files);

        Assert.Equal(1, file.BytesWrittenByApplication);
        Assert.Equal(100, file.BytesWrittenByOthers);
    }

    [Fact]
    public void BytesCountOnlyFromOperationsThatSucceeded()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        builder.Observed(On(300, 1000, IoOperation.Write, @"\a.bin", 4096, FastIoDisallowed));
        builder.Observed(On(301, 1000, IoOperation.Write, @"\a.bin", 4096));
        builder.Observed(On(302, 1000, IoOperation.Read, @"\a.bin", 512, BufferOverflow));
        builder.Observed(On(303, 1000, IoOperation.Read, @"\a.bin", 256));
        builder.Observed(On(304, 1000, IoOperation.Write, @"\a.bin", 8192, WriteProtected));
        builder.Observed(On(305, 1000, IoOperation.Flush, @"\a.bin"));
        builder.Observed(On(306, 1000, IoOperation.Flush, @"\a.bin", status: WriteProtected));

        MonitoredFile file = Assert.Single(builder.Conclude(Listened, run).Files);

        Assert.Equal(4096, file.BytesWrittenByApplication);
        Assert.Equal(256, file.BytesReadByApplication);
        Assert.Equal(1, file.FlushesByApplication);

        // The refused fast route is the system asking again, and a warning is not an error.
        Assert.Equal(2, file.FailedOperationsOfApplication);
        Assert.Equal(WriteProtected, file.FirstFailureStatus);
    }

    [Fact]
    public void TheFirstFailureIsTheOneAskedFirstNotTheOneThatArrivedFirst()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(250, 1300, 14, 1000, 11, "child.exe"));

        builder.Observed(On(500, 1000, IoOperation.Other, @"\a.bin", status: DiskFull));
        builder.Observed(On(400, 1300, IoOperation.Write, @"\a.bin", 10, WriteProtected));

        MonitoredFile file = Assert.Single(builder.Conclude(Listened, run).Files);

        Assert.Equal(2, file.FailedOperationsOfApplication);
        Assert.Equal(WriteProtected, file.FirstFailureStatus);
    }

    [Fact]
    public void AFileWithoutAFailureHasNoFirstFailureStatusRatherThanZero()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Observed(On(300, 1000, IoOperation.Write, @"\a.bin", 1));

        Assert.Null(Assert.Single(builder.Conclude(Listened, run).Files).FirstFailureStatus);
    }

    [Fact]
    public void WhatReachedTheVolumeAfterTheApplicationEndedIsCountedByWhenItWasAsked()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(300, 1300, 14, 1000, 11, "child.exe"));

        builder.Observed(On(400, 1000, IoOperation.Write, @"\a.bin", 4096));
        builder.Ended(End(1_000, 1000, 11));

        // The system moves the application's cached bytes later. One page was asked before the end
        // and arrives after it, and one is asked at the very tick of the end.
        builder.Observed(On(900, 4, IoOperation.Write, @"\a.bin", 7, route: IoRoute.Paging));
        builder.Observed(On(1_000, 4, IoOperation.Write, @"\a.bin", 11, route: IoRoute.Paging));
        builder.Observed(On(1_500, 4, IoOperation.Write, @"\a.bin", 4096, route: IoRoute.Paging));

        // A cached request after the end has not reached the volume yet, an uncached one has.
        builder.Observed(On(1_600, 1300, IoOperation.Write, @"\a.bin", 100));
        builder.Observed(On(1_700, 1300, IoOperation.Write, @"\a.bin", 512, route: IoRoute.Uncached));
        builder.Observed(On(1_800, 77, IoOperation.Write, @"\a.bin", 300));

        // The host's own tool ends after the application, which must not move the line.
        builder.Started(Start(2_000, 701, 8, Host, 1, "sc.exe"));
        builder.Ended(End(2_100, 701, 8));
        builder.Observed(On(2_200, 4, IoOperation.Write, @"\a.bin", 1_000, route: IoRoute.Paging));

        MonitoredFile file = Assert.Single(builder.Conclude(Listened, run).Files);

        Assert.Equal(4096 + 100 + 512, file.BytesWrittenByApplication);
        Assert.Equal(300, file.BytesWrittenByOthers);
        Assert.Equal(4096 + 512 + 1_000, file.BytesWrittenAfterApplicationEnded);
    }

    [Fact]
    public void ACachedWriteIsCountedOnceAtItsRequestWhereverTheSystemPagesIt()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        // The application writes through the cache and flushes, so the system pages the same
        // bytes in its context (probe a4b2, 2026-12-09: every cached write counted twice).
        builder.Observed(On(400, 1000, IoOperation.Write, @"\data.bin", 65_536));
        builder.Observed(On(410, 1000, IoOperation.Write, @"\data.bin", 65_536, route: IoRoute.Paging));
        builder.Observed(On(420, 1000, IoOperation.Flush, @"\data.bin"));
        builder.Observed(On(430, 1000, IoOperation.Read, @"\data.bin", 4096, route: IoRoute.Paging));
        builder.Observed(On(431, 1000, IoOperation.Read, @"\data.bin", 4096));
        builder.Observed(On(440, 1000, IoOperation.Write, @"\data.bin", 0, 0xC0000185, IoRoute.Paging));
        builder.Observed(Elsewhere(450, 1000, IoOperation.Write, 8192, route: IoRoute.Paging));

        // A file only the system paged was still written to, so it is listed.
        builder.Observed(On(460, 4, IoOperation.Write, @"\paged.bin", 4096, route: IoRoute.Paging));

        MonitorEvidence evidence = builder.Conclude(Listened, run);
        MonitoredFile data = evidence.Files.Single(file => file.Path == "data.bin");
        MonitoredFile paged = evidence.Files.Single(file => file.Path == "paged.bin");

        Assert.Equal(65_536, data.BytesWrittenByApplication);
        Assert.Equal(4096, data.BytesReadByApplication);
        Assert.Equal(0, data.FailedOperationsOfApplication);
        Assert.Equal(1, data.FlushesByApplication);
        Assert.Equal(0, data.BytesWrittenByOthers);
        Assert.Equal(0, paged.BytesWrittenByApplication + paged.BytesWrittenByOthers);
        Assert.Equal(0, evidence.OutsideDevice.BytesWritten);
    }

    [Fact]
    public void WithoutTheApplicationsEndTheBytesAfterItAreUnknownRatherThanZero()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Observed(On(400, 1000, IoOperation.Write, @"\a.bin", 1));

        Assert.Null(Assert.Single(builder.Conclude(Listened, run).Files).BytesWrittenAfterApplicationEnded);
    }

    [Fact]
    public void AFileIsListedWhenTheApplicationTouchedItSomebodyWroteToItOrItWasDeleted()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        builder.Observed(On(300, 1000, IoOperation.Open, @"\protected.bin", status: WriteProtected));
        builder.Observed(On(300, 4, IoOperation.Write, @"\System Volume Information\tracking.log", 64));
        builder.Observed(On(300, 4, IoOperation.Open, @"\scanned.bin"));
        builder.Observed(On(301, 4, IoOperation.Read, @"\scanned.bin", 4096));
        builder.Observed(On(300, 4, IoOperation.Open, @"\gone.tmp"));
        builder.Deleted(4, @"\gone.tmp");

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal(
            [@"System Volume Information\tracking.log", "gone.tmp", "protected.bin"],
            evidence.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.True(evidence.Files.Single(file => file.Path == "gone.tmp").Deleted);
        Assert.Equal(1, evidence.Files.Single(file => file.Path == "protected.bin").FailedOperationsOfApplication);
    }

    [Fact]
    public void ThePathIsFromTheRootWithoutTheLeadingSeparatorAndTheRootItselfIsTheSeparator()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        builder.Observed(On(300, 1000, IoOperation.Open, @"\"));
        builder.Observed(On(301, 1000, IoOperation.Open, @"\logs\"));
        builder.Observed(On(302, 1000, IoOperation.Write, @"\logs\Out.bin", 1));
        builder.Observed(On(303, 1000, IoOperation.Write, @"\LOGS\OUT.BIN", 2));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal([@"logs\Out.bin", @"\", "logs"], evidence.Files.Select(file => file.Path));
        Assert.Equal(3, evidence.Files[0].BytesWrittenByApplication);
    }

    [Fact]
    public void AFileKeepsItsHistoryUnderItsNewNameAndARecreatedFileIsNoLongerDeleted()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        builder.Observed(On(300, 1000, IoOperation.Write, @"\save.tmp", 10));
        builder.Observed(On(301, 1000, IoOperation.Write, @"\save.dat", 1));
        builder.Renamed(1000, @"\save.tmp", @"\save.dat");
        builder.Deleted(1000, @"\old.log");
        builder.Observed(On(400, 1000, IoOperation.Open, @"\old.log"));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        MonitoredFile saved = evidence.Files.Single(file => file.Path == "save.dat");
        Assert.Equal(11, saved.BytesWrittenByApplication);
        Assert.DoesNotContain(evidence.Files, file => file.Path == "save.tmp");
        Assert.False(evidence.Files.Single(file => file.Path == "old.log").Deleted);
    }

    [Fact]
    public void FilesAreOrderedByTheApplicationsBytesThenOthersThenNameAndTheRestIsCounted()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        for (int index = 0; index < MonitorEvidence.FileLimit + 5; index++)
        {
            builder.Observed(On(300, 4, IoOperation.Write, $@"\cache\{index:D5}.bin", 1));
        }

        builder.Observed(On(300, 4, IoOperation.Write, @"\b.bin", 50));
        builder.Observed(On(300, 1000, IoOperation.Read, @"\a.bin", 3));
        builder.Observed(On(300, 1000, IoOperation.Write, @"\c.bin", 2));
        builder.Observed(On(300, 1000, IoOperation.Write, @"\d.bin", 2));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal(["a.bin", "c.bin", "d.bin", "b.bin", @"cache\00000.bin"], evidence.Files.Take(5).Select(file => file.Path));
        Assert.Equal(MonitorEvidence.FileLimit, evidence.Files.Count);
        Assert.Equal(9, evidence.FilesOmitted);
    }

    /// <summary>
    /// The application's totals are taken over every file it touched, the omitted ones included - the
    /// sentence beside the report says them, and the list alone would come up short.
    /// </summary>
    [Fact]
    public void TheApplicationsTotalsCountTheFilesLeftOffTheList()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        int files = MonitorEvidence.FileLimit + 5;

        for (int index = 0; index < files; index++)
        {
            builder.Observed(On(300, 1000, IoOperation.Write, $@"\cache\{index:D5}.bin", 1));
        }

        builder.Observed(On(300, 1000, IoOperation.Read, @"\cache\00000.bin", 7));
        builder.Observed(On(300, 1000, IoOperation.Write, @"\denied.bin", 9, status: 0xC0000022));
        builder.Observed(On(300, 4, IoOperation.Write, @"\other.bin", 50));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.True(evidence.FilesOmitted > 0);
        Assert.Equal(new ApplicationOnDevice(files, 7, files, 1, files + 1), evidence.OnDevice);
    }

    /// <summary>
    /// 🔴 A tree that only opened a file did not leave the device alone - a program writing through a
    /// file mapped into memory looks exactly like this, its bytes carried by paging nobody counts.
    /// </summary>
    [Fact]
    public void ATreeThatOnlyOpenedAFileDidNotLeaveTheDeviceAlone()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        builder.Observed(On(300, 1000, IoOperation.Open, @"\mapped.db"));
        builder.Observed(On(400, 4, IoOperation.Write, @"\mapped.db", 8192, route: IoRoute.Paging));

        ApplicationOnDevice onDevice = builder.Conclude(Listened, run).OnDevice;

        Assert.Equal(new ApplicationOnDevice(0, 0, 0, 0, 1), onDevice);
        Assert.False(onDevice.DeviceLeftAlone);
    }

    [Fact]
    public void WorkOutsideTheDeviceIsCountedForTheTreeOnlyAndForgottenForEverybodyElse()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(50, 700, 7, Host, 1, "iscsicli.exe"));

        builder.Observed(Elsewhere(300, 1000, IoOperation.Open));
        builder.Observed(Elsewhere(301, 1000, IoOperation.Open, status: 0xC0000034));
        builder.Observed(Elsewhere(302, 1000, IoOperation.Write, 100));
        builder.Observed(Elsewhere(303, 1000, IoOperation.Read, 30));
        builder.Observed(Elsewhere(304, 1000, IoOperation.Write, 9, WriteProtected));
        builder.Observed(Elsewhere(305, 700, IoOperation.Write, 5_000));
        builder.Observed(Elsewhere(306, 4, IoOperation.Write, 7_000));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal(new OutsideDeviceActivity(FilesOpened: 1, BytesWritten: 100, BytesRead: 30), evidence.OutsideDevice);
        Assert.Empty(evidence.Files);
    }

    [Fact]
    public void ProcessesSayWhetherTheyWereAliveWhenTheEvidenceClosedAndAtTheRelease()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Started(Start(300, 1300, 14, 1000, 11, "flusher.exe"));
        builder.Started(Start(310, 1400, 15, 1000, 11, "daemon.exe"));
        builder.Ended(End(4_000, 1000, 11));
        builder.Ended(End(6_500, 1300, 14));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        MonitoredProcess application = evidence.Processes.Single(process => process.Image == "app.exe");
        MonitoredProcess flusher = evidence.Processes.Single(process => process.Image == "flusher.exe");
        MonitoredProcess daemon = evidence.Processes.Single(process => process.Image == "daemon.exe");

        Assert.False(application.AliveAtEvidenceClose);
        Assert.True(flusher.AliveAtEvidenceClose);
        Assert.False(flusher.AliveAtRelease);
        Assert.True(daemon.AliveAtRelease);
        Assert.Null(daemon.EndedAt);
        Assert.Null(daemon.ExitCode);
    }

    [Fact]
    public void ASessionThatNeverStartedSaysWhyEvenWhenTheAdapterForgot()
    {
        var builder = new MonitorEvidenceBuilder(Host);
        var never = new MonitorSessionFacts(null, null, 0, 0, Reasons: []);
        var denied = new MonitorSessionFacts(null, null, 0, 0, Reasons: [MonitorCoverageReason.AccessDenied]);

        MonitorEvidence forgot = builder.Conclude(never, Ran(1000));
        MonitorEvidence refused = builder.Conclude(denied, Ran(1000));

        Assert.Equal(MonitorCoverage.NotStarted, forgot.Coverage);
        Assert.Equal([MonitorCoverageReason.SessionNotStarted], forgot.CoverageReasons);
        Assert.Equal([MonitorCoverageReason.AccessDenied], refused.CoverageReasons);
        Assert.Null(refused.StartedAt);
        Assert.Null(refused.StoppedAt);
    }

    [Fact]
    public void AnyLossInTheSessionsStatisticsMakesTheViewIncomplete()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);

        MonitorEvidence events = builder.Conclude(Listened with { EventsLost = 1 }, run);
        MonitorEvidence buffers = builder.Conclude(Listened with { BuffersLost = 1 }, run);

        Assert.Equal(MonitorCoverage.Incomplete, events.Coverage);
        Assert.Equal([MonitorCoverageReason.EventsLost], events.CoverageReasons);
        Assert.Equal([MonitorCoverageReason.EventsLost], buffers.CoverageReasons);
    }

    [Fact]
    public void AnApplicationWhoseStartWasNotSeenMakesTheViewIncompleteAndNoLaunchDoesNot()
    {
        var builder = new MonitorEvidenceBuilder(Host);
        builder.Observed(On(300, 4, IoOperation.Write, @"\a.bin", 1));

        MonitorEvidence unseen = builder.Conclude(Listened, Ran(1000));
        MonitorEvidence noLaunch = builder.Conclude(
            Listened, new MonitorConclusion(null, new RunInstant(6_000), new RunInstant(7_000)));

        Assert.Equal(MonitorCoverage.Incomplete, unseen.Coverage);
        Assert.Equal([MonitorCoverageReason.RootNotSeen], unseen.CoverageReasons);
        Assert.Empty(unseen.Processes);
        Assert.Equal(MonitorCoverage.Complete, noLaunch.Coverage);
        Assert.Null(Assert.Single(noLaunch.Files).BytesWrittenAfterApplicationEnded);
    }

    [Fact]
    public void ReasonsFromTheSessionAreListedOnceInTheOrderOfTheList()
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        MonitorSessionFacts facts = Listened with
        {
            EventsLost = 3,
            Reasons = [MonitorCoverageReason.SessionEndedEarly, MonitorCoverageReason.OutOfOrder, MonitorCoverageReason.OutOfOrder],
        };

        MonitorEvidence evidence = builder.Conclude(facts, run);

        Assert.Equal(
            [MonitorCoverageReason.EventsLost, MonitorCoverageReason.OutOfOrder, MonitorCoverageReason.SessionEndedEarly],
            evidence.CoverageReasons);
    }

    /// <summary>
    /// What counts as an operation that failed for the application, both ways: an answer that is not a
    /// failure (OBS-119), and a warning that is one (OBS-122).
    /// </summary>
    [Theory]
    [InlineData(IoOperation.Open, 0xC0000034u, 0)] // no such file - a program looking before it makes one
    [InlineData(IoOperation.Open, 0xC000003Au, 0)] // no such folder on the way
    [InlineData(IoOperation.Open, 0xC0000022u, 1)] // access denied
    [InlineData(IoOperation.Read, 0xC0000034u, 1)] // the same answer to anything but an open
    [InlineData(IoOperation.Read, 0xC0000011u, 0)] // the end of the file - how every program learns it has read it all
    [InlineData(IoOperation.Write, 0xC0000011u, 1)] // the same answer to a write
    [InlineData(IoOperation.Write, 0x80000016u, 1)] // verify required, Win32 1110
    [InlineData(IoOperation.Write, 0x8000001Cu, 1)] // media changed
    [InlineData(IoOperation.Read, 0x8000000Fu, 1)] // device powered off, Win32 21
    [InlineData(IoOperation.Read, 0x80000010u, 1)] // device off line
    [InlineData(IoOperation.Read, 0x80000006u, 0)] // the end of a folder's listing
    [InlineData(IoOperation.Write, 0xC01C0004u, 0)] // a filter turned down the fast route, the system asks again
    public void AFailureIsWhatTheProgramWouldCallOne(IoOperation operation, uint status, int failures)
    {
        MonitorEvidenceBuilder builder = WithApplication(out MonitorConclusion run);
        builder.Observed(On(300, 1000, IoOperation.Write, @"\Data.bin", 512));
        builder.Observed(On(301, 1000, operation, @"\Data.bin", status: status));

        MonitorEvidence evidence = builder.Conclude(Listened, run);

        Assert.Equal(failures, evidence.Files.Single().FailedOperationsOfApplication);
    }
}
