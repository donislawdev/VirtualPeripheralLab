using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Holds everything AROUND the analysers, which the analysers cannot see: that the rules chosen
/// for this project are still on, that nothing turns them off for one project, and that every
/// place the code steps around them is counted. The other build settings that would vanish just
/// as quietly are held the same way: the audit of packages, and the switch that keeps code
/// named in an environment variable from running before the program.
///
/// A check that has vanished cannot say so. Deleting a line from .editorconfig turns a red build
/// green and leaves it looking exactly as guarded as before, so the configuration is recorded
/// twice, there and here, and the two must agree. Adding a rule means writing it in both places.
/// So does dropping one, and that is where the decision gets made on purpose.
///
/// <b>What this does not prove:</b> that an analyser runs, or that a rule finds what it should.
/// Four rules were left out of .editorconfig because planted defects showed they report nothing
/// here - the file says which and why.
/// </summary>
public sealed class AnalyzerRuleGuards
{
    private const string Shared = "Directory.Build.props";
    private const string Packages = "Directory.Packages.props";

    /// <summary>
    /// Every setting in .editorconfig, exactly: section, key and value. The whole file rather than
    /// the sections naming .cs, because a severity under <c>[*]</c> reaches C# as well.
    /// </summary>
    private static readonly string[] Recorded =
    [
        "(top) root = true",
        "[*.cs] csharp_style_namespace_declarations = file_scoped:warning",
        "[*.cs] dotnet_style_readonly_field = true:warning",
        "[*.cs] dotnet_style_require_accessibility_modifiers = for_non_interface_members:warning",
        "[*.cs] dotnet_diagnostic.CA1031.severity = warning",
        "[*.cs] dotnet_diagnostic.CA2000.severity = warning",
        "[*.cs] dotnet_diagnostic.CA1849.severity = warning",
        "[*.cs] dotnet_diagnostic.CA2007.severity = warning",
        "[*.cs] dotnet_diagnostic.CA2016.severity = warning",
        "[*.cs] dotnet_diagnostic.MA0009.severity = warning",
        "[*.cs] dotnet_diagnostic.MA0011.severity = warning",
        "[*.cs] dotnet_diagnostic.IDE0051.severity = warning",
        "[*.cs] dotnet_diagnostic.IDE0052.severity = warning",
        "[*.cs] dotnet_diagnostic.IDE0060.severity = warning",
        "[*.cs] dotnet_diagnostic.IDE0005.severity = warning",
        "[*.cs] dotnet_diagnostic.MA0002.severity = none",
        "[*.cs] dotnet_diagnostic.MA0048.severity = none",
        "[*.cs] dotnet_diagnostic.MA0006.severity = none",
        "[*.cs] dotnet_diagnostic.MA0051.severity = none",
        "[*.cs] dotnet_diagnostic.MA0023.severity = none",
        "[*.cs] dotnet_diagnostic.MA0008.severity = none",
        "[*.cs] dotnet_diagnostic.MA0004.severity = none",
        "[*.cs] dotnet_diagnostic.CS1591.severity = none",
        "[*.cs] dotnet_diagnostic.CS1573.severity = none",
        "[tests/**.cs] dotnet_diagnostic.CA2007.severity = none",
    ];

    /// <summary>
    /// Every way the code steps around the compiler, counted by rule, product and tests together.
    /// Exact, like every number the shape guards hold: fewer means lower it here, more means a
    /// warning was silenced and this is where that is written down.
    /// </summary>
    private static readonly Dictionary<string, int> Escapes = new(StringComparer.Ordinal)
    {
        ["#pragma warning disable CA1031"] = 17,
        ["#pragma warning disable CA2000"] = 8,
    };

    /// <summary>
    /// Build properties and items that turn a check off, weaken it, keep a finding from failing
    /// the build, or load a configuration this guard never reads. Only the shared file may set one,
    /// and only as <see cref="SharedMustSay"/> has it.
    /// </summary>
    private static readonly string[] Switches =
    [
        "RunAnalyzers", "RunAnalyzersDuringBuild", "EnableNETAnalyzers", "AnalysisLevel", "AnalysisMode",
        "CodeAnalysisRuleSet", "WarningLevel", "EnforceCodeStyleInBuild", "TreatWarningsAsErrors",
        "CodeAnalysisTreatWarningsAsErrors", "GlobalAnalyzerConfigFiles", "EditorConfigFiles",
        "PublishDocumentationFile", "PublishReferencesDocumentationFiles",
        "NuGetAudit", "NuGetAuditMode", "NuGetAuditLevel", "NuGetAuditSuppress",
        "MSBuildWarningsAsMessages", "MSBuildWarningsNotAsErrors",
        "StartupHookSupport", "EnableHotReloadInRuntimeConfigDevFile",
    ];

