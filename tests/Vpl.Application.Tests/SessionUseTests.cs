using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Application.Tests.Fakes;
using Vpl.Core;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>What a manual session tells about the programs on its device, and about the files they lose - ADR-78.</summary>
[Collection(UseCaseCollection.Name)]
public sealed class SessionUseTests : IDisposable
{
    private readonly EventLog log = new();
    private readonly RecordingNarrator narrator;
    private readonly FakeExecutor executor;
    private readonly RunInterruption interruption = new();
    private readonly ScriptedWatcher watcher;
    private readonly List<SessionState> shown = [];
    private readonly ScriptedInbox person = new(SessionDevice.Usual);

    public SessionUseTests()
    {
        narrator = new RecordingNarrator(log);
        executor = new FakeExecutor(log);
        watcher = new ScriptedWatcher(log);
    }

    public void Dispose()
    {
        interruption.Dispose();
        LastResort.Forget();
    }

    [Fact]
    public void TheWatchBeginsWithTheReadyDeviceAndEndsBeforeItIsGone()
    {
        Run(person.Types("release"));

        log.RequireInOrder(
            "watch:prepare",
            "watch:start",
            "say:" + SessionMessageKeys.DeviceReady,
            "watch:dispose",
            "executor:dispose");
        Assert.Equal([@"\Device\HarddiskVolume9"], watcher.Followed);
    }

    [Fact]
    public void AnErrorIsSaidOnceUntilAFaultIsSwitchedOnAgain()
    {
        Run(person
            .Meanwhile(() => watcher.Meets(Refused(1, "a.txt")))
            .Meanwhile(() => watcher.Meets(Refused(2, "b.txt")))
            .Meanwhile(() => watcher.Meets(Refused(1, "a.txt")))
            .Types("write-error")
            .Meanwhile(() => watcher.Meets(Refused(2, "b.txt")))
            .Types("release"));

        Assert.Equal(["a.txt", "b.txt"], SaidAbout(SessionMessageKeys.CouldNotWrite));
    }

    /// <summary>Another error, or the same one for another program, is news of its own.</summary>
    [Fact]
    public void EachProgramAndEachErrorIsSaidOnItsOwn()
    {
        Run(person
            .Meanwhile(() => watcher.Meets(Refused(1, "a.txt")))
            .Meanwhile(() => watcher.Meets(Refused(2, "b.txt") with { Code = DeviceErrors.Full }))
            .Meanwhile(() => watcher.Meets(Refused(3, "c.txt") with { Program = null }))
            .Types("release"));

        Assert.Equal(["a.txt", "b.txt", "c.txt"], SaidAbout(SessionMessageKeys.CouldNotWrite));
    }

    /// <summary>
    /// 🔴 "It does not know about it" has to be true when it is said. A program that flushes hears of the loss a
    /// moment after Windows met it, so the sentence waits for one more look.
    /// </summary>
    [Fact]
    public void ALossIsSaidOneLookLaterUnlessTheProgramHeardOfIt()
    {
        Run(person
            .Meanwhile(() => watcher.Meets(LostLater(1, "told.txt")))
            .Meanwhile(() => watcher.TakesBack(1))
            .Meanwhile(() => watcher.Meets(LostLater(2, "silent.txt")))
            .Meanwhile(() => Assert.Empty(SaidAbout(SessionMessageKeys.LostBehindItsBack)))
            .Types("release"));

        Assert.Equal(["silent.txt"], SaidAbout(SessionMessageKeys.LostBehindItsBack));
    }

    /// <summary>Windows tries a lost write again and again, so it is newer at every look. It must be said all the same.</summary>
    [Fact]
    public void ALossThatKeepsHappeningIsStillSaid()
    {
        for (int look = 0; look < 4; look++)
        {
            _ = person.Meanwhile(() => watcher.Meets(LostLater(1, "silent.txt")));
        }

        Run(person.Types("release"));

        Assert.Equal(["silent.txt"], SaidAbout(SessionMessageKeys.LostBehindItsBack));
    }

    [Fact]
    public void TheScreenKeepsTheLastErrorUntilTheDeviceIsRepaired()
    {
        Run(person
            .Types("write-error")
            .Meanwhile(() => watcher.Meets(Refused(1, "a.txt")))
            .Types("status")
            .Types("healthy")
            .Types("release"));

        Assert.Contains(shown, state => state is { Acting: not null, News.Key: SessionMessageKeys.CouldNotWrite });
        Assert.Null(shown[^1].News);
        _ = Assert.Single(shown[^1].Use.Troubles);
    }

