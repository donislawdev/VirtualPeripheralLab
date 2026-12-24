using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Xunit;

namespace Vpl.Core.Tests.Observation;

/// <summary>Which files a device lost, worked out from two maps of its files and the places it does not hold.</summary>
/// <remarks>
/// 🔴 A HARD RULE STANDS ON THIS (ADR-75), so both directions are held: a loss missed calls a device whole
/// that is not, and one invented accuses an application of losing data it kept.
/// </remarks>
public sealed class MediumComparisonTests
{
    private const int Sector = 512;

    [Fact]
    public void ADeviceThatKeptEverythingIsSaidToNeedNoCheck()
    {
        MediumEvidence medium = MediumComparison.Conclude(ReconnectReading.NotNeeded, Watched());

        Assert.Equal((MediumCheck.NotNeeded, 0L), (medium.Check, medium.BytesNotKept));
        Assert.Empty(medium.Files);
        Assert.Empty(medium.CheckReasons);
    }

    /// <summary>What differs lies in no file, so nothing of the application's was lost - and the bytes are still counted.</summary>
    [Fact]
    public void APlaceNoFileOwnsIsCountedAndNamesNobody()
    {
        FileMap map = Map(File("a.bin", 1024, new SectorRun(100, 2)));

        MediumEvidence medium = Conclude(map, map, Lost((7, 0), (102, 0)));

        Assert.Equal((MediumCheck.Complete, 1024L), (medium.Check, medium.BytesNotKept));
        Assert.Empty(medium.Files);
    }

    [Fact]
    public void AFileThatIsNotThereAnyMoreIsMissing()
    {
        FileMap before = Map(File("a.bin", 1024, new SectorRun(100, 2)), File("b.bin", 512, new SectorRun(200, 1)));

        MediumEvidence medium = Conclude(before, Map(File("b.bin", 512, new SectorRun(200, 1))), Lost((100, 0)));

        Assert.Equal(("a.bin", MediumFileState.Missing, (long?)null), Only(medium));
    }

    /// <summary>
    /// Measured 2026-12-23: a save that writes a new file and renames it over the old one comes back as the
    /// old one, with no sector of either file lost - only their names were.
    /// </summary>
    [Fact]
    public void ASaveThatWasUndoneShowsTheOldVersionAndTheTemporaryFile()
    {
        FileMap before = Map(File("report.txt", 2048, new SectorRun(300, 4)));
        FileMap after = Map(File("report.txt", 1024, new SectorRun(100, 2)), File("report.tmp", 2048, new SectorRun(300, 4)));

        MediumEvidence medium = Conclude(before, after, Lost((7, 0)));

        Assert.Equal(
            [("report.txt", MediumFileState.OtherVersion), ("report.tmp", MediumFileState.CameBack)],
            medium.Files.Select(file => (file.Path, file.State)));
    }

    /// <summary>The same length in another place is another version, and so is another content of a file kept inside the records.</summary>
    [Fact]
    public void AnotherPlaceOrAnotherContentInsideTheRecordsIsAnotherVersion()
    {
        FileMap before = Map(File("a.bin", 512, new SectorRun(300, 1)), Resident("small.txt", 1, 2, 3), Resident("same.txt", 9));
        FileMap after = Map(File("a.bin", 512, new SectorRun(100, 1)), Resident("small.txt", 1, 2, 4), Resident("same.txt", 9));

        MediumEvidence medium = Conclude(before, after, Lost((7, 0)));

        Assert.Equal(["a.bin", "small.txt"], medium.Files.Select(file => file.Path));
        Assert.All(medium.Files, file => Assert.Equal(MediumFileState.OtherVersion, file.State));
    }