    /// <summary>
    /// The one command that may restore without the audit. It is the audit: it scans what the
    /// restore resolved, and the restore's own would stop at the first advisory with nothing
    /// written down to scan.
    /// </summary>
    private const string ScanOfPackages = "ci/osv_scan.sh: passes NuGetAudit to a build";

    /// <summary>What the shared file has to say, each with what is lost the day it stops saying it.</summary>
    private static readonly Dictionary<string, string> SharedMustSay = new(StringComparer.Ordinal)
    {
        ["<TreatWarningsAsErrors>true</TreatWarningsAsErrors>"] = "a finding is a line in the build log instead of a failed build",
        ["<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>"] = "the IDE rules stop running in a build",
        ["<PublishDocumentationFile>false</PublishDocumentationFile>"] = "each program's documentation file lands beside it when it is published",
        ["<PublishReferencesDocumentationFiles>false</PublishReferencesDocumentationFiles>"] =
            "the documentation files of the libraries land beside the programs when they are published",
        ["<NuGetAudit>true</NuGetAudit>"] = "whether packages are checked for published advisories is the SDK's choice again",
        ["<NuGetAuditMode>all</NuGetAuditMode>"] = "a package that arrives through another one may go unchecked",
        ["<NuGetAuditLevel>low</NuGetAuditLevel>"] = "an advisory below some severity may pass",
        ["<StartupHookSupport>false</StartupHookSupport>"] =
            "both programs run whatever DOTNET_STARTUP_HOOKS names before their own first line, as administrator too",
        ["<EnableHotReloadInRuntimeConfigDevFile>false</EnableHotReloadInRuntimeConfigDevFile>"] =
            "a Debug build by the .NET 11 SDK switches startup hooks back on",
    };

    /// <summary>
    /// A setting and a section header as the compiler's own parser reads them. Both <c>=</c> and
    /// <c>:</c> separate a key from its value, and a comment starts at the first <c>#</c> or
    /// <c>;</c> after it, so reading only one form would miss a line that overrides another.
    /// </summary>
    private static readonly Regex Setting = new(@"^\s*([\w\.\-_]+)\s*[=:]\s*(.*?)\s*([#;].*)?$", RegexOptions.None, RegexLimit.Time);

    private static readonly Regex Header = new(@"^\s*\[(([^#;]|\\#|\\;)+)\]\s*([#;].*)?$", RegexOptions.None, RegexLimit.Time);

    [Fact]
    public void TheAnalyserConfigurationIsExactlyWhatWasChosen()
    {
        Reading read = Read(File.ReadAllLines(Path.Combine(ProjectGraph.RepositoryRoot(), ".editorconfig")));
        string[] lost = [.. Recorded.Except(read.Settings, StringComparer.Ordinal)];
        string[] gained = [.. read.Settings.Except(Recorded, StringComparer.Ordinal)];

        Assert.True(
            lost.Length == 0 && gained.Length == 0 && read.SetTwice.Count == 0 && read.Ignored.Count == 0,
            ".editorconfig no longer says what was chosen. Change this list in the same commit, with the reason in .editorconfig." +
            Listed("Gone from .editorconfig:", lost) +
            Listed("Not recorded here:", gained) +
            Listed("Set twice, so the later one wins:", read.SetTwice) +
            Listed("Lines the compiler ignores without a word:", read.Ignored));
    }

    [Fact]
    public void TheReadingSeesEveryWayALineCanOverrideAnother()
    {
        Reading read = Read(
        [
            "root = true", "# a comment", "", "[*.cs]",
            "dotnet_diagnostic.CA1031.severity = warning",
            "DOTNET_diagnostic.CA1031.severity: none ; written with a colon",
            "dotnet_diagnostic.CA2000.severity warning",
            "[*]", "dotnet_diagnostic.CA2000.severity = none # under every file",
        ]);

        Assert.Equal(
            [
                "(top) root = true",
                "[*.cs] dotnet_diagnostic.CA1031.severity = warning",
                "[*.cs] DOTNET_diagnostic.CA1031.severity = none",
                "[*] dotnet_diagnostic.CA2000.severity = none",
            ],
            read.Settings);
        Assert.Equal(["[*.cs] dotnet_diagnostic.ca1031.severity"], read.SetTwice);
        Assert.Equal(["[*.cs] dotnet_diagnostic.CA2000.severity warning"], read.Ignored);
    }

