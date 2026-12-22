using Xunit;

namespace Vpl.Cli.Tests;

/// <summary>
/// What a person reads on the diagnostic channel: filled in, and safe to look at.
/// </summary>
/// <remarks>
/// Two properties that had nothing measuring them until 2026-09-03, both of the same
/// family - the sentence a person reads is assembled from pieces, and one of the pieces
/// comes out of somebody else's file.
/// </remarks>
public sealed class DiagnosticChannelTests
{
    private const string LibraryScenario = "scenarios/dying-pendrive.yaml";

    /// <summary>
    /// 🔴 A SENTENCE WITH PLACEHOLDERS ARRIVES WITH THEM FILLED IN.
    /// </summary>
    /// <remarks>
    /// Rendering used to skip formatting entirely when a caller passed no arguments, so
    /// a call that forgot one printed the sentence with "{0}" still in it, to a person,
    /// as if that were the message. One such call was found in the run command - the
    /// same key was rendered with an argument by the create command two hundred lines
    /// away.
    ///
    /// The assertion is on the FILLED sentence rather than on the absence of a brace,
    /// because a repair that stripped braces would pass an absence check while still
    /// telling nobody how many steps were refused.
    /// </remarks>
    /// <remarks>
    /// ⚠️ THE ASSERTION WAS "3 of 3 steps were refused" UNTIL 2026-09-07 AND DECAYED WHEN
    /// THE PRESET'S FIRST STEP BECAME CARRIABLE. It was then matched as digits against the
    /// same preset, and DECAYED A SECOND TIME on 2026-09-12: the last blocker went, the
    /// preset runs whole, and a sentence about refused steps is no longer printed for it
    /// at all. Twice is a pattern rather than bad luck.
    ///
    /// 🔴 SO THE FIXTURE IS WRITTEN HERE AND ITS REFUSAL IS ONE NO SLICE CAN DELIVER.
    /// The step names a fault that is not in the catalogue, and the catalogue is a closed
    /// vocabulary (D20) - so no future version resolves it, and this cannot decay the way
    /// the two versions before it did. OBS-58 is the lesson being applied: a test needing
    /// an example of something incomplete has to WRITE one, because borrowing a hole from
    /// a released file turns a defect into an expectation.
    ///
    /// ⚠️ THE TWO NUMBERS DIFFER ON PURPOSE - one refused step of two. A formatter filling
    /// both placeholders from the same argument would pass "3 of 3" and fail this, which
    /// is a second regression the earlier fixtures could not see.
    /// </remarks>
    [Fact]
    public void ASentenceWithPlaceholdersReachesThePersonWithItsNumbersInIt()
    {
        using var scenario = new TemporaryPartlyRefusedTimeline();

        CommandResult result = CommandRunner.Run("run", scenario.Path);

        Assert.Contains("1 of 2 timeline steps", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>A scenario with one carriable step and one that can never be carried.</summary>
    /// <remarks>
    /// Written to the system temporary directory, never into the repository - the same
    /// rule the neighbouring fixture follows, and for the reason OBS-58 records: a
    /// deliberately incomplete file living beside the released scenarios is one somebody
    /// eventually runs, copies or fixes.
    /// </remarks>
    private sealed class TemporaryPartlyRefusedTimeline : IDisposable
    {
        public TemporaryPartlyRefusedTimeline()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"vpl-partly-refused-{Guid.NewGuid():N}.yaml");

            File.WriteAllText(
                Path,
                string.Join(
                    Environment.NewLine,
                    "scenarioSchema: 1",
                    string.Empty,
                    "meta:",
                    "  name: partly-refused",
                    "  description: one step this version carries and one it never will",
                    "  seed: 1",
                    string.Empty,
                    "device:",
                    "  sizeBytes: 16777216",
                    "  sectorSize: 512",
                    "  removable: true",
                    string.Empty,
                    "timeline:",
                    "  - on: { start: true }",
                    "    apply: write-error",
                    "  - on: { bytesWritten: 4000000 }",
                    "    apply: not-a-fault-in-the-catalogue"));
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }

    /// <summary>
    /// The negative control for the test above: no placeholder survives to the terminal.
    /// </summary>
    /// <remarks>
    /// Catches the other direction - a sentence that gained a placeholder nobody fills.
    /// The two together say the formatting happened AND that it was complete.
    /// </remarks>
    [Fact]
    public void NoUnfilledPlaceholderReachesThePerson()
    {
        CommandResult result = CommandRunner.Run("run", LibraryScenario);

        Assert.DoesNotContain("{0}", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("{1}", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// 🔴 A VALUE FROM A SCENARIO CANNOT MOVE THE CURSOR OF THE TERMINAL READING IT.
    /// </summary>
    /// <remarks>
    /// Scenarios arrive from strangers by design - the whole point of the format is that
    /// they travel between people. VerbatimDisplay was written for this exact risk and
    /// was used for one thing only, the launch command, while the refusal messages
    /// printed scenario text straight through.
    ///
    /// ⚠️ The assertion is that the RAW control character does not reach the channel.
    /// Asserting that some replacement is present instead would pass on a repair that
    /// deleted the character, and deletion makes a hostile value and an innocent one
    /// render identically - the failure VerbatimDisplay exists to prevent.
    /// </remarks>
    [Fact]
    public void AControlCharacterInARefusedValueNeverReachesTheTerminal()
    {
        // Built from code points. A text escape sequence can be normalised into the real
        // character before it reaches the code looking for it, which turns a check into
        // a no-op that reads as if it had worked.
        string hostile = "512" + (char)27 + "[31m" + (char)8;

        using var scenario = new TemporarySectorSize(hostile);

        CommandResult result = CommandRunner.Run("device", "preview", scenario.Path);

        Assert.NotEqual(0, result.ExitCode);

        Assert.DoesNotContain(
            ((char)27).ToString(),
            result.StandardError,
            StringComparison.Ordinal);

        Assert.DoesNotContain(
            ((char)8).ToString(),
            result.StandardError,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The same for the path itself. A file from an archive or a repository can be named anything,
    /// and a pipeline hands its name over without anybody reading it. Found by the fuzzing tests.
    /// </summary>
    [Fact]
    public void AControlCharacterInAPathNeverReachesTheTerminal()
    {
        CommandResult result = CommandRunner.Run("device", "preview", "no-such" + (char)27 + "[31m-file.yaml");

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("[31m-file.yaml", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(((char)27).ToString(), result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    /// The reader is TOLD the value was not what it looked like, rather than left to notice.
    /// </summary>
    [Fact]
    public void TheReaderIsToldWhenARefusedValueCarriesHiddenCharacters()
    {
        string hostile = "512" + (char)27 + "[31m";

        using var scenario = new TemporarySectorSize(hostile);

        CommandResult result = CommandRunner.Run("device", "preview", scenario.Path);

        Assert.Contains(
            "can change what a terminal shows",
            result.StandardError,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A scenario whose sector size is refused, carrying whatever text is given.
    /// </summary>
    /// <remarks>
    /// sectorSize is used rather than a label because it belongs to a closed vocabulary,
    /// so any value at all is refused and the refusal quotes the value back. Written to
    /// the system temporary directory, never into the repository.
    /// </remarks>
    private sealed class TemporarySectorSize : IDisposable
    {
        public TemporarySectorSize(string sectorSize)
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"vpl-verbatim-{Guid.NewGuid():N}.yaml");

            string quoted = sectorSize
                .Replace(((char)92).ToString(), "\\\\", StringComparison.Ordinal)
                .Replace(((char)34).ToString(), "\\\"", StringComparison.Ordinal)
                .Replace(((char)27).ToString(), "\\e", StringComparison.Ordinal)
                .Replace(((char)8).ToString(), "\\b", StringComparison.Ordinal);

            File.WriteAllText(
                Path,
                string.Join(
                    Environment.NewLine,
                    "scenarioSchema: 1",
                    string.Empty,
                    "meta:",
                    "  name: verbatim-display",
                    "  description: carries a sector size with characters a terminal obeys",
                    "  seed: 1",
                    string.Empty,
                    "device:",
                    "  sizeBytes: 16777216",
                    $"  sectorSize: \"{quoted}\"",
                    "  removable: true"));
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
