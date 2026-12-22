using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Observation.Tests;

/// <summary>
/// The joins that turn kernel events into named, finished operations, each one a measurement of the
/// reconnaissance of 2026-09-23 (M1).
/// </summary>
/// <remarks>
/// The join's output is read through the core's builder, so what is asserted is what the report
/// would carry. The application is process 1000, started by host 900.
/// </remarks>
public sealed class KernelFileJoinTests
{
    private const string Volume = @"\Device\HarddiskVolume7";
    private const int Host = 900;
    private const int Application = 1000;
    private const int SystemProcess = 4;
    private const int Stranger = 2000;

    /// <summary>IRP_NOCACHE, a request that goes past the cache.</summary>
    private const uint NoCache = 0x1;

    /// <summary>IRP_PAGING_IO with IRP_NOCACHE, as the system's paging writes carry them.</summary>
    private const uint PagingNoCache = 0x3;

    private readonly MonitorEvidenceBuilder builder = new(Host);
    private readonly KernelFileJoin join;
    private long clock = 100;

    public KernelFileJoinTests()
    {
        join = new KernelFileJoin(Volume, builder);
        Take(new KernelRecord
        {
            Kind = KernelEventKind.ProcessStart,
            ProcessId = Application,
            SequenceNumber = 11,
            ParentProcessId = Host,
            ParentSequenceNumber = 1,
            Name = @"\Device\HarddiskVolume3\Users\someone\writer.exe",
        });
    }

