using Vpl.Core.Observation;
using Xunit;
using static Vpl.Core.Tests.Observation.RecordedEvents;

namespace Vpl.Core.Tests.Observation;

/// <summary>Who uses the device of a manual session and what goes wrong for them, from events alone - ADR-78.</summary>
/// <remarks>The shapes of the events are the ones tools/sondy/r2-sesja/stany recorded under real programs on 2026-12-24.</remarks>
public sealed class DeviceUseTests
{
    private const int Us = 900;
    private const int System = 4;
    private const int Copying = 1000;
    private const int Editor = 1100;
    private const uint Refused = 0xC0000185;
    private const uint WriteProtected = 0xC00000A2;
    private const uint NotFound = 0xC0000034;

    private readonly List<int> asked = [];
    private readonly DeviceUse use;
    private long clock = 100;

    public DeviceUseTests() => use = new DeviceUse(Us, processId =>
    {
        asked.Add(processId);
        return processId == Editor ? "notepad" : null;
    });

    // ----- who used it -------------------------------------------------------------------

    [Fact]
    public void EveryProgramIsNamedWithWhatItWroteAndRead()
    {
        use.Started(Start(50, Copying, 11, 1, 1, @"C:\Windows\System32\Robocopy.exe"));
        use.Started(Start(60, Copying + 4, 12, 1, 1, "robocopy.exe"));
        Does(Copying, IoOperation.Write, @"\a.bin", 3000);
        Does(Copying + 4, IoOperation.Write, @"\b.bin", 1000);
        Does(Editor, IoOperation.Read, @"\a.bin", 500);
        Does(Editor, IoOperation.Read, @"\a.bin", 500);

        DeviceUseReading read = use.Read(missedSome: false);

        // Two processes of one program are one program to a person, and one already running is asked about once.
        Assert.Equal([new("Robocopy", 4000, 0, 0), new("notepad", 0, 1000, 0)], read.Programs);
        Assert.Equal([Editor], asked);
        Assert.Empty(read.Troubles);
        Assert.True(read.IsWatching);
    }

    [Fact]
    public void AProgramThatEndedBeforeAnybodyCouldAskHasNoNameRatherThanANumber()
    {
        Does(5000, IoOperation.Write, @"\a.bin", 10);

        Assert.Null(Assert.Single(use.Read(missedSome: false).Programs).Name);
    }

    [Fact]
    public void WhatThisProgramDoesItselfAndWhatWindowsMovesIsNobodysUse()
    {
        Does(Us, IoOperation.Write, @"\ballast.bin", 5000);
        Pages(System, @"\a.bin", 4096);
        use.Observed(Elsewhere(clock++, Editor, IoOperation.Write, 700));

        Assert.Empty(use.Read(missedSome: false).Programs);
        Assert.Empty(use.FilesThatShouldBeThere());
    }

    // ----- what went wrong ---------------------------------------------------------------

    [Fact]
    public void ARefusalIsKeptOnceWithHowOftenItCame()
    {
        Does(Editor, IoOperation.Open, @"\a.txt", status: WriteProtected);
        Does(Editor, IoOperation.Open, @"\b.txt", status: WriteProtected);
        Does(Editor, IoOperation.Open, @"\a.txt", status: WriteProtected);

        DeviceUseReading read = use.Read(missedSome: false);

        Assert.Equal(
            [
                new("notepad", "a.txt", IoOperation.Open, DeviceErrors.WriteProtected, CameLater: false, Times: 2, Number: 1, Latest: 3),
                new("notepad", "b.txt", IoOperation.Open, DeviceErrors.WriteProtected, CameLater: false, Times: 1, Number: 2, Latest: 2),
            ],
            read.Troubles);
        Assert.Equal(3, Assert.Single(read.Programs).Failed);
    }

