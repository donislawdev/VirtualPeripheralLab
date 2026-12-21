using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The documents a stranger reads first stay true about the repository they sit in.
/// </summary>
/// <remarks>
/// 🔴 TWO FAILURES THAT LOOK LIKE A FINISHED JOB. A notices file that stopped naming a
/// shipped package still reads like a completed licence check, and a README link into a
/// folder that never leaves the maintainer's machine works on that machine and nowhere
/// else - the private notes live beside the repository, so a link into them resolves on
/// the one computer where nobody would notice it is broken.
///
/// Both checks are written as functions over text and a list of files, so each has a
/// canary that feeds them a defect they must report. The tests over the real files then
/// prove only that the real files are clean, which is all they are for.
///
/// ⚠️ WHAT THIS DOES NOT SEE, named rather than left to be discovered. Links to other
/// sites are not followed. Packages that arrive with a referenced one are not listed by
/// any project file, so the notices check cannot see them. Licence TERMS are not
/// compared, only names.
/// </remarks>
public sealed partial class PublicDocumentsTests
{
    /// <summary>The notices file at the repository root.</summary>
    private const string NoticesFile = "THIRD-PARTY-NOTICES.md";

    /// <summary>
    /// Places that exist beside the repository on the maintainer's machine and never in a clone.
    /// </summary>
    /// <remarks>
    /// Listed rather than read from the ignore file, because a link into one of these is
    /// wrong even if somebody later stops ignoring it: they are written in another language
    /// and for another reader.
    /// </remarks>
    private static readonly string[] PrivatePlaces = ["docs", "tools", "CLAUDE.md", "CHANGELOG-DEV.md"];

    [Fact]
    public void EveryPackageAShippedProjectReferencesIsNamedInTheNotices()
    {
        string root = ProjectGraph.RepositoryRoot();
        IReadOnlyList<string> packages = PackagesReferencedUnder(Path.Combine(root, "src"));
        string notices = File.ReadAllText(Path.Combine(root, NoticesFile), Encoding.UTF8);

        // A floor, so that a broken reader returning nothing cannot pass as a clean list.
        Assert.True(
            packages.Count >= 4,
            $"Only {packages.Count} package references were found under src. The four this "
            + "product ships with were not all read, so the check below would prove nothing.");

        IReadOnlyList<string> missing = NamesMissingFrom(notices, packages);
        Assert.True(
            missing.Count == 0,
            $"{NoticesFile} does not name: {string.Join(", ", missing)}. A shipped package needs "
            + "its licence read from the package and written there before it can go out.");
    }

    [Fact]
    public void TheNoticesCheckReportsAPackageTheFileDoesNotName()
    {
        const string notices = "### YamlDotNet 18.1.0\n\n### WPF-UI.Abstractions 4.3.0\n";

        IReadOnlyList<string> missing = NamesMissingFrom(notices, ["YamlDotNet", "Yaml", "WPF-UI", "Made.Up.Package"]);

        // "Yaml" sits inside "YamlDotNet" and "WPF-UI" inside "WPF-UI.Abstractions", and
        // neither counts as named - a check matching parts of words would pass both.
        Assert.Equal(new[] { "Yaml", "WPF-UI", "Made.Up.Package" }, missing);
    }