    /// <summary>Windows tells late, and an error said after the repair would look like one of a healthy device.</summary>
    [Theory]
    [InlineData("write-error", SessionMessageKeys.DeviceHealthy)]
    [InlineData("abrupt-disconnect", SessionMessageKeys.DeviceBack)]
    public void AnErrorOnItsWayIsSaidBeforeTheDeviceIsWellAgain(string fault, string wellAgain)
    {
        Run(person
            .Types(fault)
            .Meanwhile(() => watcher.StillOnTheWay = Refused(1, "a.txt"))
            .Types("healthy")
            .Types("release"));

        log.RequireInOrder("say:" + SessionMessageKeys.CouldNotWrite, "say:" + wellAgain);
    }

    [Fact]
    public void AListOfProgramsHoldsWhatHasJustHappened()
    {
        Run(person
            .Meanwhile(() => watcher.StillOnTheWay = Refused(1, "a.txt"))
            .Types("programs")
            .Types("release"));

        Assert.True(narrator.Said(SessionMessageKeys.TroublesHeading));
    }

    /// <summary>A loss waits for one more look, and the last one has none after it.</summary>
    [Fact]
    public void TheEndOfASessionSaysWhatWasStillOnItsWay()
    {
        Run(person
            .Meanwhile(() => watcher.StillOnTheWay = LostLater(1, "silent.txt"))
            .Types("release"));

        Assert.Equal(["silent.txt"], SaidAbout(SessionMessageKeys.LostBehindItsBack));
    }