    /// <summary>robocopy on a fixed disk with write-error: it reported success, in its own process and in System alike.</summary>
    [Theory]
    [InlineData(Editor)]
    [InlineData(System)]
    public void DataWindowsAcceptedAndCouldNotStoreIsSaidToBeLostBehindTheBackOfTheProgram(int inProcess)
    {
        Does(Editor, IoOperation.Write, @"\a.bin", 3000);
        Pages(inProcess, @"\a.bin", status: Refused);
        Pages(inProcess, @"\a.bin", status: Refused);

        DeviceTrouble lost = Assert.Single(use.Read(missedSome: false).Troubles);

        Assert.Equal(new("notepad", "a.bin", IoOperation.Write, DeviceErrors.Refused, CameLater: true, Times: 2, Number: 1, Latest: 2), lost);
        Assert.Equal(0, Assert.Single(use.Read(missedSome: false).Programs).Failed);
    }

    [Fact]
    public void AProgramThatAskedForAFlushWasToldSoNothingWasLostBehindItsBack()
    {
        Does(Editor, IoOperation.Write, @"\a.bin", 3000);
        Pages(Editor, @"\a.bin", status: Refused);
        Does(Editor, IoOperation.Flush, @"\a.bin", status: Refused);

        DeviceTrouble told = Assert.Single(use.Read(missedSome: false).Troubles);
        Assert.Equal((IoOperation.Flush, false), (told.Operation, told.CameLater));

        // It went on writing without a flush, so from here on it knows nothing again.
        Does(Editor, IoOperation.Write, @"\a.bin", 3000);
        Pages(System, @"\a.bin", status: Refused);
        Assert.Contains(use.Read(missedSome: false).Troubles, trouble => trouble.CameLater);
    }

    [Fact]
    public void AMappedFileIsRefusedToTheProgramThatMappedIt()
    {
        Does(Editor, IoOperation.Open, @"\map.bin");
        Pages(Editor, @"\map.bin", status: Refused);

        DeviceTrouble told = Assert.Single(use.Read(missedSome: false).Troubles);
        Assert.Equal(("notepad", false), (told.Program, told.CameLater));
    }

