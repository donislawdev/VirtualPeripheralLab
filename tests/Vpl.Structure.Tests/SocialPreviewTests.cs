using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The picture shown for a shared link to the repository says what the repository says today.
/// </summary>
/// <remarks>
/// 🔴 THE ONE IMAGE ITS AUTHOR NEVER SEES IN USE. It appears in somebody else's feed after
/// the link was shared, so a number that went stale there is found by a stranger, not by
/// the maintainer. The picture carries the facts it was drawn from as a PNG text entry,
/// and this test works them out from the repository again: how many faults the core can
/// inject, the steps of the scenario on the picture, and the real run the README quotes.
/// A difference means the picture has to be drawn again and uploaded again.
///
/// The check is a function over text, so its canaries feed it a number that moved and a
/// fault that was added, and require it to say so. The test over the real files then
/// proves only that the committed picture is current, which is all it is for.
///
/// ⚠️ WHAT THIS DOES NOT SEE, named rather than left to be discovered. The words that are
/// not numbers - the headline, the lead and the points - are compared with nothing, and
/// neither are the colours. The copy GitHub shows is uploaded by hand and lives only in
/// the repository settings, so this proves the committed file is current, not the
/// uploaded one.
/// </remarks>
public sealed partial class SocialPreviewTests
{
    /// <summary>The picture, relative to the repository root.</summary>
    private const string PictureFile = ".github/social-preview/social-preview.png";

    /// <summary>The PNG text entry that carries the facts the picture was drawn from.</summary>
    private const string FactsKey = "vpl-card-facts";

