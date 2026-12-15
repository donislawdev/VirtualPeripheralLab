using System.Text.RegularExpressions;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The WinGet and Chocolatey packages, and the script that renders them
/// (<c>packaging/build-feeds.ps1</c>).
/// </summary>
/// <remarks>
/// <para>
/// What a package does on a machine is not asked here - that is measured by installing it
/// with the feed's own client on the test machine. These checks hold what such a measurement
/// cannot see coming: the shape of each template, the names that are public for good, the one
/// source of the upgrade code, and the refusals of the script.
/// </para>
/// <para>
/// Rendering a real release needs its files signed by our certificate, so every refusal asked
/// here comes before the signatures, on release folders built by <see cref="FeedRelease"/>.
/// The refusals of the signatures, the tag and the destination are in <see cref="FeedScriptTests"/>.
/// </para>
/// <para>
/// The template and name checks are functions over text, each with a canary that feeds it a
/// defect it must report. The refusals need none: each case IS a defect the script must report.
/// </para>
/// </remarks>
public sealed class FeedPackageTests
{
    /// <summary>
    /// What each template must say and must not say. A line is matched on text with its
    /// whole-line comments taken out, so a word in the explanation of a line never counts as the
    /// line, and with a list dash taken off both sides.
    /// </summary>
    /// <remarks>
    /// <c>Entries</c> are the installers of a WinGet manifest IN ORDER, each as the lines it must
    /// hold - a line starting with <c>!</c> is one it must not hold.
    /// </remarks>
    private static readonly TemplateRule[] Rules =
    [
        // The installer FIRST, because that is what a fresh install takes, and the full archive
        // second, with no scope, for --scope user. Why stands in the template.
        new("packaging/winget/installer.window.yaml.in",
            [],
            ["PortableCommandAlias"],
            [
                ["InstallerType: wix", "Scope: machine", "ElevationRequirement: elevatesSelf", "InstallerUrl: {{MSI_URL}}",
                 "InstallerSha256: {{MSI_SHA256}}", "ProductCode: '{{MSI_PRODUCT_CODE}}'", "UpgradeCode: '{{MSI_UPGRADE_CODE}}'",
                 "{{WINDOW_COMMAND}}", "{{CLI_COMMAND}}"],
                ["InstallerType: zip", "NestedInstallerType: portable", "RelativeFilePath: {{APP_ZIP_EXE}}", "ArchiveBinariesDependOnPath: true",
                 "InstallerUrl: {{APP_ZIP_URL}}", "InstallerSha256: {{APP_ZIP_SHA256}}", "{{WINDOW_COMMAND}}", "{{CLI_COMMAND}}", "!Scope:"],
            ]),

        // The command line reaches PATH through its own folder, so the scenario library sits next
        // to it, and no link is made.
        new("packaging/winget/installer.cli.yaml.in",
            ["InstallerType: zip", "NestedInstallerType: portable", "RelativeFilePath: {{CLI_ZIP_EXE}}", "ArchiveBinariesDependOnPath: true", "{{CLI_COMMAND}}"],
            ["PortableCommandAlias", "Scope:"],
            [["InstallerUrl: {{CLI_ZIP_URL}}", "InstallerSha256: {{CLI_ZIP_SHA256}}"]]),

        // The installer makes the Start menu entry and the PATH entry, so the package makes
        // nothing of its own that it would have to take away again.
        new("packaging/chocolatey/tools/chocolateyinstall.window.ps1.in",
            ["fileType       = 'msi'", "url64bit       = '{{MSI_URL}}'", "checksum64     = '{{MSI_SHA256}}'", "checksumType64 = 'sha256'",
             "validExitCodes = @(0, 3010, 1641)", "Install-ChocolateyPackage @packageArgs"],
            ["Install-ChocolateyZipPackage", "Install-ChocolateyShortcut", "Install-BinFile"],
            null),

        // Found again by the upgrade code, whichever build of it is installed.
        new("packaging/chocolatey/tools/chocolateyuninstall.window.ps1.in",
            ["$upgradeCode = '{{MSI_UPGRADE_CODE}}'", "$related = $installer.RelatedProducts($upgradeCode)", "-FileType 'msi' `"],
            [],
            null),

        new("packaging/chocolatey/tools/chocolateyinstall.cli.ps1.in",
            ["Install-ChocolateyZipPackage `", "-Url64bit '{{CLI_ZIP_URL}}' `", "-Checksum64 '{{CLI_ZIP_SHA256}}' `", "-UnzipLocation $toolsDir"],
            ["Install-ChocolateyShortcut", "Install-BinFile"],
            null),
    ];

