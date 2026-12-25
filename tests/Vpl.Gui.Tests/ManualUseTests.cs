using Vpl.Application.Sessions;
using Vpl.Core.Observation;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>The lists of programs, errors and lost files on the manual screen.</summary>
public sealed class ManualUseTests
{
    private static readonly SessionState Quiet = ManualScreenTests.Healthy;

    [Theory]
    [InlineData("en", "An unknown program", "34 MB", "1.1 KB")]
    [InlineData("pl", "Nieznany program", "34 MB", "1,1 KB")]
    public void AProgramIsShownWithAmountsAPersonReads(string culture, string unknown, string written, string read)
    {
        ManualUse use = Of(culture, seen => seen with { Programs = [new ProgramOnDevice(null, 34L << 20, 1200, 3)] });

        Assert.Equal(new ProgramRow(unknown, written, read, "3"), Assert.Single(use.Programs));
        Assert.Empty(use.Notes);
    }

    [Fact]
    public void TheNewestErrorComesFirstAndSaysHowOftenItHappened()
    {
        ManualUse use = Of("en", seen => seen with
        {
            Troubles =
            [
                new DeviceTrouble("notepad", "a.txt", IoOperation.Write, DeviceErrors.Refused, CameLater: false, 3, 1, 3),
                new DeviceTrouble("robocopy", "b.txt", IoOperation.Write, DeviceErrors.Full, CameLater: true, 24, 2, 27),
            ],
        });

        Assert.StartsWith("robocopy was told that b.txt is saved", use.Errors[0], StringComparison.Ordinal);
        Assert.EndsWith("robocopy got no error.", use.Errors[0], StringComparison.Ordinal);
        Assert.Equal("notepad could not write to a.txt: the device reported an error (error 1117). It happened 3 times.", use.Errors[1]);
    }

    /// <summary>What is cut off the list is counted together with what was never put on it.</summary>
    [Fact]
    public void ALongListIsCutAndTheRestIsCounted()
    {
        ManualUse use = Of("en", seen => seen with
        {
            Troubles =
            [
                .. Enumerable.Range(1, ManualUse.MostErrors + 5).Select(number => new DeviceTrouble(
                    "notepad", $"{number}.txt", IoOperation.Write, DeviceErrors.Refused, CameLater: false, 1, number, number)),
            ],
            NotListed = 7,
        });

        Assert.Equal(ManualUse.MostErrors, use.Errors.Count);
        Assert.Contains($"{ManualUse.MostErrors + 5}.txt", use.Errors[0], StringComparison.Ordinal);
        Assert.Contains(use.Notes, note => note.Contains("12", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyListSaysWhy()
    {
        Assert.StartsWith("No program has written", Assert.Single(Of("en", seen => seen).Notes), StringComparison.Ordinal);
        Assert.StartsWith(
            "Some of what programs did was missed", Assert.Single(Of("en", seen => seen with { MissedSome = true }).Notes), StringComparison.Ordinal);
        Assert.EndsWith(
            "Access is denied.", Assert.Single(Of("en", _ => DeviceUseReading.NotWatching("Access is denied.")).Notes), StringComparison.Ordinal);
    }

    [Fact]
    public void LostFilesAreNamedAndTakeNoRoomWhenThereAreNone()
    {
        Assert.Empty(ManualUse.Of(Quiet, "en").Lost);
        Assert.EndsWith(": a.txt, b.txt", ManualUse.Of(Quiet with { LostFiles = ["a.txt", "b.txt"] }, "en").Lost, StringComparison.Ordinal);
    }

    /// <summary>The key of an error is made from its number, so only this can tell that one has no words.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void EveryErrorOfADeviceHasWords(string culture) => Assert.All(DeviceErrors.All, code =>
    {
        string words = UiStrings.Render(SessionMessageKeys.DeviceError(code), culture);
        Assert.NotEmpty(words);
        Assert.DoesNotContain("deviceError", words, StringComparison.Ordinal);
    });

    private static ManualUse Of(string culture, Func<DeviceUseReading, DeviceUseReading> seen) =>
        ManualUse.Of(Quiet with { Use = seen(Quiet.Use) }, culture);
}