    [Fact]
    public void TheFolderWithoutANameIsToldInWords()
    {
        NarratorLine line = SessionText.Of(Refused(1, @"\"));

        Assert.Equal(SessionMessageKeys.RootFolder, Assert.IsType<NarratorLine>(line.Arguments[1]).Key);
    }

    [Fact]
    public void FilesThatDidNotSurviveThePullAreNamed()
    {
        watcher.Expected = ["b.txt", "a.txt", "whole.txt"];
        executor.Gone = ["b.txt", "a.txt"];

        Run(person.Types("abrupt-disconnect").Types("healthy").Types("release"));

        log.RequireInOrder(
            "watch:expected",
            "executor:make-healthy",
            "say:" + SessionMessageKeys.DeviceBack,
            "watch:follow",
            "executor:look-for-files",
            "say:" + SessionMessageKeys.FilesGone);
        Assert.Equal(["2", "3", "a.txt, b.txt"], narrator.The(SessionMessageKeys.FilesGone).Arguments);
        Assert.Equal(["a.txt", "b.txt"], shown[^1].LostFiles);
        Assert.Equal(["b.txt", "a.txt"], watcher.Forgotten);
    }

    [Fact]
    public void ALongListOfLostFilesIsCutInTheSentenceAndWholeInTheState()
    {
        string[] files = [.. Enumerable.Range(0, 9).Select(number => $"{number}.txt")];
        watcher.Expected = files;
        executor.Gone = files;

        Run(person.Types("abrupt-disconnect").Types("healthy").Types("release"));

        Assert.Equal("0.txt, 1.txt, 2.txt, 3.txt, 4.txt, ...", narrator.The(SessionMessageKeys.FilesGone).Arguments[2]);
        Assert.Equal(files, shown[^1].LostFiles);
    }

    public static TheoryData<string[]?, string[]?, string?> Returns => new()
    {
        { ["a.txt"], [], SessionMessageKeys.FilesAllThere },
        { ["a.txt"], null, SessionMessageKeys.FilesNotChecked },
        { null, [], SessionMessageKeys.FilesNotChecked },
        { [], [], null },
    };

    /// <summary>What could not be checked is never told as "all there", and nothing is said about no files.</summary>
    [Theory]
    [MemberData(nameof(Returns))]
    public void AReturnSaysOnlyWhatWasLookedAt(string[]? expected, string[]? gone, string? sentence)
    {
        watcher.Expected = expected;
        executor.Gone = gone;

        Run(person.Types("abrupt-disconnect").Types("healthy").Types("release"));

        string[] said = [SessionMessageKeys.FilesAllThere, SessionMessageKeys.FilesGone, SessionMessageKeys.FilesNotChecked];
        Assert.Equal(sentence is null ? [] : [sentence], said.Where(narrator.Said));
        Assert.Empty(shown[^1].LostFiles);
    }

    [Fact]
    public void ASessionNobodyCanWatchSaysSoAndGoesOn()
    {
        watcher.Seen = DeviceUseReading.NotWatching("Access is denied.");
        watcher.Expected = null;

        Run(person.Types("write-error").Types("programs").Types("release"));

        Assert.Equal(2, narrator.Lines.Count(line => line.Key == SessionMessageKeys.NotWatched));
        Assert.True(narrator.Said(SessionMessageKeys.FaultActs));
        Assert.False(shown[^1].Use.IsWatching);
    }

    [Fact]
    public void ProgramsAreListedWithEverythingKnownAboutThem()
    {
        watcher.Seen = watcher.Seen with
        {
            MissedSome = true,
            Programs = [new ProgramOnDevice("robocopy", 4096, 512, 2), new ProgramOnDevice(null, 1, 0, 0)],
            NotListed = 3,
        };
        watcher.Expected = ["gone.txt"];
        executor.Gone = ["gone.txt"];

        Run(person
            .Types("abrupt-disconnect")
            .Types("healthy")
            .Meanwhile(() => watcher.Meets(Refused(1, "a.txt")))
            .Types("programs")
            .Types("release"));

        log.RequireInOrder(
            "say:" + SessionMessageKeys.WatchedInPart,
            "say:" + SessionMessageKeys.ProgramsHeading,
            "say:" + SessionMessageKeys.TroublesHeading,
            "say:" + SessionMessageKeys.TroubleLine,
            "say:" + SessionMessageKeys.NotAllListed,
            "say:" + SessionMessageKeys.LostHeading);
        NarratorLine[] programs = [.. narrator.Lines.Where(line => line.Key == SessionMessageKeys.ProgramLine)];
        Assert.Equal(["robocopy", "4096", "512", "2"], programs[0].Arguments);
        Assert.Equal(SessionMessageKeys.SomeProgram, Assert.IsType<NarratorLine>(programs[1].Arguments[0]).Key);
    }

    [Fact]
    public void NobodyOnTheDeviceIsSaidInWords()
    {
        Run(person.Types("programs").Types("release"));

        Assert.True(narrator.Said(SessionMessageKeys.NobodyUsedIt));
        Assert.False(narrator.Said(SessionMessageKeys.ProgramsHeading));
        Assert.False(narrator.Said(SessionMessageKeys.TroublesHeading));
    }

    [Theory]
    [InlineData(IoOperation.Open, false, SessionMessageKeys.CouldNotOpen)]
    [InlineData(IoOperation.Read, false, SessionMessageKeys.CouldNotRead)]
    [InlineData(IoOperation.Write, false, SessionMessageKeys.CouldNotWrite)]
    [InlineData(IoOperation.Flush, false, SessionMessageKeys.CouldNotFlush)]
    [InlineData(IoOperation.Other, false, SessionMessageKeys.CouldNotChange)]
    [InlineData(IoOperation.Write, true, SessionMessageKeys.LostBehindItsBack)]
    public void EveryOperationHasASentenceOfItsOwn(IoOperation operation, bool later, string key)
    {
        NarratorLine line = SessionText.Of(Refused(1, "a.txt") with { Operation = operation, CameLater = later });

        Assert.Equal(key, line.Key);
        Assert.Equal(("notepad", "a.txt", "1117"), (line.Arguments[0], line.Arguments[1], line.Arguments[3]));
        Assert.Equal(SessionMessageKeys.DeviceError(1117), Assert.IsType<NarratorLine>(line.Arguments[2]).Key);
    }

    private static DeviceTrouble Refused(int number, string file) =>
        new("notepad", file, IoOperation.Write, DeviceErrors.Refused, CameLater: false, 1, number, 0);

    private static DeviceTrouble LostLater(int number, string file) => Refused(number, file) with { CameLater = true };

    private string[] SaidAbout(string key) =>
        [.. narrator.Lines.Where(line => line.Key == key).Select(line => (string)line.Arguments[1]!)];

    private void Run(ISessionInbox inbox) => Assert.Equal(
        ExitCode.Ok,
        new ManualSession(
            narrator,
            interruption,
            executor.Factory(),
            new SessionInstruments(new ScriptedRunLock(log), new HeldTime(), new ScriptedStore(), watcher))
            .Run(SessionDevice.Usual, inbox, shown.Add));
}
