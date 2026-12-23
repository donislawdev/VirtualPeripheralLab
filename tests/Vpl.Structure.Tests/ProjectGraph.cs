using System.Reflection;
using System.Xml.Linq;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>One project in the tree and the projects it declares a reference to.</summary>
internal sealed record CompilationUnit
{
    /// <summary>The project name, taken from the file rather than from any list.</summary>
    public required string Name { get; init; }

    /// <summary>Where it sits, as a repository relative path such as src/Vpl.Core.</summary>
    public required string Location { get; init; }

    /// <summary>The names this project DECLARES a reference to, in file order.</summary>
    public required string[] References { get; init; }

    /// <summary>The packages this project takes, in file order. Versions live in one shared file.</summary>
    public required string[] Packages { get; init; }
}

/// <summary>
/// Reads the reference graph out of the project files themselves, as text.
/// </summary>
/// <remarks>
/// Nothing here is linked in, and that is the whole reason this suite can judge the
/// graph at all. Reading compiled assemblies would mean referencing the projects
/// under inspection, which puts the guard inside the graph it guards.
///
/// WHAT THIS MEASURES, AND HOW IT DIFFERS FROM THE OTHER LAYERING GUARD. This one
/// reads DECLARATIONS. CoreIsolationTests in the core suite reads the assemblies the
/// core ACTUALLY USES, which is what the compiler recorded. The two answer different
/// questions and neither subsumes the other:
///
///   declared and never used  - visible here, invisible there
///   used without a declaration - impossible, the compiler forbids it
///
/// So a dead reference that quietly opens a layer shows up in this suite and nowhere
/// else. Folding the two together would delete one of the two measurements while
/// looking like tidying up, which is why it is written down in both files and in the
/// glossary entry for referenceMatrix.
/// </remarks>
internal static class ProjectGraph
{
    /// <summary>The two areas a compilation unit is allowed to live in.</summary>
    /// <remarks>
    /// Listed rather than discovered. A project appearing somewhere else entirely is
    /// invisible to this guard, and that gap is named in the test file rather than
    /// papered over with a recursive search that would also walk build output.
    /// </remarks>
    private static readonly string[] Areas = ["src", "tests"];

    /// <summary>Every project found in the tree.</summary>
    public static CompilationUnit[] OnDisk()
    {
        string root = RepositoryRoot();
        var units = new List<CompilationUnit>();

        foreach (string area in Areas)
        {
            var areaDirectory = new DirectoryInfo(Path.Combine(root, area));
            if (!areaDirectory.Exists)
            {
                continue;
            }

            // Immediate subdirectories only. Every project in this repository lives one
            // level down, and a recursive walk would descend into bin and obj for no
            // gain - the same shape the mutation registry uses to find test projects.
            foreach (DirectoryInfo directory in areaDirectory.GetDirectories())
            {
                foreach (FileInfo project in directory.GetFiles("*.csproj"))
                {
                    units.Add(new CompilationUnit
                    {
                        Name = Path.GetFileNameWithoutExtension(project.Name),
                        Location = $"{area}/{directory.Name}",
                        References = [.. Declared(project.FullName, "ProjectReference").Select(NameFromPath).Where(name => name.Length > 0)],
                        Packages = [.. Declared(project.FullName, "PackageReference")],
                    });
                }
            }
        }

        return [.. units];
    }

    /// <summary>The project names the solution file lists.</summary>
    /// <remarks>
    /// A project on disk and absent from here is not built by a solution wide build and
    /// not run by a solution wide test pass. For a suite of guards that is the worst
    /// possible failure: it does not go red, it goes quiet.
    /// </remarks>
    public static string[] InTheSolution()
    {
        XDocument solution = XDocument.Load(Path.Combine(RepositoryRoot(), "Vpl.slnx"));

        return [.. solution
            .Descendants()
            .Where(element => element.Name.LocalName == "Project")
            .Select(element => NameFromPath((string?)element.Attribute("Path") ?? string.Empty))
            .Where(name => name.Length > 0)];
    }