    /// <summary>The eight bytes every PNG file starts with.</summary>
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];

    [Fact]
    public void ThePictureSaysWhatTheRepositorySaysToday()
    {
        string root = ProjectGraph.RepositoryRoot();
        string? carried = FactsCarriedBy(File.ReadAllBytes(Path.Combine(root, PictureFile)));
        Assert.True(
            carried is not null,
            $"{PictureFile} carries no '{FactsKey}' text entry, so nothing says what it was "
            + "drawn from. Draw it again.");

        IReadOnlyList<string> differences = Differences(
            carried!,
            File.ReadAllText(Path.Combine(root, "src", "Vpl.Core", "Devices", "FaultNames.cs"), Encoding.UTF8),
            File.ReadAllText(Path.Combine(root, "scenarios", "dying-pendrive.yaml"), Encoding.UTF8),
            File.ReadAllText(Path.Combine(root, "README.md"), Encoding.UTF8));

        Assert.True(
            differences.Count == 0,
            $"{PictureFile} is out of date. {string.Join(" ", differences)} Draw it again, as the "
            + "README beside it says, and upload it again under Settings, General, Social preview.");
    }

    [Fact]
    public void TheCheckIsQuietWhenNothingMovedAndReportsANumberThatDid()
    {
        Assert.Empty(Differences(SampleCarried, SampleFaultNames, SampleScenario, SampleReadme));

        string moved = SampleReadme.Replace("delayed operations: 242.", "delayed operations: 243.", StringComparison.Ordinal);
        IReadOnlyList<string> differences = Differences(SampleCarried, SampleFaultNames, SampleScenario, moved);

        string only = Assert.Single(differences);
        Assert.Contains("operations delayed", only, StringComparison.Ordinal);
        Assert.Contains("242", only, StringComparison.Ordinal);
        Assert.Contains("243", only, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckReportsAFaultTheCoreGainedAndAStepTheScenarioChanged()
    {
        string sevenFaults = SampleFaultNames + "\n    public const string SlowMotion = \"slow-motion\";";
        string laterStep = SampleScenario.Replace("bytesWritten: 4000000", "bytesWritten: 5000000", StringComparison.Ordinal);

        IReadOnlyList<string> differences = Differences(SampleCarried, sevenFaults, laterStep, SampleReadme);

        Assert.Equal(2, differences.Count);
        Assert.Contains(differences, d => d.Contains("faults", StringComparison.Ordinal) && d.Contains('7'));
        Assert.Contains(differences, d => d.Contains("5000000 write-error", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCheckSaysSoWhenTheReadmeNoLongerQuotesTheRun()
    {
        string withoutRun = SampleReadme.Replace("The application ended with code 7.", string.Empty, StringComparison.Ordinal);

        string only = Assert.Single(Differences(SampleCarried, SampleFaultNames, SampleScenario, withoutRun));
        Assert.Contains("exit code", only, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReaderFindsTheFactsEntryAndNothingElse()
    {
        Assert.Equal("{\"a\":1}", FactsCarriedBy(Png(("tEXt", Text(FactsKey, "{\"a\":1}")))));
        Assert.Null(FactsCarriedBy(Png(("tEXt", Text("Software", "{\"a\":1}")))));
        Assert.Null(FactsCarriedBy([1, 2, 3]));

        // A chunk that claims more bytes than the file has ends the search instead of reading past the end.
        byte[] truncated = Png(("tEXt", Text(FactsKey, "{\"a\":1}")));
        Assert.Null(FactsCarriedBy(truncated[..(truncated.Length - 20)]));
    }

    /// <summary>Returns the text of the facts entry, or null when the file is not a PNG or has none.</summary>
    internal static string? FactsCarriedBy(byte[] png)
    {
        if (png.Length < PngSignature.Length || !png.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
        {
            return null;
        }

        int at = PngSignature.Length;
        while (at + 8 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            string type = Encoding.ASCII.GetString(png, at + 4, 4);
            int data = at + 8;
            if (length < 0 || data + length > png.Length)
            {
                return null;
            }

            if (type == "tEXt")
            {
                ReadOnlySpan<byte> chunk = png.AsSpan(data, length);
                int nul = chunk.IndexOf((byte)0);
                if (nul > 0 && Encoding.Latin1.GetString(chunk[..nul]) == FactsKey)
                {
                    return Encoding.Latin1.GetString(chunk[(nul + 1)..]);
                }
            }

            at = data + length + 4;
        }

        return null;
    }

    /// <summary>Every way the facts a picture carries differ from the ones the repository gives today.</summary>
    internal static IReadOnlyList<string> Differences(string carried, string faultNames, string scenario, string readme)
    {
        var problems = new List<string>();
        Facts? drawn = Parse(carried, problems);
        Facts? today = FromRepository(faultNames, scenario, readme, problems);
        if (drawn is null || today is null)
        {
            return problems;
        }

        Compare("the number of faults", drawn.FaultCount, today.FaultCount, problems);
        Compare("the steps of the scenario", drawn.Steps, today.Steps, problems);
        Compare("operations delayed", drawn.Delayed, today.Delayed, problems);
        Compare("writes refused", drawn.Refused, today.Refused, problems);
        Compare("bytes the application wrote", drawn.AppBytes, today.AppBytes, problems);
        Compare("operations the application failed", drawn.AppFailed, today.AppFailed, problems);
        Compare("the application's exit code", drawn.ExitCode, today.ExitCode, problems);
        return problems;
    }

    private static void Compare<T>(string what, T drawn, T today, List<string> problems)
    {
        if (!EqualityComparer<T>.Default.Equals(drawn, today))
        {
            problems.Add($"It shows {drawn} for {what}, and the repository says {today}.");
        }
    }

    private static Facts? Parse(string carried, List<string> problems)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(carried);
            JsonElement root = json.RootElement;
            JsonElement run = root.GetProperty("run");
            string steps = string.Join(", ", root.GetProperty("steps").EnumerateArray().Select(
                s => $"{s.GetProperty("bytesWritten").GetInt64()} {s.GetProperty("fault").GetString()}"));
            return new Facts(
                root.GetProperty("faultCount").GetInt32(),
                steps,
                run.GetProperty("delayed").GetInt64(),
                run.GetProperty("refused").GetInt64(),
                run.GetProperty("appBytes").GetInt64(),
                run.GetProperty("appFailed").GetInt64(),
                run.GetProperty("exitCode").GetInt64());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            problems.Add($"The facts the picture carries cannot be read ({e.GetType().Name}).");
            return null;
        }
    }

    private static Facts? FromRepository(string faultNames, string scenario, string readme, List<string> problems)
    {
        int faults = FaultName().Matches(faultNames).Count;
        string steps = string.Join(", ", Threshold().Matches(scenario).Zip(
            Applied().Matches(scenario), (t, a) => $"{t.Groups[1].Value} {a.Groups[1].Value}"));

        long? Quoted(Regex pattern, string what)
        {
            Match m = pattern.Match(readme);
            if (m.Success)
            {
                return long.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            }

            problems.Add($"The README no longer quotes {what} in the form the picture reads it from.");
            return null;
        }

        long? delayed = Quoted(Delayed(), "the operations delayed");
        long? refused = Quoted(Refused(), "the writes refused");
        long? appBytes = Quoted(AppBytes(), "the bytes the application wrote");
        long? appFailed = Quoted(AppFailed(), "the operations the application failed");
        long? exitCode = Quoted(ExitCode(), "the application's exit code");
        if (delayed is null || refused is null || appBytes is null || appFailed is null || exitCode is null)
        {
            return null;
        }

        return new Facts(faults, steps, delayed.Value, refused.Value, appBytes.Value, appFailed.Value, exitCode.Value);
    }

    private sealed record Facts(int FaultCount, string Steps, long Delayed, long Refused, long AppBytes, long AppFailed, long ExitCode);

    [GeneratedRegex("public const string \\w+ = \"([a-z-]+)\";", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex FaultName();

    [GeneratedRegex("bytesWritten:\\s*(\\d+)", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex Threshold();

    [GeneratedRegex("^\\s*apply:\\s*([a-z-]+)", RegexOptions.Multiline, RegexLimit.Milliseconds)]
    private static partial Regex Applied();

    [GeneratedRegex("step 1 \\('latency'\\): took effect - delayed operations: (\\d+)\\.", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex Delayed();

    [GeneratedRegex("step 2 \\('write-error'\\): took effect - refused operations: (\\d+),", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex Refused();

    [GeneratedRegex("own processes did on this device: bytes written (\\d+) \\(files: 1\\)", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex AppBytes();

    [GeneratedRegex("bytes read \\d+, failed operations (\\d+)\\.", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex AppFailed();

    [GeneratedRegex("The application ended with code (\\d+)\\.", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex ExitCode();

    private const string SampleCarried =
        "{\"faultCount\":6,\"run\":{\"appBytes\":7602176,\"appFailed\":77,\"delayed\":242,\"exitCode\":7,\"refused\":87},"
        + "\"scenario\":\"dying-pendrive\",\"steps\":[{\"bytesWritten\":1000000,\"fault\":\"latency\"},"
        + "{\"bytesWritten\":4000000,\"fault\":\"write-error\"},{\"bytesWritten\":8000000,\"fault\":\"write-protect\"}]}";

    private const string SampleFaultNames = """
        public const string WriteError = "write-error";
        public const string SilentCorruption = "silent-corruption";
        public const string WriteProtect = "write-protect";
        public const string Latency = "latency";
        public const string UnflushedWriteCache = "unflushed-write-cache";
        public const string NoSpace = "no-space";
        """;

    private const string SampleScenario = """
        timeline:
          - on: { bytesWritten: 1000000 }
            apply: latency
          - on: { bytesWritten: 4000000 }
            apply: write-error
          - on: { bytesWritten: 8000000 }
            apply: write-protect
        """;

    private const string SampleReadme = """
        The application ended with code 7. That is the application's own code.
        What the application's own processes did on this device: bytes written 7602176 (files: 1), bytes read 0, failed operations 77.
          step 1 ('latency'): took effect - delayed operations: 242.
          step 2 ('write-error'): took effect - refused operations: 87, strikes: 87 of 455 judged operations.
        """;

    private static byte[] Text(string key, string value) =>
        [.. Encoding.Latin1.GetBytes(key), 0, .. Encoding.Latin1.GetBytes(value)];

    private static byte[] Png(params (string Type, byte[] Data)[] chunks)
    {
        var bytes = new List<byte>(PngSignature);
        foreach ((string type, byte[] data) in chunks)
        {
            byte[] length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            bytes.AddRange(length);
            bytes.AddRange(Encoding.ASCII.GetBytes(type));
            bytes.AddRange(data);
            bytes.AddRange(new byte[4]);
        }

        bytes.AddRange([0, 0, 0, 0, .. Encoding.ASCII.GetBytes("IEND"), 0, 0, 0, 0]);
        return [.. bytes];
    }
}
