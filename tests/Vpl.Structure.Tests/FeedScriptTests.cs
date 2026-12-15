using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The refusals of <c>packaging/build-feeds.ps1</c> that are not about the files of a
/// release folder: its signatures, its tag and where the packages go.
/// </summary>
/// <remarks>
/// A class of its own so that its runs of PowerShell go alongside the folder refusals of
/// <see cref="FeedPackageTests"/> rather than after them.
/// </remarks>
public sealed class FeedScriptTests
{
    [Fact]
    public void AReleaseThatGetsPastEveryOtherCheckStopsAtTheSignaturesAndNamesEveryFile()
    {
        string dir = FeedRelease.Case();
        try
        {
            (int code, string said) = FeedRelease.BuildFeeds(FeedRelease.Tag(), FeedRelease.Folder(dir, "none"), Path.Combine(dir, "out"));
            Assert.True(code == 1 && said.Contains("not signed by the certificate packaging/codesign.json pins", StringComparison.Ordinal),
                $"The release folder should stop at the signatures, and exited {code}:{Environment.NewLine}{said}");
            Assert.Contains($"{FeedRelease.Installer()} (signed by a certificate with SHA-256 ", said, StringComparison.Ordinal);
            string[] programs = FeedRelease.Programs().Select(program => $"{program.Program} in {program.Zip} (signature status NotSigned)").ToArray();
            Assert.True(programs.Length >= 3, $"The register gives {programs.Length} programs to sign, and the release has three.");
            foreach (string program in programs)
            {
                Assert.Contains(program, said, StringComparison.Ordinal);
            }

            Assert.Equal(["release"], FeedRelease.Left(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("v0.3.0-rc.1", "is a release candidate")]
    [InlineData("0.3.0", "is not a release tag")]
    public void ATagThatIsNoReleaseGetsNoPackages(string tag, string says)
    {
        (int code, string said) = FeedRelease.BuildFeeds(tag, Path.GetTempPath(), Path.Combine(Path.GetTempPath(), "vpl-feeds-test-never-" + Guid.NewGuid().ToString("N")));
        Assert.True(code == 1 && said.Contains(says, StringComparison.Ordinal), $"-Tag {tag} exited {code} and said:{Environment.NewLine}{said}");
    }

    [Fact]
    public void ThePackagesAreRenderedNeitherIntoTheRepositoryNorIntoAFolderThatExists()
    {
        string inside = Path.Combine(ProjectGraph.RepositoryRoot(), "build", "feeds-test-" + Guid.NewGuid().ToString("N"));
        (int code, string said) = FeedRelease.BuildFeeds(FeedRelease.Tag(), Path.GetTempPath(), inside);
        Assert.True(code == 1 && said.Contains("is inside the repository", StringComparison.Ordinal), $"A destination in the repository exited {code}:{Environment.NewLine}{said}");
        Assert.False(Directory.Exists(inside), "Nothing was to be written into the repository.");

        string taken = FeedRelease.Case();
        try
        {
            (code, said) = FeedRelease.BuildFeeds(FeedRelease.Tag(), Path.GetTempPath(), taken);
            Assert.True(code == 1 && said.Contains("exists already", StringComparison.Ordinal), $"A destination that exists exited {code}:{Environment.NewLine}{said}");
        }
        finally
        {
            Directory.Delete(taken, recursive: true);
        }
    }
}