    [Fact]
    public void NothingWeakensWhatTheBuildRefuses()
    {
        string root = ProjectGraph.RepositoryRoot();
        string shared = File.ReadAllText(Path.Combine(root, Shared));

        string[] problems =
        [
            .. Sources.BuildFiles().SelectMany(file => Weakenings(CodeShape.NameOf(file), File.ReadAllText(file))),
            .. Sources.BuildCommands().SelectMany(file => WeakeningArguments(CodeShape.NameOf(file), File.ReadAllText(file))).Where(found => found != ScanOfPackages),
            .. SharedMustSay.Where(said => !Contains(shared, said.Key)).Select(said => $"{Shared} no longer says {said.Key}, so {said.Value}"),
            .. SetMoreThanOnce(shared).Select(property => $"{Shared} sets {property} more than once, and the build takes the last one"),
            .. OtherConfigurations().Select(file => $"{file}: a second analyser configuration, which can override the one recorded here"),
        ];

        Assert.True(problems.Length == 0, "Something weakens what the build refuses." + Listed("Found:", problems));
        Assert.True(
            Contains(File.ReadAllText(Path.Combine(root, Packages)), "<GlobalPackageReference Include=\"Meziantou.Analyzer\""),
            $"{Packages} no longer brings Meziantou.Analyzer to every project, so every MA rule is configured and nothing runs it.");
    }

    [Theory]
    [InlineData("<RunAnalyzers>false</RunAnalyzers>")]
    [InlineData("<runanalyzersduringbuild Condition=\"true\">false</runanalyzersduringbuild>")]
    [InlineData("<TreatWarningsAsErrors>false</TreatWarningsAsErrors>")]
    [InlineData("<GlobalAnalyzerConfigFiles Include=\"quiet.txt\" />")]
    [InlineData("<NoWarn>$(NoWarn);CA1031</NoWarn>")]
    [InlineData("<WarningsNotAsErrors>IDE0005</WarningsNotAsErrors>")]
    [InlineData("<NuGetAudit>false</NuGetAudit>")]
    [InlineData("<NuGetAuditSuppress Include=\"https://github.com/advisories/GHSA-planted\" />")]
    [InlineData("<StartupHookSupport>true</StartupHookSupport>")]
    public void AProjectThatWeakensTheBuildIsNamed(string line) =>
        Assert.Single(Weakenings("src/Planted/Planted.csproj", $"<Project><PropertyGroup>{line}</PropertyGroup></Project>"));

    [Fact]
    public void ASettingTheSharedFileRepeatsIsNamed() =>
        Assert.Equal(["NuGetAudit"], SetMoreThanOnce("<NuGetAudit>true</NuGetAudit><NuGetAuditMode>all</NuGetAuditMode><NuGetAudit Condition=\"true\">false</NuGetAudit>"));

    [Theory]
    [InlineData("dotnet build Vpl.slnx -p:RunAnalyzers=false", 1)]
    [InlineData("dotnet build Vpl.slnx /property:TreatWarningsAsErrors=false", 1)]
    [InlineData("dotnet build Vpl.slnx -p:NoWarn=CA1031", 1)]
    [InlineData("dotnet build Vpl.slnx -p:Configuration=Release", 0)]
    public void ABuildCommandThatWeakensTheBuildIsNamed(string line, int expected) =>
        Assert.Equal(expected, WeakeningArguments("planted.yml", line).Count());