    /// <summary>The directory holding the solution file.</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Vpl.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root could not be located.");
    }

    /// <summary>What every element of this name includes, in one project or shared build file.</summary>
    public static IEnumerable<string> Declared(string buildFile, string elementName)
    {
        // Matched on the local name so that a project file carrying the old MSBuild
        // namespace reads the same as one without it. A namespace qualified match
        // would return nothing for such a file, which is the failure mode this whole
        // suite is least able to notice by itself - hence the floor in the tests.
        return XDocument.Load(buildFile)
            .Descendants()
            .Where(element => element.Name.LocalName == elementName)
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .Where(include => include.Length > 0);
    }

    /// <summary>Loads the assembly a source project was actually built into.</summary>
    /// <remarks>
    /// 🔴 THE BUILT ARTEFACT RATHER THAN THE SOURCE, and every guard in this suite that
    /// asks what the code really does depends on that distinction. What a project
    /// declares and what the compiler recorded are different questions, and this suite
    /// has one guard for each.
    ///
    /// The output is FOUND rather than hard coded, because a Release test pass puts it
    /// somewhere else and a guard that only works in Debug is a guard that stops working
    /// exactly when somebody runs the full pipeline.
    ///
    /// Lives here rather than in one of the test files because two guards need it, and
    /// a second copy of a path building helper drifts the first time an output layout
    /// changes - quietly, because both copies keep compiling.
    /// </remarks>
    /// <summary>
    /// Assemblies already handed out, so that no identity is loaded from two paths.
    /// </summary>
    /// <remarks>
    /// 🔴 LOADING THE SAME IDENTITY FROM A SECOND PATH THROWS, and every product project
    /// keeps a copy of its dependencies beside its own output. So one guard asking for
    /// Vpl.Cli pulls in a copy of Vpl.Core, and the next guard asking for Vpl.Core by
    /// its own path is refused - measured 2026-09-03, when a second guard was added to
    /// this suite and four tests that had nothing to do with it went red.
    ///
    /// ⚠️ THE PRICE IS NAMED RATHER THAN HIDDEN: when a copy is already loaded, that is
    /// the one read, even if the file under this project's own bin is newer. Every copy
    /// comes from the same build, so this is only wrong for a tree built in pieces - and
    /// a guard reading a stale assembly is exactly what the floors in these tests are
    /// there to notice.
    /// </remarks>
    private static readonly Dictionary<string, Assembly> AlreadyLoaded = new(StringComparer.Ordinal);

    public static Assembly Built(string project)
    {
        lock (AlreadyLoaded)
        {
            if (AlreadyLoaded.TryGetValue(project, out Assembly? handedOut))
            {
                return handedOut;
            }

            string name = AssemblyNameOf(Path.Combine(RepositoryRoot(), "src", project), project);

            Assembly? inProcess = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly =>
                    string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal));

            if (inProcess is not null)
            {
                AlreadyLoaded[project] = inProcess;
                return inProcess;
            }

            Assembly loaded = Assembly.LoadFrom(BuiltPath(project));
            AlreadyLoaded[project] = loaded;
            return loaded;
        }
    }

    /// <summary>Where a source project's built assembly is, found rather than guessed.</summary>
    /// <remarks>
    /// Shared by the guard that loads an assembly and the one that only reads its metadata
    /// (<see cref="AssemblyFacts"/>), so the two can never judge different files.
    /// </remarks>
    public static string BuiltPath(string project)
    {
        string directory = Path.Combine(RepositoryRoot(), "src", project);
        string fileName = AssemblyNameOf(directory, project) + ".dll";

        string[] found = Directory.Exists(Path.Combine(directory, "bin"))
            ? Directory.GetFiles(Path.Combine(directory, "bin"), fileName, SearchOption.AllDirectories)
            : [];

        Assert.True(found.Length > 0, $"No built assembly named {fileName} under {directory}/bin.");

        return NewestOrdinary(found);
    }

    /// <summary>The newest of these builds, leaving out one kept underneath another.</summary>
    /// <remarks>
    /// Newest wins when both configurations are present. Judging the stale one would report the
    /// state of a build nobody is running. A release build is left out whatever its age: it sits in
    /// a folder named after the runtime inside the ordinary one and carries all of .NET, so right
    /// after the packages were built a guard read the framework as our libraries.
    /// </remarks>
    internal static string NewestOrdinary(IReadOnlyCollection<string> builds)
    {
        string[] folders = [.. builds.Select(path => Path.GetDirectoryName(path) + Path.DirectorySeparatorChar)];

        return builds
            .Where(path => !folders.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(folder, Path.GetDirectoryName(path) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .First();
    }

    private static string AssemblyNameOf(string directory, string project)
    {
        XDocument file = XDocument.Load(Path.Combine(directory, $"{project}.csproj"));

        string? declared = file
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "AssemblyName")?
            .Value;

        return string.IsNullOrWhiteSpace(declared) ? project : declared.Trim();
    }

    /// <summary>The project name inside a reference or solution path.</summary>
    /// <remarks>
    /// Separators are normalised first. Project files in this repository are written
    /// with backslashes, and Path.GetFileName does not treat those as separators
    /// everywhere - so the naive reading returns the whole path on a machine that is
    /// not Windows and every comparison below silently stops matching.
    /// </remarks>
    private static string NameFromPath(string reference)
    {
        string normalised = reference.Replace('\\', '/');
        string leaf = normalised[(normalised.LastIndexOf('/') + 1)..];

        return leaf.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            ? leaf[..^".csproj".Length]
            : leaf;
    }
}