    [Fact]
    public void AnOperationIsNamedByItsFileObjectAndCountedWithTheBytesItsEndReports()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\logs\out.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA);
        End(irp: 2, bytes: 3000);

        MonitorEvidence evidence = Conclude();

        MonitoredFile file = Assert.Single(evidence.Files);
        Assert.Equal(@"logs\out.bin", file.Path);
        Assert.Equal(3000, file.BytesWrittenByApplication);
        Assert.Equal("writer.exe", Assert.Single(evidence.Processes).Image);
    }

    [Fact]
    public void AFileObjectForgetsItsNameAtCloseAndWhenItsAddressComesBackForAnotherVolume()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\a.bin");
        End(irp: 1);
        Operation(KernelEventKind.Close, irp: 2, fileObject: 0xA);
        End(irp: 2);
        Operation(KernelEventKind.Write, irp: 3, fileObject: 0xA);
        End(irp: 3, bytes: 10);

        Create(irp: 4, fileObject: 0xB, @"\Device\HarddiskVolume7\b.bin");
        End(irp: 4);
        Create(irp: 5, fileObject: 0xB, @"\Device\HarddiskVolume3\elsewhere.bin");
        End(irp: 5);
        Operation(KernelEventKind.Write, irp: 6, fileObject: 0xB);
        End(irp: 6, bytes: 20);

        MonitorEvidence evidence = Conclude();

        Assert.All(evidence.Files, file => Assert.Equal(0, file.BytesWrittenByApplication));
        Assert.Equal(30, evidence.OutsideDevice.BytesWritten);
    }

    [Fact]
    public void TheSystemsLaterWriteFromItsCacheIsNamedThroughTheFileKeyAndCountedOnlyAsReachingTheVolume()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\cached.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, fileKey: 0xF00);
        End(irp: 2, bytes: 4096);
        Operation(KernelEventKind.Close, irp: 3, fileObject: 0xA);
        End(irp: 3);
        Take(new KernelRecord { Kind = KernelEventKind.ProcessEnd, ProcessId = Application, SequenceNumber = 11, ExitCode = 0 });

        // The system writes with a file object of its own that no create ever named, as paging.
        Operation(KernelEventKind.Write, irp: 4, fileObject: 0xEEE, fileKey: 0xF00, process: SystemProcess, flags: PagingNoCache);
        End(irp: 4, bytes: 4096);

        MonitoredFile file = Assert.Single(Conclude().Files);

        Assert.Equal(4096, file.BytesWrittenByApplication);
        Assert.Equal(0, file.BytesWrittenByOthers);
        Assert.Equal(4096, file.BytesWrittenAfterApplicationEnded);
    }

    [Fact]
    public void AWriteIsCountedOnceWhenTheApplicationFlushesItThroughTheCache()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\data.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, fileKey: 0xF00);
        End(irp: 2, bytes: 65536);
        Operation(KernelEventKind.Write, irp: 3, fileObject: 0xA, fileKey: 0xF00, flags: PagingNoCache);
        End(irp: 3, bytes: 65536);
        Operation(KernelEventKind.Write, irp: 4, fileObject: 0xA, fileKey: 0xF00, flags: 0x1);
        End(irp: 4, bytes: 512);
        Take(new KernelRecord { Kind = KernelEventKind.ProcessEnd, ProcessId = Application, SequenceNumber = 11, ExitCode = 0 });

        MonitoredFile file = Assert.Single(Conclude().Files);

        Assert.Equal(65536 + 512, file.BytesWrittenByApplication);
        Assert.Equal(0, file.BytesWrittenAfterApplicationEnded);
    }

    [Fact]
    public void ARenamesOwnRequestEndsUnderTheNewName()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\save.tmp");
        End(irp: 1);
        Operation(KernelEventKind.Rename, irp: 2, fileObject: 0xA);
        Take(new KernelRecord
        {
            Kind = KernelEventKind.RenamePath,
            IssuerProcessId = Application,
            FileObject = 0xA,
            Name = @"\Device\HarddiskVolume7\save.dat",
        });
        End(irp: 2);

        Assert.Equal("save.dat", Assert.Single(Conclude().Files).Path);
    }

    [Fact]
    public void AFileKeyNamedForAnotherVolumeForgetsTheNameItHad()
    {
        Take(new KernelRecord { Kind = KernelEventKind.NameCreate, FileKey = 0xF00, Name = @"\Device\HarddiskVolume7\mine.bin" });
        Take(new KernelRecord { Kind = KernelEventKind.NameCreate, FileKey = 0xF00, Name = @"\Device\HarddiskVolume3\theirs.bin" });
        Operation(KernelEventKind.Write, irp: 1, fileObject: 0xEEE, fileKey: 0xF00, process: SystemProcess);
        End(irp: 1, bytes: 100);

        Assert.Empty(Conclude().Files);
    }

    [Fact]
    public void ARequestAddressUsedAgainBeforeItsEndIsAnOrphanNotAGluedOperation()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\a.bin");
        End(irp: 1);
        Operation(KernelEventKind.Read, irp: 2, fileObject: 0xA);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA);
        End(irp: 2, bytes: 64);
        End(irp: 2, bytes: 64);

        MonitoredFile file = Assert.Single(Conclude().Files);

        Assert.Equal(1, join.Orphans);
        Assert.Equal(1, join.UnmatchedEnds);
        Assert.Equal(64, file.BytesWrittenByApplication);
        Assert.Equal(0, file.BytesReadByApplication);
    }

    [Fact]
    public void AnOperationThatNeverEndsIsNeverCounted()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\a.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA);
        Operation(KernelEventKind.Write, irp: 0, fileObject: 0xA);

        MonitoredFile file = Assert.Single(Conclude().Files);

        Assert.Equal(0, file.BytesWrittenByApplication);
        Assert.Equal(1, join.Waiting);
        Assert.Equal(1, join.WithoutRequest);
    }

    [Fact]
    public void ANameOnAVolumeWhoseNumberOnlyStartsLikeOursIsSomebodyElses()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume70\a.bin");
        End(irp: 1);
        Create(irp: 2, fileObject: 0xB, @"\DEVICE\HARDDISKVOLUME7");
        End(irp: 2);

        MonitorEvidence evidence = Conclude();

        Assert.Equal(@"\", Assert.Single(evidence.Files).Path);
        Assert.Equal(1, evidence.OutsideDevice.FilesOpened);
    }

    [Fact]
    public void ARenameCarriesTheHistoryToTheNewPathAndADeletionIsKept()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\save.tmp");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA);
        End(irp: 2, bytes: 5);
        Take(new KernelRecord
        {
            Kind = KernelEventKind.RenamePath,
            IssuerProcessId = Application,
            FileObject = 0xA,
            Name = @"\Device\HarddiskVolume7\save.dat",
        });
        Operation(KernelEventKind.Write, irp: 3, fileObject: 0xA);
        End(irp: 3, bytes: 1);
        Take(new KernelRecord { Kind = KernelEventKind.DeletePath, IssuerProcessId = Application, Name = @"\Device\HarddiskVolume7\old.log" });

        MonitorEvidence evidence = Conclude();

        Assert.Equal(6, evidence.Files.Single(file => file.Path == "save.dat").BytesWrittenByApplication);
        Assert.True(evidence.Files.Single(file => file.Path == "old.log").Deleted);
        Assert.DoesNotContain(evidence.Files, file => file.Path == "save.tmp");
    }

    [Fact]
    public void WithoutAVolumeNothingIsNamedAndTheApplicationsWorkIsStillCounted()
    {
        var alone = new MonitorEvidenceBuilder(Host);
        var noVolume = new KernelFileJoin(null, alone);
        noVolume.Take(new KernelRecord
        {
            Kind = KernelEventKind.ProcessStart, Timestamp = 100, ProcessId = Application, SequenceNumber = 11,
            ParentProcessId = Host, ParentSequenceNumber = 1, Name = "writer.exe",
        });
        noVolume.Take(new KernelRecord { Kind = KernelEventKind.Create, Timestamp = 101, IssuerProcessId = Application, Irp = 1, FileObject = 0xA, Name = @"\Device\HarddiskVolume7\a.bin" });
        noVolume.Take(new KernelRecord { Kind = KernelEventKind.OperationEnd, Timestamp = 102, Irp = 1 });

        MonitorEvidence evidence = alone.Conclude(Listened, Ran);

        Assert.Empty(evidence.Files);
        Assert.Equal(1, evidence.OutsideDevice.FilesOpened);
    }

    private static readonly MonitorSessionFacts Listened = new(new RunInstant(1), new RunInstant(9_999), 0, 0, []);

    private static readonly MonitorConclusion Ran =
        new(new LaunchedProcess(Application, new RunInstant(50), new RunInstant(9_000)), new RunInstant(9_100), new RunInstant(9_200));

    /// <summary>
    /// Both arrive as an open and then pages nobody asked for. Only the open's own options say which is a
    /// folder's entries and which is a file somebody mapped into memory (OBS-120).
    /// </summary>
    [Fact]
    public void AFolderIsToldFromAMappedFileByWhatItsOpenAskedFor()
    {
        const uint directoryFileOverwritten = 0x05000021;
        const uint nonDirectoryFile = 0x05000060;

        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\logs", directoryFileOverwritten);
        End(irp: 1);
        Create(irp: 2, fileObject: 0xB, @"\Device\HarddiskVolume7\mapped.db", nonDirectoryFile);
        End(irp: 2);
        Operation(KernelEventKind.Write, irp: 3, fileObject: 0xA, process: SystemProcess, flags: PagingNoCache);
        End(irp: 3, bytes: 4096);
        Operation(KernelEventKind.Write, irp: 4, fileObject: 0xB, process: SystemProcess, flags: PagingNoCache);
        End(irp: 4, bytes: 8192);

        UnflushedFile left = Assert.Single(Conclude().Flushing.Unflushed);

        Assert.Equal(("mapped.db", 8192L, UnflushedWriter.Unknown), (left.Path, left.Bytes, left.Writer));
    }

    /// <summary>
    /// robocopy, Copy-Item, Explorer and .NET all copy through CopyFile, and since Windows 11 22H2 the
    /// kernel does the writing for it. The write then comes from the System process, on the file the
    /// application opened. The application copied the file, so the report has to say so.
    /// </summary>
    [Theory]
    [InlineData(0x0)]
    [InlineData(NoCache)]
    public void AFileTheSystemCopiesForTheApplicationIsWrittenByTheApplication(uint flags)
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\copy.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, process: SystemProcess, flags: flags);
        End(irp: 2, bytes: 5000);

        MonitorEvidence evidence = Conclude();

        MonitoredFile file = Assert.Single(evidence.Files);
        Assert.Equal((5000L, 0L), (file.BytesWrittenByApplication, file.BytesWrittenByOthers));
        Assert.Equal(5000, evidence.OnDevice.BytesWritten);
        UnflushedFile left = Assert.Single(evidence.Flushing.Unflushed);
        Assert.Equal(("copy.bin", 5000L), (left.Path, left.Bytes));
    }

    [Fact]
    public void AFileTheSystemCopiesForSomebodyElseStaysSomebodyElses()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\theirs.bin", process: Stranger);
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, process: SystemProcess);
        End(irp: 2, bytes: 5000);

        // The same address, now of a file the stranger opened after the application had closed its own.
        Create(irp: 3, fileObject: 0xB, @"\Device\HarddiskVolume7\ours.bin");
        End(irp: 3);
        Operation(KernelEventKind.Close, irp: 4, fileObject: 0xB);
        End(irp: 4);
        Create(irp: 5, fileObject: 0xB, @"\Device\HarddiskVolume7\theirs.bin", process: Stranger);
        End(irp: 5);
        Operation(KernelEventKind.Write, irp: 6, fileObject: 0xB, process: SystemProcess);
        End(irp: 6, bytes: 700);

        MonitoredFile theirs = Assert.Single(Conclude().Files, file => file.Path == "theirs.bin");

        Assert.Equal((0L, 5700L), (theirs.BytesWrittenByApplication, theirs.BytesWrittenByOthers));
    }

    /// <summary>A program that writes to a file it did not open itself, through a handle it was given, is still the writer.</summary>
    [Fact]
    public void OnlyTheSystemWorksForWhoeverOpenedTheFile()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume7\shared.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, process: Stranger);
        End(irp: 2, bytes: 5000);

        MonitoredFile file = Assert.Single(Conclude().Files);

        Assert.Equal((0L, 5000L), (file.BytesWrittenByApplication, file.BytesWrittenByOthers));
    }

    [Fact]
    public void ACopyMadeOutsideTheDeviceIsCountedAsTheApplicationsWorkThere()
    {
        Create(irp: 1, fileObject: 0xA, @"\Device\HarddiskVolume3\backup.bin");
        End(irp: 1);
        Operation(KernelEventKind.Write, irp: 2, fileObject: 0xA, process: SystemProcess);
        End(irp: 2, bytes: 5000);

        MonitorEvidence evidence = Conclude();

        Assert.Empty(evidence.Files);
        Assert.Equal(5000, evidence.OutsideDevice.BytesWritten);
    }

    private MonitorEvidence Conclude() => builder.Conclude(Listened, Ran);

    private void Create(ulong irp, ulong fileObject, string name, uint options = 0, int process = Application) => Take(new KernelRecord
    {
        Kind = KernelEventKind.Create,
        IssuerProcessId = process,
        Irp = irp,
        FileObject = fileObject,
        CreateOptions = options,
        Name = name,
    });

    private void Operation(KernelEventKind kind, ulong irp, ulong fileObject, ulong fileKey = 0, int process = Application, uint flags = 0) =>
        Take(new KernelRecord
        {
            Kind = kind,
            IssuerProcessId = process,
            Irp = irp,
            FileObject = fileObject,
            FileKey = fileKey,
            IoFlags = flags,
        });

    private void End(ulong irp, ulong bytes = 0, uint status = 0) => Take(new KernelRecord
    {
        Kind = KernelEventKind.OperationEnd,
        Irp = irp,
        ExtraInformation = bytes,
        Status = status,
    });

    private void Take(KernelRecord record)
    {
        record.Timestamp = clock++;
        join.Take(record);
    }
}
