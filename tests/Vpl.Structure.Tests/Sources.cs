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
    /// <summary>
    /// How long a guard may spend matching one regular expression before it gives up. These
    /// patterns run over our own files, so nothing hostile reaches them - the ceiling is here so a
    /// mistake in a pattern reddens the run instead of hanging it, because a run that never ends
    /// reports nothing at all. Generous on purpose: the job is to stop a hang, not to time anything.
    /// </summary>
    internal static readonly TimeSpan Ceiling = TimeSpan.FromSeconds(5);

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