    [Fact]
    public void EveryLinkInAPublicDocumentLeadsToSomethingInTheRepository()
    {
        string root = ProjectGraph.RepositoryRoot();
        List<string> documents = PublicDocuments(root);

        // The README at the root, by full path. Matching the file name alone was satisfied
        // by a README deeper in the tree while the one at the root did not exist yet.
        Assert.Contains(Path.Combine(root, "README.md"), documents);

        var problems = new List<string>();
        foreach (string document in documents)
        {
            problems.AddRange(BrokenLinks(root, document, File.ReadAllText(document, Encoding.UTF8)));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheLinkCheckReportsPrivateMissingAndUnknownTargets()
    {
        string root = ProjectGraph.RepositoryRoot();
        string document = Path.Combine(root, "README.md");
        const string text =
            "# Title\n\n## Honest limits\n\n"
            + "[fine](LICENSE) [fine](#honest-limits) [fine](https://example.com/x.md)\n"
            + "[private](docs/decyzje.md) [missing](NO-SUCH-FILE.md) [anchor](#no-such-heading)\n"
            + "![picture](tools/x.png) [outside](../elsewhere.md)\n"
            + "```\n[not a link](docs/inside-a-code-block.md)\n```\n";

        IReadOnlyList<string> problems = BrokenLinks(root, document, text);

        Assert.Equal(5, problems.Count);
        Assert.Contains(problems, p => p.Contains("docs/decyzje.md", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("NO-SUCH-FILE.md", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("#no-such-heading", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("tools/x.png", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("../elsewhere.md", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Why this exists", "why-this-exists")]
    [InlineData("Download and run", "download-and-run")]
    [InlineData("Honest limits - what it does not do yet", "honest-limits---what-it-does-not-do-yet")]
    [InlineData("The `vpl` command line", "the-vpl-command-line")]
    [InlineData("Is it free? Can I use it at work?", "is-it-free-can-i-use-it-at-work")]
    public void HeadingsBecomeTheAnchorsGitHubGivesThem(string heading, string anchor) =>
        Assert.Equal(anchor, AnchorOf(heading));

    /// <summary>Every package name a project file under the given folder references.</summary>
    private static List<string> PackagesReferencedUnder(string folder) =>
        Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(project => XDocument.Load(project).Descendants()
                .Where(element => element.Name.LocalName == "PackageReference")
                .Select(element => (string?)element.Attribute("Include")))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>The names that do not occur in the text as a whole package name.</summary>
    /// <remarks>
    /// A name counts only when nothing that could continue a package name stands right
    /// before or after it. A dot followed by a letter continues it, so "WPF-UI" inside
    /// "WPF-UI.Abstractions" does not count, while a full stop ending a sentence does.
    /// </remarks>
    private static List<string> NamesMissingFrom(string text, IEnumerable<string> names) =>
        names.Where(name => !Regex.IsMatch(
                text,
                @"(?<![A-Za-z0-9.\-])" + Regex.Escape(name) + @"(?![A-Za-z0-9\-]|\.[A-Za-z])",
                RegexOptions.CultureInvariant,
                RegexLimit.Time))
            .ToList();

    /// <summary>The Markdown files that go out with the repository.</summary>
    private static List<string> PublicDocuments(string root)
    {
        var documents = Directory.EnumerateFiles(root, "*.md", SearchOption.TopDirectoryOnly)
            .Where(path => !PrivatePlaces.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            .ToList();

        foreach (string folder in new[] { "src", ".github" })
        {
            string path = Path.Combine(root, folder);
            if (Directory.Exists(path))
            {
                documents.AddRange(Directory.EnumerateFiles(path, "*.md", SearchOption.AllDirectories)
                    .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                   && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)));
            }
        }

        return documents;
    }

    /// <summary>Every link in the text that does not lead to something a clone would have.</summary>
    private static List<string> BrokenLinks(string root, string document, string text)
    {
        string name = Path.GetRelativePath(root, document).Replace('\\', '/');
        string withoutCode = FencedCode().Replace(text, string.Empty);
        HashSet<string> anchors = AnchorsOf(withoutCode);
        var problems = new List<string>();

        foreach (Match link in MarkdownLink().Matches(withoutCode))
        {
            string target = link.Groups["target"].Value;

            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (target.StartsWith('#'))
            {
                if (!anchors.Contains(target[1..]))
                {
                    problems.Add($"{name}: {target} names no heading in the same file.");
                }

                continue;
            }

            string path = target.Split('#', '?')[0];
            string resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(document)!, path));
            string relative = Path.GetRelativePath(root, resolved).Replace('\\', '/');

            if (relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                problems.Add($"{name}: {target} leads outside the repository.");
            }
            else if (PrivatePlaces.Any(place => relative.Equals(place, StringComparison.OrdinalIgnoreCase)
                                               || relative.StartsWith(place + "/", StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"{name}: {target} leads into {relative.Split('/')[0]}, which never leaves the maintainer's machine.");
            }
            else if (!File.Exists(resolved) && !Directory.Exists(resolved))
            {
                problems.Add($"{name}: {target} leads to nothing.");
            }
        }

        return problems;
    }

    /// <summary>The anchors GitHub gives the headings of a document, duplicates numbered.</summary>
    private static HashSet<string> AnchorsOf(string text)
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (Match heading in Heading().Matches(text))
        {
            string anchor = AnchorOf(heading.Groups["title"].Value);
            int count = seen.GetValueOrDefault(anchor);
            seen[anchor] = count + 1;
            anchors.Add(count == 0 ? anchor : $"{anchor}-{count}");
        }

        return anchors;
    }

    /// <summary>The anchor GitHub makes from one heading.</summary>
    /// <remarks>
    /// Lower case, every character that is not a letter, a digit, a space, a hyphen or an
    /// underscore dropped, then each space turned into a hyphen. A spaced hyphen in a
    /// heading therefore becomes three hyphens, which is the case people get wrong by hand.
    /// </remarks>
    private static string AnchorOf(string heading)
    {
        string lower = heading.Trim().ToLowerInvariant();
        string kept = AnchorDropped().Replace(lower, string.Empty);
        return kept.Replace(' ', '-');
    }

    /// <remarks>
    /// Only the closing half of a link is matched, so a link wrapped around an image - a
    /// badge pointing at the licence - yields both targets instead of only the outer one.
    /// </remarks>
    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"^```.*?^```", RegexOptions.Multiline | RegexOptions.Singleline, RegexLimit.Milliseconds)]
    private static partial Regex FencedCode();

    [GeneratedRegex(@"^#{1,6}[ \t]+(?<title>.+?)[ \t]*$", RegexOptions.Multiline, RegexLimit.Milliseconds)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{Nd}\p{Mn}_ \-]", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex AnchorDropped();
}
