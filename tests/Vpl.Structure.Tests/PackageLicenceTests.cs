using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Every package the build restores states a licence that this project, under GPL-3.0, may use.
/// </summary>
/// <remarks>
/// Read from the packages themselves: what each project resolved, the ones that arrive through
/// another one included, and the licence each states in its own manifest. No service is asked, so
/// the answer is the same on a machine, on a push and on a pull request from a fork.
///
/// A licence nobody could read is refused like a forbidden one, because "we could not tell" is the
/// one answer that cannot be acted on.
///
/// WHAT IT DOES NOT CHECK: that a package is honest about its licence, and what is shipped beside
/// the programs without being a package. THIRD-PARTY-NOTICES.md and packaging/components.json
/// name what a release carries, and ReleaseRegisterTests holds those two.
/// </remarks>
public sealed class PackageLicenceTests
{
    /// <summary>
    /// SPDX identifiers compatible with GPL-3.0. GPL-2.0-only is absent on purpose: it reads like
    /// a relative and cannot be combined with it.
    /// </summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "0BSD", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "MIT", "MIT-0", "MPL-2.0", "Zlib",
        "LGPL-2.1-only", "LGPL-2.1-or-later", "LGPL-3.0-only", "LGPL-3.0-or-later",
        "GPL-2.0-or-later", "GPL-3.0-only", "GPL-3.0-or-later",
    };

    [Fact]
    public void EveryRestoredPackageStatesALicenceThisProjectMayUse()
    {
        CompilationUnit[] projects = ProjectGraph.OnDisk();
        Dictionary<string, string> manifests = new(StringComparer.OrdinalIgnoreCase);
        foreach (CompilationUnit project in projects)
        {
            foreach ((string package, string manifest) in Restored(project))
            {
                manifests[package] = manifest;
            }
        }

        string[] problems =
        [
            .. manifests.OrderBy(package => package.Key, StringComparer.Ordinal)
                .Select(package => (package.Key, Reason: Refused(StatedLicence(File.ReadAllText(package.Value)))))
                .Where(package => package.Reason is not null)
                .Select(package => $"  {package.Key}: {package.Reason}"),
        ];

        Assert.True(projects.Length >= 12 && manifests.Count >= 20, $"Only {manifests.Count} packages of {projects.Length} projects were read.");
        Assert.True(
            problems.Length == 0,
            "Read the licence inside each of these packages. Add it to the list here only when GPL-3.0 allows it, and otherwise do not take the package:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [InlineData("<license type=\"expression\">MIT</license>", true)]
    [InlineData("<license type=\"expression\">Apache-2.0 AND (MIT OR BSD-3-Clause)</license>", true)]
    [InlineData("<license type=\"expression\">GPL-2.0-only</license>", false)]
    [InlineData("<license type=\"expression\">MIT AND GPL-2.0-only</license>", false)]
    [InlineData("<license type=\"expression\">MIT OR GPL-2.0-only</license>", false)]
    [InlineData("<license type=\"expression\">()</license>", false)]
    [InlineData("<license type=\"file\">LICENSE.txt</license>", false)]
    [InlineData("<licenseUrl>https://example.test/licence</licenseUrl>", false)]
    [InlineData("", false)]
    public void ALicenceThatIsForbiddenOrUnknownIsRefused(string stated, bool allowed) =>
        Assert.Equal(allowed, Refused(StatedLicence($"<package xmlns=\"urn:any\"><metadata><id>Planted</id>{stated}</metadata></package>")) is null);

    /// <summary>Every package one project resolved, and the manifest inside it.</summary>
    private static IEnumerable<(string Package, string Manifest)> Restored(CompilationUnit project)
    {
        string assets = Path.Combine(ProjectGraph.RepositoryRoot(), project.Location, "obj", "project.assets.json");
        Assert.True(File.Exists(assets), $"{project.Name} has not been restored, so nothing says which packages it takes.");

        using JsonDocument restored = JsonDocument.Parse(File.ReadAllText(assets));
        string[] folders = [.. restored.RootElement.GetProperty("packageFolders").EnumerateObject().Select(folder => folder.Name)];

        foreach (JsonProperty library in restored.RootElement.GetProperty("libraries").EnumerateObject())
        {
            if (library.Value.GetProperty("type").GetString() != "package")
            {
                continue;
            }

            string file = library.Name.Split('/')[0].ToLowerInvariant() + ".nuspec";
            string place = library.Value.GetProperty("path").GetString() ?? string.Empty;
            string? manifest = folders.Select(folder => Path.Combine(folder, place, file)).FirstOrDefault(File.Exists);
            Assert.True(manifest is not null, $"{library.Name} is not in any package folder {project.Name} was restored from.");

            yield return (library.Name, manifest);
        }
    }

    /// <summary>The SPDX expression a package manifest states, or null when it states none.</summary>
    private static string? StatedLicence(string manifest) =>
        XDocument.Parse(manifest).Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "license" && (string?)element.Attribute("type") == "expression")?.Value;

    /// <summary>
    /// Why a licence is refused, or null when it is not. Every part of an expression has to be
    /// allowed, the halves of an OR too: being wrong that way asks a question, and being wrong the
    /// other way admits a package nobody looked at.
    /// </summary>
    private static string? Refused(string? expression)
    {
        if (expression is null)
        {
            return "states no licence by its SPDX name";
        }

        string[] refused =
        [
            .. Regex.Split(expression, @"\s+(?:AND|OR)\s+", RegexOptions.None, Vpl.Tests.RegexLimit.Time)
                .Select(part => part.Trim('(', ')', ' '))
                .Where(part => !Allowed.Contains(part)),
        ];

        return refused.Length == 0 ? null : $"is under {expression}, and '{string.Join("', '", refused)}' is not on the list";
    }
}
