namespace Vpl.Structure.Tests;

/// <summary>
/// Which source files the code shape guards read.
///
/// One place, because a filter written twice is two chances for one copy to quietly stop
/// covering a folder, and a guard reading the wrong set of files passes for the same reason a
/// guard reading no files passes. The older guards in this suite each list the one folder they
/// care about, and stay that way: they read a named part of the tree on purpose, these read all
/// of it.
/// </summary>
internal static class Sources
{
    /// <summary>Every C# file that ends up in the product.</summary>
    internal static IEnumerable<string> Shipped() => Under("src", "*.cs");

    /// <summary>Every C# file that tests the product.</summary>
    internal static IEnumerable<string> Testing() => Under("tests", "*.cs");

    /// <summary>
    /// Every XAML file that ends up in the product. Kept apart from <see cref="Shipped"/>, because
    /// markup and C# are held to different file ceilings - a theme dictionary and a class are not
    /// long in the same way.
    /// </summary>
    internal static IEnumerable<string> ShippedMarkup() => Under("src", "*.xaml");

    /// <summary>Every file that tells MSBuild how to build the solution: projects, shared properties, targets.</summary>
    internal static IEnumerable<string> BuildFiles() =>
        new[] { "*.csproj", "*.props", "*.targets" }.SelectMany(InTheBuild);

    /// <summary>The files that run a build where nobody watches: the workflows and the scripts they start.</summary>
    internal static IEnumerable<string> BuildCommands()
    {
        string root = ProjectGraph.RepositoryRoot();
        return
        [
            .. Directory.EnumerateFiles(Path.Combine(root, ".github", "workflows"), "*.yml"),
            .. Directory.EnumerateFiles(Path.Combine(root, "packaging"), "*.ps1"),
            .. Directory.EnumerateFiles(Path.Combine(root, "ci"), "*.sh"),
        ];
    }

    /// <summary>
    /// Files of one name in the places the solution builds from: the root itself, src and tests.
    /// Nothing else can reach a project of the solution, because MSBuild and the compiler look
    /// for their shared files in the folders above a project and in no others.
    /// </summary>
    internal static IEnumerable<string> InTheBuild(string pattern)
    {
        // Hidden files count, which is not the default: the build reads them like any other.
        var everything = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None };
        string root = ProjectGraph.RepositoryRoot();

        return
        [
            .. Directory.EnumerateFiles(root, pattern, new EnumerationOptions { AttributesToSkip = FileAttributes.None }),
            .. new[] { "src", "tests" }
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), pattern, everything))
                .Where(path => !Beneath(path, "obj", "bin")),
        ];
    }

    private static IEnumerable<string> Under(string folder, string pattern) =>
        Directory
            .EnumerateFiles(Path.Combine(ProjectGraph.RepositoryRoot(), folder), pattern, SearchOption.AllDirectories)
            .Where(path => !Beneath(path, "obj", "bin"));

    /// <summary>
    /// Whether a file sits in a folder of one of these names INSIDE the repository. Asked of the
    /// path relative to the root, because a checkout beneath any folder called obj or bin would
    /// otherwise have every file filtered out - and a guard reading no files passes.
    /// </summary>
    private static bool Beneath(string path, params string[] folders)
    {
        string[] inside = Path.GetRelativePath(ProjectGraph.RepositoryRoot(), path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return inside.Take(inside.Length - 1).Any(segment => folders.Contains(segment, StringComparer.OrdinalIgnoreCase));
    }
}
