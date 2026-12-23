using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>What keeps a volume full under no-space - ADR-65 point 2.</summary>
/// <remarks>
/// ⚠️ A SMALL FILE IN THIS TEST'S OWN TEMPORARY DIRECTORY, NEVER A REAL BALLAST. Laying one fills
/// the volume it is laid on, and here that would be the disk of whoever runs the tests. That a
/// ballast held this way outlives a volume opened by another program is proved on a virtual device
/// (tools/sondy/n3-otwarcie-woluminu and the release rehearsal).
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class NoSpaceBallastTests : IDisposable
{
    private const long OneMebibyte = 1024 * 1024;

    private readonly string directory = Path.Combine(Path.GetTempPath(), "vpl-ballast-" + Guid.NewGuid().ToString("N"));

    public NoSpaceBallastTests() => Directory.CreateDirectory(this.directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's own cleaning of the temporary directory.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }

    /// <summary>The file is as long as the space it takes, and stays so when it has to take more.</summary>
    /// <remarks>
    /// Clusters past the end of file are what exFAT and FAT32 give back as soon as any program opens
    /// the volume, so a ballast of length zero reports a full drive that is empty a moment later.
    /// </remarks>
    [Fact]
    public void TheBallastIsAsLongAsTheSpaceItTakes()
    {
        using SafeFileHandle file = this.Open(preallocated: 0);

        Assert.True(NoSpaceBallast.TryTake(file, OneMebibyte));
        Assert.Equal(OneMebibyte, RandomAccess.GetLength(file));

        Assert.True(NoSpaceBallast.TryTake(file, 3 * OneMebibyte));
        Assert.Equal(3 * OneMebibyte, RandomAccess.GetLength(file));
    }

    /// <summary>The canary: space only reserved for a file leaves its length at zero.</summary>
    [Fact]
    public void SpaceOnlyReservedDoesNotCountAsTaken()
    {
        using SafeFileHandle file = this.Open(preallocated: OneMebibyte);

        Assert.Equal(0, RandomAccess.GetLength(file));
    }

    private SafeFileHandle Open(long preallocated) => File.OpenHandle(
        Path.Combine(this.directory, "ballast.bin"),
        FileMode.CreateNew,
        FileAccess.ReadWrite,
        FileShare.None,
        FileOptions.DeleteOnClose,
        preallocated);
}