    /// <summary>
    /// 🔴 Overwritten in place and lost: both maps are the same, so only the places the device does not hold
    /// say so. The byte is counted across the runs of a file in pieces.
    /// </summary>
    [Fact]
    public void ALostSectorInsideAFileIsDamageAtItsOwnByte()
    {
        FileMap map = Map(File("a.bin", 5 * Sector, new SectorRun(100, 2), new SectorRun(500, 3)));

        MediumEvidence medium = Conclude(map, map, Lost((501, 7), (502, 0)));

        Assert.Equal(("a.bin", MediumFileState.Damaged, (long?)((3 * Sector) + 7)), Only(medium));
    }

    /// <summary>🔴 The last sector is written whole, and what lies past the last byte of the file is nobody's.</summary>
    [Theory]
    [InlineData(99, 99L)]
    [InlineData(100, null)]
    [InlineData(511, null)]
    public void ADifferencePastTheEndOfTheFileIsNotDamage(int firstDifference, long? firstLost)
    {
        FileMap map = Map(File("a.bin", 100, new SectorRun(100, 8)));

        MediumEvidence medium = Conclude(map, map, Lost((100, firstDifference), (105, 0)));

        Assert.Equal(firstLost, medium.Files.SingleOrDefault()?.FirstLostByte);
        Assert.Equal(firstLost is null ? 0 : 1, medium.Files.Count);
    }

    /// <summary>A file system that refuses to open a file it opened before has lost it, and one it never opened proves nothing.</summary>
    [Fact]
    public void AFileWindowsCallsDamagedAfterwardsIsDamagedFromItsFirstByte()
    {
        MappedFile broken = new("a.bin", 512, Runs: null);

        Assert.Equal(
            ("a.bin", MediumFileState.Damaged, (long?)0),
            Only(Conclude(Map(File("a.bin", 512, new SectorRun(1, 1))), Map(broken), Lost((7, 0)))));
        Assert.Empty(Conclude(Map(broken), Map(File("a.bin", 512, new SectorRun(1, 1))), Lost((7, 0))).Files);
    }

    [Fact]
    public void NamesThatDifferOnlyInCaseAreOneFile() =>
        Assert.Empty(Conclude(
            Map(File("A.bin", 512, new SectorRun(1, 1))), Map(File("a.BIN", 512, new SectorRun(1, 1))), Lost((7, 0))).Files);

    /// <summary>🔴 A map cut short proves nothing about a file it does not hold.</summary>
    [Fact]
    public void AMapThatIsNotWholeNeverSaysAFileIsMissingOrCameBack()
    {
        FileMap whole = Map(File("a.bin", 512, new SectorRun(1, 1)));
        FileMap cut = new([], Damaged: false, [MediumCheckReason.TooManyFiles]);

        MediumEvidence missing = Conclude(whole, cut, Lost((7, 0)));
        MediumEvidence cameBack = Conclude(cut, whole, Lost((7, 0)));

        Assert.All([missing, cameBack], medium =>
        {
            Assert.Empty(medium.Files);
            Assert.Equal(MediumCheck.Incomplete, medium.Check);
            Assert.Equal([MediumCheckReason.TooManyFiles], medium.CheckReasons);
        });

        // What both maps hold is still compared.
        Assert.Single(Conclude(whole, cut with { Files = [File("a.bin", 9, new SectorRun(1, 1))] }, Lost((7, 0))).Files);
    }

    /// <summary>
    /// A folder damaged after the device came back took its files with it. One damaged before it hides files
    /// from both maps, so the check is not whole.
    /// </summary>
    [Fact]
    public void ADamagedFolderIsAFindingAfterwardsAndAGapBefore()
    {
        FileMap whole = Map(File("logs\\a.bin", 512, new SectorRun(1, 1)));
        FileMap damaged = new([], Damaged: true, []);

        MediumEvidence lost = Conclude(whole, damaged, Lost((7, 0)));

        Assert.Equal(MediumCheck.Complete, lost.Check);
        Assert.Equal(("logs\\a.bin", MediumFileState.Missing, (long?)null), Only(lost));

        MediumEvidence hidden = Conclude(damaged, whole, Lost((7, 0)));

        Assert.Equal((MediumCheck.Incomplete, 0), (hidden.Check, hidden.Files.Count));
        Assert.Equal([MediumCheckReason.FilesUnreadable], hidden.CheckReasons);
    }

