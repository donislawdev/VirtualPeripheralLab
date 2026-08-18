using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace Vpl.Gui.Tests;

/// <summary>
/// Finds the view files both interface guards read.
/// </summary>
/// <remarks>
/// Shared so that the two guards cannot drift apart about what counts as a view. A
/// guard that reads a different set than its sibling is the quiet way one of them
/// stops covering something while both stay green.
/// </remarks>
internal static class ViewScan
{
    /// <summary>
    /// Every view. The appearance dictionary is deliberately excluded: it is the ONE
    /// place a design value is allowed to be a number, so scanning it would make the
    /// rule impossible to satisfy rather than enforced.
    /// </summary>
    public static string[] Files()
    {
        string views = Path.Combine(RepositoryRoot(), "src", "Vpl.Gui");
        if (!Directory.Exists(views))
        {
            return [];
        }

        return Directory.GetFiles(views, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.Combine("Vpl.Gui", "Theme"), StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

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
}
