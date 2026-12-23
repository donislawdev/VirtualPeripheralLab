using System.Diagnostics;
using System.Runtime.Versioning;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>The map of the files on a volume, taken here of a folder in this test's temporary directory.</summary>
/// <remarks>
/// The walk takes any path that ends with a separator, so everything but a damaged file system is reached
/// without a device. Damage needs a volume of ours and is proved on `test` (tools/sondy/a4d-rozbieznosc).
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class VolumeFilesTests : IDisposable
{
    private static readonly ClusterPlacement Placement = new(0, 4096, 512);

    private readonly string root = Path.Combine(Path.GetTempPath(), "vpl-map-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;

    public VolumeFilesTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is not worth failing a run over.
        }
    }

    private FileMap Map(int mostEntries = VolumeFiles.MostEntries) =>
        VolumeFiles.Read(root, Placement, TestContext.Current.CancellationToken, mostEntries);

    private void Write(string path, int bytes, byte content = 0x5A)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, [.. Enumerable.Repeat(content, bytes)]);
    }

    [Fact]
    public void EveryFileIsOnTheMapByItsPathOnTheDevice()
    {
        Write("report.docx", 100_000);
        Write(@"photos\2026\holiday.jpg", 70_000);
        Write("empty.txt", 0);

        FileMap map = Map();

        Assert.Equal(["empty.txt", @"photos\2026\holiday.jpg", "report.docx"], map.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.False(map.Damaged);
        Assert.Empty(map.Gaps);

        MappedFile large = map.Files.Single(file => file.Path == "report.docx");
        Assert.Equal(100_000, large.Size);
        Assert.Equal((100_000 + 511) / 512, large.Runs!.Sum(run => run.Count));

        MappedFile empty = map.Files.Single(file => file.Path == "empty.txt");
        Assert.Equal((0L, 0), (empty.Size, empty.Runs!.Count));
    }

    /// <summary>
    /// 🔴 NTFS keeps a small file inside its own records, where it has no place of its own. Known only by its
    /// size, an old version of the same length would look like the new one, so its content is on the map.
    /// </summary>
    [Fact]
    public void ASmallFileIsKnownByItsContent()
    {
        Write("settings.ini", 40, content: 0x11);
        MappedFile first = Assert.Single(Map().Files);
        Write("settings.ini", 40, content: 0x22);
        MappedFile second = Assert.Single(Map().Files);

        // Another file system gives even a small file a cluster of its own, and then the place is the answer.
        Assert.SkipWhen(first.Inline is null, "The temporary folder is not on NTFS.");
        Assert.Equal(Enumerable.Repeat((byte)0x11, 40), first.Inline);
        Assert.Equal(Enumerable.Repeat((byte)0x22, 40), second.Inline);
    }

    [Fact]
    public void AFileAnotherProgramHoldsForItselfIsOnTheMap()
    {
        Write("locked.db", 50_000);
        using var held = new FileStream(Path.Combine(root, "locked.db"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        FileMap map = Map();

        Assert.Equal(50_000, Assert.Single(map.Files).Size);
        Assert.Empty(map.Gaps);
    }

    /// <summary>🔴 A link is looked at and never followed: behind it may be a disk of the person running this.</summary>
    [Fact]
    public void AJunctionIsNotFollowed()
    {
        string outside = Directory.CreateTempSubdirectory("vpl-outside-").FullName;

        try
        {
            File.WriteAllText(Path.Combine(outside, "private.txt"), "not on the device");
            Write("own.txt", 10_000);
            string link = Path.Combine(root, "link");

            using (Process made = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, outside])
            {
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            })!)
            {
                made.WaitForExit();
                Assert.Equal(0, made.ExitCode);
            }

            Assert.True(File.Exists(Path.Combine(link, "private.txt")), "The junction leads nowhere, so this test would prove nothing.");
            Assert.Equal(["own.txt"], Map().Files.Select(file => file.Path));

            Directory.Delete(link);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void TheFolderWindowsKeepsForItselfIsLeftOut()
    {
        Write(@"System Volume Information\tracking.log", 20_000);
        Write("own.txt", 10_000);

        Assert.Equal(["own.txt"], Map().Files.Select(file => file.Path));
    }

    /// <summary>A volume with too much on it is mapped in part, and says so rather than passing for whole.</summary>
    [Fact]
    public void AWalkThatStopsAtItsLimitSaysSo()
    {
        for (int index = 0; index < 12; index++)
        {
            Write($@"folder{index % 3}\file{index}.txt", 10);
        }

        FileMap map = Map(mostEntries: 5);

        Assert.InRange(map.Files.Count, 0, 5);
        Assert.Equal([MediumCheckReason.TooManyFiles], map.Gaps);
        Assert.Empty(Map(mostEntries: 15).Gaps);
    }

    [Fact]
    public void AVolumeThatCannotBeReadIsAGapAndNotAnEmptyVolume()
    {
        FileMap map = VolumeFiles.Read(
            Path.Combine(root, "not-there") + Path.DirectorySeparatorChar, Placement, TestContext.Current.CancellationToken);

        Assert.Empty(map.Files);
        Assert.Equal([MediumCheckReason.FilesUnreadable], map.Gaps);
    }

    [Fact]
    public void AStoppedRunEndsTheWalk()
    {
        Write("own.txt", 10_000);
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();

        Assert.Throws<OperationCanceledException>(() => VolumeFiles.Read(root, Placement, stopped.Token));
    }

    [Theory]
    [InlineData(1392, true)]
    [InlineData(1393, true)]
    [InlineData(1005, true)]
    [InlineData(5, false)]
    [InlineData(32, false)]
    [InlineData(21, false)]
    public void OnlyTheFileSystemsOwnWordsMeanDamage(int error, bool damage) =>
        Assert.Equal(damage, VolumeFiles.IsDamage(error));
}