    [Fact]
    public void MorePlacesThanCouldBeRememberedLeaveTheCheckIncomplete()
    {
        FileMap map = Map(File("a.bin", 512, new SectorRun(1, 1)));

        MediumEvidence medium = Conclude(map, map, Lost((7, 0)) with { Complete = false });

        Assert.Equal(MediumCheck.Incomplete, medium.Check);
        Assert.Equal([MediumCheckReason.TooManyPlaces], medium.CheckReasons);
    }

    [Fact]
    public void ACheckThatStoppedHalfwayWasNotMadeAndSaysWhy()
    {
        ReconnectReading[] halfway =
        [
            ReconnectReading.NotMade(MediumCheckReason.RunInterrupted, Lost((7, 0))),
            new(true, Lost((7, 0)), Map(), After: null, [MediumCheckReason.RunInterrupted]),
        ];

        Assert.All(halfway, reading =>
        {
            MediumEvidence medium = MediumComparison.Conclude(reading, Watched());

            Assert.Equal((MediumCheck.NotMade, 512L), (medium.Check, medium.BytesNotKept));
            Assert.Equal([MediumCheckReason.RunInterrupted], medium.CheckReasons);
        });

        Assert.Equal(0, MediumComparison.Conclude(ReconnectReading.NotMade(MediumCheckReason.NoFileSystem), null).BytesNotKept);
    }

    /// <summary>
    /// A hole in a sparse file has no place on the device, so nothing lost there is the file's - and the
    /// content after the hole is still counted from the start of the file.
    /// </summary>
    [Fact]
    public void AHoleInASparseFileLosesNothingAndStillCounts()
    {
        FileMap map = Map(File("sparse.bin", 3 * Sector, new SectorRun(10, 1), new SectorRun(SectorRun.Nowhere, 1), new SectorRun(11, 1)));

        Assert.Empty(Conclude(map, map, Lost((SectorRun.Nowhere, 0), (0, 0), (12, 0))).Files);
        Assert.Equal(("sparse.bin", MediumFileState.Damaged, (2 * Sector) + 5), Only(Conclude(map, map, Lost((11, 5)))));
    }

    /// <summary>
    /// 🔴 A file nobody was seen writing has an unknown writer even when the monitor saw everything: a hard
    /// link gives the application's own file a second name, and calling it somebody else's would clear a loss.
    /// </summary>
    [Fact]
    public void WhoseAFileIsComesFromTheMonitorAndItsSilenceProvesNothing()
    {
        FileMap before = Map([.. new[] { "Told.bin", "own.bin", "mapped.db", "second-name.bin", "theirs.bin" }
            .Select((name, index) => File(name, 512, new SectorRun(index, 1)))]);
        ApplicationFile[] written =
        [
            new("told.bin", FileWriter.Ended, WasTold: true),
            new("own.bin", FileWriter.StillRunning, WasTold: false),
            new("mapped.db", FileWriter.Unknown, WasTold: false),
        ];

        MediumEvidence seen = MediumComparison.Conclude(Read(before, Map(), Lost((9, 0))), Watched(written));

        // The application's own first, then by name.
        Assert.Equal(
            [
                ("Told.bin", FileWriter.Ended, true, true),
                ("own.bin", FileWriter.StillRunning, true, false),
                ("mapped.db", FileWriter.Unknown, null, false),
                ("second-name.bin", null, null, false),
                ("theirs.bin", null, false, false),
            ],
            seen.Files.Select(file => (file.Path, file.Writer, file.WrittenByApplication, file.ApplicationWasTold)));

        MediumEvidence partly = MediumComparison.Conclude(
            Read(before, Map(), Lost((9, 0))), Watched(written) with { Coverage = MonitorCoverage.Incomplete });

        Assert.Equal(
            [
                ("Told.bin", true, true), ("own.bin", true, null), ("mapped.db", null, null),
                ("second-name.bin", null, null), ("theirs.bin", (bool?)null, (bool?)null),
            ],
            partly.Files.Select(file => (file.Path, file.WrittenByApplication, file.ApplicationWasTold)));
    }

