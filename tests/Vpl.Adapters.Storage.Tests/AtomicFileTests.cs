using System.Text;
using Xunit;

namespace Vpl.Adapters.Storage.Tests;

/// <summary>
/// A file written through AtomicFile is either as it was or whole - inviolable rule 31.
/// </summary>
/// <remarks>
/// The failure is put in the writer itself: the callback throws halfway through its text, which
/// is the shape a full disk or a broken share takes from the caller's side. A test that only
/// wrote successfully would pass for a plain File.WriteAllText too, which truncates first.
/// </remarks>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(), "vpl-atomic-" + Guid.NewGuid().ToString("N"));

    public AtomicFileTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private string PathFor(string name) => Path.Combine(this.directory, name);

    [Fact]
    public void ANewFileHoldsExactlyWhatWasWrittenInUtf8WithoutAMark()
    {
        string path = PathFor("report.json");

        AtomicFile.WriteText(path, writer => writer.Write("zażółć {}"));

        byte[] written = File.ReadAllBytes(path);
        Assert.Equal(Encoding.UTF8.GetBytes("zażółć {}"), written);
    }

    [Fact]
    public void AnExistingFileIsReplacedWhole()
    {
        string path = PathFor("report.json");
        File.WriteAllText(path, "an older and much longer report than the one replacing it");

        AtomicFile.WriteText(path, writer => writer.Write("new"));

        Assert.Equal("new", File.ReadAllText(path));
    }

    /// <summary>
    /// 🔴 THE PROMISE ITSELF: a write that fails halfway leaves the person's file exactly as it was.
    /// </summary>
    [Fact]
    public void AWriteThatFailsHalfwayLeavesTheOldFileUntouchedAndNothingBesideIt()
    {
        string path = PathFor("report.json");
        File.WriteAllText(path, "the report somebody kept");

        Assert.Throws<IOException>(() => AtomicFile.WriteText(path, writer =>
        {
            writer.Write("the first half of a new report");
            writer.Flush();
            throw new IOException("There is not enough space on the disk.");
        }));

        Assert.Equal("the report somebody kept", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(this.directory));
    }

    [Fact]
    public void AFileThatIsNotToBeReplacedStaysAsItWas()
    {
        string path = PathFor("scenario.yaml");
        File.WriteAllText(path, "the scenario somebody wrote");

        Assert.Throws<IOException>(() => AtomicFile.WriteText(path, writer => writer.Write("x"), replace: false));

        Assert.Equal("the scenario somebody wrote", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(this.directory));
    }

    [Fact]
    public void AFolderThatIsNotThereIsAnIoErrorAndCreatesNothing()
    {
        string path = Path.Combine(this.directory, "missing", "report.json");

        Assert.ThrowsAny<IOException>(() => AtomicFile.WriteText(path, writer => writer.Write("x")));

        Assert.False(Directory.Exists(Path.Combine(this.directory, "missing")));
        Assert.Empty(Directory.GetFiles(this.directory));
    }
}