    [Fact]
    public void TheBuildFileScanReadsEveryProjectInTheSolution()
    {
        // A scan of build files that finds none passes everything above.
        string solution = File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot(), "Vpl.slnx"));
        string[] projects =
        [
            .. Regex.Matches(solution, "Path=\"(?<path>[^\"]+\\.csproj)\"", RegexOptions.None, RegexLimit.Time)
                .Select(match => match.Groups["path"].Value.Replace('\\', '/')),
        ];
        HashSet<string> read = [.. Sources.BuildFiles().Select(CodeShape.NameOf)];
        string[] missed = [.. projects.Append(Shared).Append(Packages).Where(file => !read.Contains(file))];

        Assert.True(projects.Length >= 12, $"The solution was read as listing {projects.Length} projects.");
        Assert.True(missed.Length == 0, "The build file scan no longer reads these." + Listed("Missed:", missed));
        string[] commands = [.. Sources.BuildCommands().Select(CodeShape.NameOf)];
        Assert.Contains(".github/workflows/build.yml", commands);
        Assert.Contains("ci/osv_scan.sh", commands);
    }

    [Fact]
    public void EveryWayAroundTheCompilerIsCounted()
    {
        Escape[] found = [.. CodeShape.Shipped.Files.Concat(CodeShape.Testing.Files).SelectMany(file => file.Escapes)];
        ILookup<string, Escape> byRule = found.ToLookup(escape => escape.Rule, StringComparer.Ordinal);
        string[] wrong =
        [
            .. byRule.Select(rule => rule.Key).Union(Escapes.Keys, StringComparer.Ordinal)
                .Where(rule => byRule[rule].Count() != Escapes.GetValueOrDefault(rule))
                .Select(rule => $"{rule}: {byRule[rule].Count()} in the code, {Escapes.GetValueOrDefault(rule)} recorded - " +
                    string.Join(", ", byRule[rule].Select(escape => escape.Where))),
        ];

        Assert.True(
            wrong.Length == 0,
            "The number of places that step around the compiler has moved. Fewer: lower the number here in the same change. " +
            "More: a warning was silenced, so write it down here with the reason beside the directive in the code." +
            Listed("Moved:", wrong));
    }

    /// <summary>What an .editorconfig says, read the way the compiler reads it.</summary>
    /// <param name="Settings">Each setting as "[section] key = value", with "(top)" above the first section.</param>
    /// <param name="SetTwice">Keys a section sets more than once, compared as the compiler does, without case.</param>
    /// <param name="Ignored">Lines that are neither blank, a comment, a section nor a setting.</param>
    private sealed record Reading(IReadOnlyList<string> Settings, IReadOnlyList<string> SetTwice, IReadOnlyList<string> Ignored);

    private static Reading Read(IEnumerable<string> lines)
    {
        var settings = new List<string>();
        var keys = new List<string>();
        var ignored = new List<string>();
        string section = "(top)";

        foreach (string line in lines.Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] is not ('#' or ';')))
        {
            if (Header.Match(line) is { Success: true } header)
            {
                section = $"[{header.Groups[1].Value}]";
            }
            else if (Setting.Match(line) is { Success: true } setting)
            {
                settings.Add($"{section} {setting.Groups[1].Value} = {setting.Groups[2].Value}");
                keys.Add($"{section} {setting.Groups[1].Value.ToLowerInvariant()}");
            }
            else
            {
                ignored.Add($"{section} {line}");
            }
        }

        return new Reading(settings, [.. keys.GroupBy(key => key, StringComparer.Ordinal).Where(key => key.Count() > 1).Select(key => key.Key)], ignored);
    }

    private static IEnumerable<string> Weakenings(string name, string text)
    {
        foreach (string property in Switches.Where(property => !(name == Shared && SharedSets(property))))
        {
            if (Regex.IsMatch(text, $@"<{property}[\s>]", RegexOptions.IgnoreCase, RegexLimit.Time))
            {
                yield return $"{name}: sets {property}";
            }
        }

        foreach (Match element in Regex.Matches(text, "<(NoWarn|WarningsNotAsErrors)[^>]*>(?<value>[^<]*)</", RegexOptions.IgnoreCase, RegexLimit.Time))
        {
            yield return $"{name}: {element.Groups[1].Value} silences {element.Groups["value"].Value.Trim()}";
        }
    }

    /// <summary>The settings <see cref="SharedMustSay"/> names that a file sets again, where the later one wins.</summary>
    private static IEnumerable<string> SetMoreThanOnce(string text) =>
        Switches.Where(SharedSets).Where(property =>
            Regex.Count(text, $@"<{property}[\s>]", RegexOptions.IgnoreCase, RegexLimit.Time) > 1);

    private static bool SharedSets(string property) =>
        SharedMustSay.Keys.Any(said => said.StartsWith($"<{property}>", StringComparison.Ordinal));

    /// <summary>The same switches passed to a build on its command line, where no build file shows them.</summary>
    private static IEnumerable<string> WeakeningArguments(string name, string text) =>
        Switches.Append("NoWarn").Append("WarningsNotAsErrors")
            .Where(property => Regex.IsMatch(text, $@"[-/]p(roperty)?:{property}=", RegexOptions.IgnoreCase, RegexLimit.Time))
            .Select(property => $"{name}: passes {property} to a build");

    /// <summary>
    /// Analyser configurations other than the one at the root. Asked by name of the folders the
    /// solution builds from, hidden files included, because the compiler reads those too.
    /// </summary>
    private static IEnumerable<string> OtherConfigurations() =>
        new[] { ".editorconfig", "*.globalconfig" }
            .SelectMany(Sources.InTheBuild)
            .Select(CodeShape.NameOf)
            .Where(name => name != ".editorconfig");

    private static string Listed(string heading, IReadOnlyCollection<string> lines) =>
        lines.Count == 0 ? string.Empty : Environment.NewLine + heading + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", lines);

    private static bool Contains(string text, string fragment) => text.Contains(fragment, StringComparison.Ordinal);
}