    /// <summary>
    /// 🔴 Two maps that agree prove nothing when the application's file is in neither: Windows had read the
    /// folder from the device again before the first of them.
    /// </summary>
    [Theory]
    [InlineData("gone.bin", false, true)]
    [InlineData("KEPT.bin", false, false)]
    [InlineData("kept.bin:notes", false, false)]
    [InlineData("gone.bin:notes", false, true)]
    [InlineData("refused.bin", true, false)]
    public void AFileOfTheApplicationThatWasGoneBeforeTheCheckIsSaid(string path, bool told, bool said)
    {
        FileMap map = Map(File("kept.bin", 512, new SectorRun(1, 1)));
        MonitorEvidence monitor = Watched(new ApplicationFile(path, FileWriter.Ended, told));

        MediumEvidence medium = MediumComparison.Conclude(Read(map, map, Lost((9, 0))), monitor);

        Assert.Equal(said ? [MediumCheckReason.FileGoneBeforeCheck] : [], medium.CheckReasons);
        Assert.Equal(said ? MediumCheck.Incomplete : MediumCheck.Complete, medium.Check);

        // A monitor that missed events may have missed the file's removal too.
        Assert.Empty(MediumComparison.Conclude(
            Read(map, map, Lost((9, 0))), monitor with { Coverage = MonitorCoverage.Incomplete }).CheckReasons);
    }

    /// <summary>
    /// A device the scenario pulled out has one map only, so the monitor says which files to look for. A file
    /// that is there is not called whole, and one nobody was told about is named - ADR-76.
    /// </summary>
    [Fact]
    public void AfterThePullOnlyTheFilesThatAreGoneAreNamed()
    {
        FileMap left = Map(File("KEPT.bin", 0), File("somebody-elses.bin", 512, new SectorRun(4, 1)));
        MonitorEvidence monitor = Watched(
            new ApplicationFile("kept.bin", FileWriter.Ended, WasTold: true),
            new ApplicationFile("kept.bin:notes", FileWriter.Ended, WasTold: false),
            new ApplicationFile("z-untold.bin", FileWriter.Ended, WasTold: false),
            new ApplicationFile("told.bin", FileWriter.StillRunning, WasTold: true),
            new ApplicationFile("a-mapped.db", FileWriter.Unknown, WasTold: false));

        MediumEvidence medium = MediumComparison.Conclude(ReconnectReading.AfterThePull(Lost((9, 0)), left), monitor);

        Assert.Equal((MediumCheck.Incomplete, 512L), (medium.Check, medium.BytesNotKept));
        Assert.Equal([MediumCheckReason.PulledOut], medium.CheckReasons);
        Assert.All(medium.Files, file => Assert.Equal((MediumFileState.Missing, (long?)null), (file.State, file.FirstLostByte)));
        Assert.Equal(
            [
                ("told.bin", FileWriter.StillRunning, true, true),
                ("z-untold.bin", FileWriter.Ended, true, false),
                ("a-mapped.db", FileWriter.Unknown, (bool?)null, (bool?)false),
            ],
            medium.Files.Select(file => (file.Path, file.Writer, file.WrittenByApplication, file.ApplicationWasTold)));
    }

    /// <summary>A volume that came back unreadable holds none of the files, which is the finding and not a gap.</summary>
    [Fact]
    public void AfterThePullAVolumeThatCannotBeReadHasLostEveryFile()
    {
        MediumEvidence medium = MediumComparison.Conclude(
            ReconnectReading.AfterThePull(Lost(), new FileMap([], Damaged: true, [])),
            Watched(new ApplicationFile("report.docx", FileWriter.Ended, WasTold: false)));

        Assert.Equal(("report.docx", MediumFileState.Missing, (long?)null), Only(medium));
    }