    /// <summary>
    /// The names a person installs and upgrades by. Public for good: a new one is a new package
    /// beside the old.
    /// </summary>
    private static readonly (string Kind, string Key, string Name)[] PublishedNames =
    [
        ("window", "WingetId", "DonislawDev.VirtualPeripheralLab"),
        ("cli", "WingetId", "DonislawDev.VirtualPeripheralLab.CLI"),
        ("window", "ChocoId", "virtual-peripheral-lab"),
        ("cli", "ChocoId", "virtual-peripheral-lab-cli"),
        ("window", "Moniker", "virtualperipherallab"),
        ("cli", "Moniker", "virtualperipherallab-cli"),
    ];

    [Fact]
    public void EveryTemplateHasItsShape()
    {
        IReadOnlyDictionary<string, string> texts = Rules.ToDictionary(rule => rule.File, rule => Text(rule.File), StringComparer.Ordinal);
        IReadOnlyList<string> problems = ShapeProblems(texts);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));

        Assert.False(File.Exists(Path.Combine(ProjectGraph.RepositoryRoot(), "packaging", "chocolatey", "tools", "chocolateyuninstall.cli.ps1.in")),
            "The command line package makes nothing outside its own folder, so Chocolatey takes it all away and needs no uninstall script.");
    }

    [Fact]
    public void TheShapeCheckReportsALostLineAForbiddenLineAndInstallersOutOfPlace()
    {
        foreach (TemplateRule rule in Rules)
        {
            var texts = Rules.ToDictionary(other => other.File, other => Text(other.File), StringComparer.Ordinal);
            string clean = texts[rule.File];

            string lost = rule.Lines.FirstOrDefault() ?? rule.Entries![0][0];
            texts[rule.File] = string.Join('\n', clean.Split('\n').Where(line => Normal(line) != lost));
            Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains(lost, StringComparison.Ordinal));

            if (rule.Absent.Length > 0)
            {
                texts[rule.File] = clean + "\n" + rule.Absent[0];
                Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains(rule.Absent[0], StringComparison.Ordinal));
            }

            if (rule.Entries is null)
            {
                continue;
            }

            // One installer more, and one fewer.
            texts[rule.File] = WithEntries(clean, entries => [.. entries, entries[0]]);
            Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains("installers", StringComparison.Ordinal));
            texts[rule.File] = WithEntries(clean, entries => entries[..^1]);
            Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains("installers", StringComparison.Ordinal));

            if (rule.Entries.Length >= 2)
            {
                // The same installers in the other order: a fresh install would take the archive.
                texts[rule.File] = WithEntries(clean, entries => [entries[1], entries[0], .. entries[2..]]);
                Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains("installer 1", StringComparison.Ordinal));

                // A scope given to the archive, which would keep it from --scope user.
                texts[rule.File] = WithEntries(clean, entries => [entries[0], entries[1] + "\n  Scope: user", .. entries[2..]]);
                Assert.Contains(ShapeProblems(texts), problem => problem.StartsWith(rule.File, StringComparison.Ordinal) && problem.Contains("Scope:", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void ThePackageNamesAreThePublishedOnes()
    {
        IReadOnlyList<string> problems = NameProblems(Text("packaging/build-feeds.ps1"));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheNameCheckReportsTwoPackagesWithTheirNamesSwapped()
    {
        // The two blocks with their names swapped still hold all six names, and the window would
        // render as the command line - so each name is looked for inside its own package's block.
        string swapped = Text("packaging/build-feeds.ps1")
            .Replace("Kind       = 'window'", "Kind       = 'swap'", StringComparison.Ordinal)
            .Replace("Kind       = 'cli'", "Kind       = 'window'", StringComparison.Ordinal)
            .Replace("Kind       = 'swap'", "Kind       = 'cli'", StringComparison.Ordinal);
        Assert.Equal(PublishedNames.Length, NameProblems(swapped).Count);
    }

    [Fact]
    public void TheUpgradeCodeReachesThePackagesOnlyThroughTheInstallerSource()
    {
        string root = ProjectGraph.RepositoryRoot();
        string code = Regex.Match(File.ReadAllText(Path.Combine(root, "packaging", "build-msi.ps1")), @"(?m)^\$UpgradeCode = '([0-9A-F-]{36})'", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        Assert.True(code.Length == 36, "build-msi.ps1 no longer assigns $UpgradeCode, so this check does not know what to look for.");

        string[] files = new[] { Path.Combine(root, "packaging", "build-feeds.ps1") }
            .Concat(new[] { "winget", "chocolatey" }.SelectMany(dir => Directory.EnumerateFiles(Path.Combine(root, "packaging", dir), "*", SearchOption.AllDirectories)))
            .ToArray();
        Assert.True(files.Length >= 9, $"Read {files.Length} files, so this check is not reading the templates.");

        var carriers = files.Where(file => File.ReadAllText(file).Contains(code, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToList();
        Assert.True(carriers.Count == 0,
            $"{string.Join(", ", carriers)} carries the UpgradeCode itself. It comes from build-msi.ps1 -SourceOnly, so a copy cannot stay behind when the script changes.");
    }

    /// <summary>
    /// Folders that are not a published release, each as the one thing it holds otherwise and the
    /// words the refusal has to say.
    /// </summary>
    private static readonly (string Change, string Says)[] NotAPublishedRelease =
    [
        ("remove:SHA256SUMS", "is not there"),
        ("unlist:VirtualPeripheralLab-win-x64.msi", "has no line for VirtualPeripheralLab-win-x64.msi"),
        ("remove:vpl-cli-win-x64.zip", "vpl-cli-win-x64.zip is not in"),
        ("overwrite:VirtualPeripheralLab-win-x64.zip", "hashes to"),
        ("append:not a sum", "has a line that is not"),
        ("twice", "twice"),
        ("remove-folder", "is not a folder"),
        ("not-an-archive:cli", "vpl-cli-win-x64.zip could not be read as an archive"),
        ("without:cli", "vpl-cli-win-x64.zip holds no vpl/vpl.exe"),
        ("as-text:full", "VirtualPeripheralLab/vpl-gui.exe in VirtualPeripheralLab-win-x64.zip is version ''"),
        ("foreign:full", "VirtualPeripheralLab/vpl-gui.exe in VirtualPeripheralLab-win-x64.zip is version '7."),
        ("declares-huge:cli", "vpl-cli-win-x64.zip declares vpl/vpl.exe at 4026531840 bytes"),
        ("declares-less:cli", "vpl-cli-win-x64.zip does not hold vpl/vpl.exe the way its header declares it - "),
    ];

    [Fact]
    public async Task EveryFolderThatIsNotAPublishedReleaseIsRefusedAndLeavesNothing()
    {
        // All at once rather than as rows of a theory: each case is its own PowerShell process,
        // most of a second to start, and rows of one class run one after another.
        string[] failures = await Task.WhenAll(NotAPublishedRelease.Select(refusal => Task.Run(() => Refused(refusal.Change, refusal.Says))));
        failures = [.. failures.Where(failure => failure.Length > 0)];
        Assert.True(failures.Length == 0, string.Join(Environment.NewLine + Environment.NewLine, failures));
    }

    /// <summary>Nothing when the script refused this folder with these words and left nothing, else why not.</summary>
    private static string Refused(string change, string says)
    {
        string dir = FeedRelease.Case();
        try
        {
            string release = FeedRelease.Folder(dir, change);
            (int code, string said) = FeedRelease.BuildFeeds(FeedRelease.Tag(), release, Path.Combine(dir, "out"));
            if (code != 1 || !said.Contains(says, StringComparison.Ordinal))
            {
                return $"{change}: exited {code} and said:{Environment.NewLine}{said}{Environment.NewLine}want exit 1 and \"{says}\"";
            }

            // A refusal ending in a dash promises its cause after it. The cause differs by runtime,
            // so only that one is there is held - a sentence that dropped it would still match above.
            if (says.EndsWith(" - ", StringComparison.Ordinal) && !Regex.IsMatch(said, Regex.Escape(says) + @"\S", RegexOptions.None, TimeSpan.FromSeconds(5)))
            {
                return $"{change}: said \"{says}\" with no cause after it:{Environment.NewLine}{said}";
            }

            string[] left = FeedRelease.Left(dir).Where(name => name != "release").ToArray();
            return left.Length == 0 ? "" : $"{change}: left {string.Join(", ", left)} behind.";
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Every line a template lacks, every line it must not have, and installers out of place.</summary>
    private static List<string> ShapeProblems(IReadOnlyDictionary<string, string> texts)
    {
        var problems = new List<string>();
        foreach (TemplateRule rule in Rules)
        {
            string text = texts[rule.File];
            string[] lines = text.Split('\n').Select(Normal).ToArray();
            foreach (string wanted in rule.Lines.Where(wanted => !lines.Contains(wanted, StringComparer.Ordinal)))
            {
                problems.Add($"{rule.File} has no line '{wanted}'.");
            }

            foreach (string absent in rule.Absent.Where(absent => lines.Any(line => line.Contains(absent, StringComparison.Ordinal))))
            {
                problems.Add($"{rule.File} says '{absent}', which this package must not do.");
            }

            if (rule.Entries is null)
            {
                continue;
            }

            (List<string> entries, _, _) = Installers(text);
            if (entries.Count != rule.Entries.Length)
            {
                problems.Add($"{rule.File} lists {entries.Count} installers, and it lists {rule.Entries.Length}.");
                continue;
            }

            for (int index = 0; index < entries.Count; index++)
            {
                string[] held = entries[index].Split('\n').Select(Normal).ToArray();
                foreach (string wanted in rule.Entries[index])
                {
                    bool forbidden = wanted.StartsWith('!');
                    string line = forbidden ? wanted[1..] : wanted;
                    bool there = forbidden ? held.Any(each => each.StartsWith(line, StringComparison.Ordinal)) : held.Contains(line, StringComparer.Ordinal);
                    if (there == forbidden)
                    {
                        problems.Add(forbidden
                            ? $"{rule.File} installer {index + 1} says '{line}', which it must not."
                            : $"{rule.File} installer {index + 1} has no line '{line}'.");
                    }
                }
            }
        }

        return problems;
    }

    /// <summary>
    /// The entries of the top-level Installers list of a WinGet manifest, each as its own lines,
    /// with where the list starts and ends. Enough YAML for the files this project writes, not a parser.
    /// </summary>
    private static (List<string> Entries, int Start, int End) Installers(string manifest)
    {
        string[] lines = manifest.Split('\n');
        int start = Array.IndexOf(lines, "Installers:");
        if (start < 0)
        {
            return ([], 0, 0);
        }

        int end = Array.FindIndex(lines, start + 1, line => line.Length > 0 && line[0] != ' ' && line[0] != '-');
        end = end < 0 ? lines.Length : end;

        // An entry starts with a dash at the start of its line, and every line under it belongs to it.
        var entries = new List<string>();
        foreach (string line in lines[(start + 1)..end])
        {
            if (line.StartsWith("- ", StringComparison.Ordinal) || entries.Count == 0)
            {
                entries.Add(line);
                continue;
            }

            entries[^1] += "\n" + line;
        }

        return (entries, start, end);
    }

    /// <summary>The manifest with its installers replaced by what <paramref name="change"/> makes of them.</summary>
    private static string WithEntries(string manifest, Func<List<string>, List<string>> change)
    {
        (List<string> entries, int start, int end) = Installers(manifest);
        string[] lines = manifest.Split('\n');
        return string.Join('\n', lines[..(start + 1)].Concat(change(entries)).Concat(lines[end..]));
    }

    /// <summary>A line as the checks compare it: trimmed, with a list dash taken off.</summary>
    private static string Normal(string line)
    {
        string trimmed = line.Trim();
        return trimmed.StartsWith("- ", StringComparison.Ordinal) ? trimmed[2..].TrimStart() : trimmed;
    }

    /// <summary>Every published name that its own package's block of build-feeds.ps1 does not give.</summary>
    private static List<string> NameProblems(string script)
    {
        var problems = new List<string>();
        foreach ((string kind, string key, string name) in PublishedNames)
        {
            string pattern = $@"(?m)^\s*Kind\s*=\s*'{kind}'\s*$(?:(?!^\s*Kind\s*=)[\s\S])*?^\s*{key}\s*=\s*'{Regex.Escape(name)}'\s*$";
            if (!Regex.IsMatch(script, pattern, RegexOptions.None, TimeSpan.FromSeconds(5)))
            {
                problems.Add($"The {kind} package of build-feeds.ps1 does not say {key} = '{name}'.");
            }
        }

        return problems;
    }

    /// <summary>A file of the repository with its whole-line comments taken out.</summary>
    private static string Text(string relative) =>
        string.Join('\n', File.ReadAllLines(Path.Combine(ProjectGraph.RepositoryRoot(), relative.Replace('/', Path.DirectorySeparatorChar)))
            .Where(line => !line.TrimStart().StartsWith('#')));

    /// <summary>One template's lines that must be there, fragments that must not, and its installers in order when it is a manifest.</summary>
    private sealed record TemplateRule(string File, string[] Lines, string[] Absent, string[][]? Entries);
}
