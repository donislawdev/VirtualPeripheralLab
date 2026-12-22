using System.Text.Json;
using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>A path is shown with the letters it has, on a console of any language.</summary>
/// <remarks>
/// Almost every console starts in a code page of 256 characters, and which one depends on the language of
/// Windows. A machine can also be set to UTF-8, where every letter fits and nothing here would be tested.
/// So each test puts the console in code page 437, the one of an English Windows, whatever it runs on.
/// </remarks>
public sealed class ConsoleLettersTests : IDisposable
{
    private const string NoSuchFile = "Łódź Ωμέγα Жук";

    private const int EnglishWindows = 437;

    private readonly string folder = Directory.CreateTempSubdirectory("vpl-letters-").FullName;

    public void Dispose() => Directory.Delete(this.folder, recursive: true);

    [Fact]
    public void AConsoleShowsEveryLetterOfAPath()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has a console with a code page.");

        HiddenConsole.Shown shown = InEnglishConsole($"{Tool} run \"{NoSuchFile}\"");

        Assert.Equal(3, shown.ExitCode);
        Assert.Contains(NoSuchFile, shown.Screen, StringComparison.Ordinal);
    }

    /// <summary>A console shared with a shell and the application under test goes on as it was.</summary>
    [Fact]
    public void TheCodePageOfTheConsoleStaysAsItWas()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has a console with a code page.");

        string after = Path.Combine(this.folder, "after.txt");
        InEnglishConsole($"{Tool} run \"{NoSuchFile}\" & chcp > \"{after}\"");

        Assert.Contains("437", File.ReadAllText(after), StringComparison.Ordinal);
    }

    /// <summary>The report in a file and the messages on the screen, which is how a report is saved.</summary>
    [Fact]
    public void AReportSentToAFileIsStillPlainTextWhileTheScreenShowsEveryLetter()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has a console with a code page.");

        string scenario = Path.Combine(this.folder, NoSuchFile + ".yaml");
        File.WriteAllLines(scenario, ScenarioFixture.Header);
        string report = Path.Combine(this.folder, "report.json");

        HiddenConsole.Shown shown = InEnglishConsole($"{Tool} run \"{scenario}\" > \"{report}\"");

        byte[] saved = File.ReadAllBytes(report);
        Assert.Contains("Scenario accepted", shown.Screen, StringComparison.Ordinal);
        Assert.Equal((byte)'{', saved[0]);
        Assert.DoesNotContain((byte)0, saved);
        using JsonDocument read = JsonDocument.Parse(saved);
    }

    /// <summary>Messages sent to a file keep the console's code page, which is what a shell reads them in.</summary>
    [Fact]
    public void MessagesSentToAFileKeepTheirEncoding()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has a console with a code page.");

        string messages = Path.Combine(this.folder, "messages.txt");
        InEnglishConsole($"{Tool} run missing.yaml 2> \"{messages}\"");

        byte[] saved = File.ReadAllBytes(messages);
        Assert.NotEmpty(saved);
        Assert.DoesNotContain((byte)0, saved);
        Assert.InRange(saved[0], (byte)'A', (byte)'Z');
    }

    private HiddenConsole.Shown InEnglishConsole(string commands) =>
        HiddenConsole.Run(EnglishWindows, commands, this.folder);

    private static string Tool => $"\"{Path.Combine(AppContext.BaseDirectory, "vpl.exe")}\"";
}