    /// <summary>
    /// 🔴 "None is missing" is a sentence the run has to be able to stand behind. With events missed, no monitor
    /// at all, or a map cut short, the check is one that was not made.
    /// </summary>
    [Fact]
    public void AfterThePullNothingIsSaidAboutFilesNobodyCouldCount()
    {
        MonitorEvidence monitor = Watched(new ApplicationFile("report.docx", FileWriter.Ended, WasTold: false));
        FileMap whole = Map();
        FileMap cut = whole with { Gaps = [MediumCheckReason.TooManyFiles] };

        MediumEvidence[] unknown =
        [
            MediumComparison.Conclude(ReconnectReading.AfterThePull(Lost(), whole), null),
            MediumComparison.Conclude(
                ReconnectReading.AfterThePull(Lost(), whole), monitor with { Coverage = MonitorCoverage.Incomplete }),
            MediumComparison.Conclude(ReconnectReading.AfterThePull(Lost(), cut), monitor),
        ];

        Assert.All(unknown, medium =>
        {
            Assert.Equal(MediumCheck.NotMade, medium.Check);
            Assert.Empty(medium.Files);
            Assert.Contains(MediumCheckReason.PulledOut, medium.CheckReasons);
        });
        Assert.Equal([MediumCheckReason.TooManyFiles, MediumCheckReason.PulledOut], unknown[^1].CheckReasons);
    }

    /// <summary>Every word the report uses, written out, so none changes because an enum was renamed.</summary>
    [Fact]
    public void TheWordsOfTheReportAreTheseAndEachIsItsOwn()
    {
        Assert.Equal(
            ["notNeeded", "complete", "incomplete", "notMade"],
            Enum.GetValues<MediumCheck>().Select(MediumWords.Of));
        Assert.Equal(
            [
                "runInterrupted", "noFileSystem", "volumeDidNotComeBack", "tooManyFiles", "filesUnreadable",
                "fileGoneBeforeCheck", "tooManyPlaces", "pulledOut",
            ],
            Enum.GetValues<MediumCheckReason>().Select(MediumWords.Of));
        Assert.Equal(
            ["missing", "otherVersion", "damaged", "cameBack"],
            Enum.GetValues<MediumFileState>().Select(MediumWords.Of));
    }

    private static (string Path, MediumFileState State, long? FirstLostByte) Only(MediumEvidence medium)
    {
        MediumFile file = Assert.Single(medium.Files);
        return (file.Path, file.State, file.FirstLostByte);
    }

    private static MediumEvidence Conclude(FileMap before, FileMap after, MediumDivergence lost) =>
        MediumComparison.Conclude(Read(before, after, lost), Watched());

    private static ReconnectReading Read(FileMap before, FileMap after, MediumDivergence lost) =>
        new(Needed: true, lost, before, after, []);

    private static FileMap Map(params MappedFile[] files) => new(files, Damaged: false, []);

    private static MappedFile File(string path, long size, params SectorRun[] runs) => new(path, size, runs);

    private static MappedFile Resident(string path, params byte[] content) => new(path, content.Length, [], content);

    private static MediumDivergence Lost(params (long Index, int FirstDifference)[] sectors) =>
        new(Sector, [.. sectors.Select(each => new DivergentSector(each.Index, each.FirstDifference))], Complete: true);

    private static MonitorEvidence Watched(params ApplicationFile[] files) =>
        new(MonitorCoverage.Complete, [], 0, 0, null, null, [], [], 0, new OutsideDeviceActivity(0, 0, 0))
        {
            ApplicationFiles = files,
            FilesOfOthers = new HashSet<string>(["theirs.bin"], StringComparer.OrdinalIgnoreCase),
        };
}