    [Fact]
    public void WindowsOwnBookKeepingIsNoErrorOfAProgram()
    {
        use.Observed(new IoEvent(new(clock++), Editor, IoOperation.Open, @"\folder", 0, 0, Folder: true));
        Pages(System, @"\folder", status: Refused);
        Pages(System, @"\", status: Refused);
        Pages(System, @"\$Mft", status: Refused);
        Does(Editor, IoOperation.Open, @"\System Volume Information\x", status: WriteProtected);
        Does(System, IoOperation.Other, @"\a.bin", status: 0xC000026E);

        Assert.Empty(use.Read(missedSome: false).Troubles);
    }

    /// <summary>Every one of these came from a healthy device under robocopy, copy and PowerShell.</summary>
    [Theory]
    [InlineData(IoOperation.Open, NotFound)]
    [InlineData(IoOperation.Open, 0xC000003A)]
    [InlineData(IoOperation.Open, 0xC0000033)]
    [InlineData(IoOperation.Open, 0xC0000035)]
    [InlineData(IoOperation.Read, 0xC0000011)]
    [InlineData(IoOperation.Write, 0xC01C0004)]
    [InlineData(IoOperation.Open, 0xC0000022)]
    [InlineData(IoOperation.Open, 0xC0000043)]
    [InlineData(IoOperation.Other, 0x80000006)]
    public void AnOrdinaryAnswerOfWindowsIsNoErrorOfTheDevice(IoOperation operation, uint status)
    {
        Does(Editor, operation, @"\a.bin", status: status);

        Assert.Empty(use.Read(missedSome: false).Troubles);
    }

    [Theory]
    [InlineData(0xC0000185, 1117)]
    [InlineData(0xC000007F, 112)]
    [InlineData(0xC00000A2, 19)]
    [InlineData(0xC000000E, 433)]
    [InlineData(0xC00002B6, 433)]
    [InlineData(0xC00000C0, 55)]
    [InlineData(0xC000009D, 1167)]
    [InlineData(0xC0000098, 1006)]
    [InlineData(0xC0000013, 21)]
    [InlineData(0xC000026E, 21)]
    [InlineData(0x8000000F, 21)]
    [InlineData(0x80000010, 21)]
    [InlineData(0x80000016, 1110)]
    [InlineData(0x8000001C, 1110)]
    public void AnErrorOfTheDeviceHasTheNumberWindowsGivesIt(uint status, int code)
    {
        Does(Editor, IoOperation.Write, @"\a.bin", status: status);

        Assert.Equal(code, Assert.Single(use.Read(missedSome: false).Troubles).Code);
        Assert.Contains(code, DeviceErrors.All);
    }

    // ----- which files should be there ---------------------------------------------------

    [Fact]
    public void AFileIsExpectedUnderTheNameItEndedWithUntilSomebodyDeletesIt()
    {
        Does(Editor, IoOperation.Write, @"\report.tmp", 100);
        Pages(System, @"\report.tmp", status: Refused);
        _ = use.Renamed(Editor, @"\report.tmp", @"\report.txt");
        Does(Editor, IoOperation.Write, @"\gone.txt", 100);
        use.Deleted(Editor, @"\gone.txt");
        Does(Editor, IoOperation.Write, @"\kept.txt", 100);
        use.Deleted(Editor, @"\kept.txt");
        use.DeletionTakenBack(@"\kept.txt");

        Assert.Equal(["kept.txt", "report.txt"], use.FilesThatShouldBeThere().Order());
        Assert.Equal("report.txt", Assert.Single(use.Read(missedSome: false).Troubles).File);
    }

    [Fact]
    public void WhatNobodyWouldLookForIsNotExpected()
    {
        Does(Editor, IoOperation.Read, @"\only-read.txt", 100);
        Does(Editor, IoOperation.Write, @"\a.txt:Zone.Identifier", 100);
        Does(Editor, IoOperation.Write, @"\System Volume Information\WPSettings.dat", 100);

        Assert.Empty(use.FilesThatShouldBeThere());
    }

    [Fact]
    public void AFileKnownToBeGoneIsAskedAboutOnceAndExpectedAgainWhenItIsWrittenAnew()
    {
        Does(Editor, IoOperation.Write, @"\a.txt", 100);

        use.Forget(use.FilesThatShouldBeThere());
        Assert.Empty(use.FilesThatShouldBeThere());

        // A program that only looks for it does not bring it back, and one that writes it does.
        Does(Editor, IoOperation.Open, @"\a.txt", status: NotFound);
        Assert.Empty(use.FilesThatShouldBeThere());
        Does(Editor, IoOperation.Open, @"\a.txt");
        Assert.Empty(use.FilesThatShouldBeThere());
        Does(Editor, IoOperation.Write, @"\a.txt", 100);
        Assert.Equal(["a.txt"], use.FilesThatShouldBeThere());
    }

    // ----- limits ------------------------------------------------------------------------

    [Fact]
    public void ALongSessionKeepsAsMuchAsAPersonCanReadAndCountsTheRest()
    {
        for (int each = 0; each < DeviceUse.TroubleLimit + 7; each++)
        {
            Does(Editor, IoOperation.Open, $@"\{each}.txt", status: WriteProtected);
        }

        for (int each = 1; each <= DeviceUse.ProgramLimit + 2; each++)
        {
            use.Started(Start(clock++, 20_000 + each, 100 + each, 1, 1, $"program{each}.exe"));
            Does(20_000 + each, IoOperation.Write, @"\a.bin", 1);
        }

        DeviceUseReading read = use.Read(missedSome: false);

        Assert.Equal(DeviceUse.TroubleLimit, read.Troubles.Count);
        Assert.Equal(DeviceUse.ProgramLimit, read.Programs.Count);

        // The seven errors over the limit, and three programs, because the editor took one of the places.
        Assert.Equal(10, read.NotListed);
    }

    private void Does(int processId, IoOperation operation, string path, long bytes = 0, uint status = 0) =>
        use.Observed(On(clock++, processId, operation, path, bytes, status, IoRoute.Cached));

    /// <summary>Windows moves what it kept in memory to the device, in the name of this process.</summary>
    private void Pages(int processId, string path, long bytes = 0, uint status = 0) =>
        use.Observed(On(clock++, processId, IoOperation.Write, path, bytes, status, IoRoute.Paging));
}
