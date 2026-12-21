using System.Diagnostics;
using System.Text;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>One text file that is in the repository, or is about to be.</summary>
internal sealed record PublishedFile(string Name, string Text);

/// <summary>
/// Every text file the repository shows to anybody who opens it, asked of git.
/// </summary>
/// <remarks>
/// Asked of git rather than listed by folder and extension, because a list like that has to be
/// extended by hand for every new kind of file, and until somebody does, the new kind is the one
/// nobody reads. A file not added yet counts as well, as long as git does not ignore it: it is
/// published by the next commit, and after that it is too late.
/// </remarks>
internal static class PublishedFiles
{
    /// <summary>How much of a file is looked at to tell text from an image. The same test git uses.</summary>
    private const int BytesThatTell = 8000;

    private static readonly Lazy<PublishedFile[]> Read = new(() => [.. Names().Select(Open).OfType<PublishedFile>()]);

    /// <summary>Every published text file. Skips the test that asks when the source did not come from git.</summary>
    internal static IReadOnlyList<PublishedFile> All()
    {
        // A file rather than a folder in a second working tree.
        string mark = Path.Combine(ProjectGraph.RepositoryRoot(), ".git");
        Assert.SkipUnless(Directory.Exists(mark) || File.Exists(mark), "This is not a git checkout, so nothing says which files are published.");

        return Read.Value;
    }

    private static PublishedFile? Open(string name)
    {
        string path = Path.Combine(ProjectGraph.RepositoryRoot(), name);

        // Deleted and not committed yet: git still names it.
        if (!File.Exists(path))
        {
            return null;
        }

        byte[] content = File.ReadAllBytes(path);
        return content.AsSpan(0, Math.Min(content.Length, BytesThatTell)).Contains((byte)0)
            ? null
            : new PublishedFile(name, Encoding.UTF8.GetString(content).ReplaceLineEndings("\n"));
    }

    private static string[] Names()
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = ProjectGraph.RepositoryRoot(),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (string argument in (string[])["ls-files", "-z", "--cached", "--others", "--exclude-standard"])
        {
            start.ArgumentList.Add(argument);
        }

        using Process git = Process.Start(start) ?? throw new InvalidOperationException("git did not start.");
        string listed = git.StandardOutput.ReadToEnd();
        git.WaitForExit();

        return git.ExitCode == 0
            ? listed.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : throw new InvalidOperationException($"git ls-files ended with code {git.ExitCode}.");
    }
}
