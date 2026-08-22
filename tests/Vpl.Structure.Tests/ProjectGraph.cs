using System.Xml.Linq;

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
                        References = ReferencesOf(project.FullName),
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

    private static string[] ReferencesOf(string projectFile)
    {
        XDocument project = XDocument.Load(projectFile);

        // Matched on the local name so that a project file carrying the old MSBuild
        // namespace reads the same as one without it. A namespace qualified match
        // would return nothing for such a file, which is the failure mode this whole
        // suite is least able to notice by itself - hence the floor in the tests.
        return [.. project
            .Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => NameFromPath((string?)element.Attribute("Include") ?? string.Empty))
            .Where(name => name.Length > 0)];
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
