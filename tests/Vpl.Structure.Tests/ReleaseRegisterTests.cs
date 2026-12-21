using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The register a release is built from stays the truth about the projects, the package
/// versions, the notices and every place that spells a published file name.
/// </summary>
/// <remarks>
/// <c>packaging/components.json</c> is read by four scripts and three workflows, and each
/// of them fails loudly only at release time - on the machine with the card, with the
/// owner waiting. These checks move every disagreement that can be read from the tree to
/// the pull request that makes it.
///
/// Each check is a function over text, with a canary that feeds it a defect it must
/// report. The tests over the real files then prove only that the real files are clean,
/// and each carries a floor, so a reader that finds nothing cannot pass as a clean tree.
///
/// ⚠️ WHAT THIS DOES NOT SEE. Whether the register matches what a publish actually
/// carries - that needs a publish, and <c>packaging/sbom.ps1</c> asks it on every build of
/// <c>build.yml</c>. What the installer does on a machine - <c>installer.yml</c> asks that.
/// </remarks>
public sealed class ReleaseRegisterTests
{
    /// <summary>
    /// The installer's upgrade code, a second copy that does not move with the one in
    /// <c>packaging/build-msi.ps1</c>.
    /// </summary>
    /// <remarks>
    /// The product, not a build: every machine finds the installed version through it, and
    /// a changed one would leave the old install beside the new one for good. Generated once,
    /// 2026-12-15. If this test is red, the script moved - put it back.
    /// </remarks>
    private const string UpgradeCode = "6E00229E-E3D1-4475-A642-0BC4A9E18136";

    [Fact]
    public void EveryProgramIsTheExecutableItsProjectBuilds()
    {
        string root = ProjectGraph.RepositoryRoot();
        Register register = Register.Read(root);

        Assert.True(register.Programs.Count >= 2, $"The register names {register.Programs.Count} programs, and this product has two.");
        IReadOnlyList<string> problems = ProgramMismatches(register.Programs, project => AssemblyNameOf(Path.Combine(root, project)));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheProgramCheckReportsAWrongExecutableAndAMissingProject()
    {
        var programs = new Dictionary<string, ReleaseProgram>(StringComparer.Ordinal)
        {
            ["cli"] = new("src/Cli.csproj", "vpl.exe"),
            ["window"] = new("src/Gui.csproj", "vpl-window.exe"),
            ["ghost"] = new("src/Ghost.csproj", "ghost.exe"),
        };
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { ["src/Cli.csproj"] = "vpl", ["src/Gui.csproj"] = "vpl-gui" };

        IReadOnlyList<string> problems = ProgramMismatches(programs, project => names.GetValueOrDefault(project));

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("vpl-window.exe", StringComparison.Ordinal) && p.Contains("vpl-gui.exe", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("src/Ghost.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryShippedPackageIsInTheRegisterAtItsCentralVersion()
    {
        string root = ProjectGraph.RepositoryRoot();
        Register register = Register.Read(root);
        IReadOnlyDictionary<string, string> central = CentralVersions(Path.Combine(root, "Directory.Packages.props"));
        IReadOnlyList<string> shipped = PackagesReferencedUnder(Path.Combine(root, "src"));

        Assert.True(shipped.Count >= 4, $"Only {shipped.Count} package references were read under src, so the check below would prove nothing.");
        IReadOnlyList<string> problems = VersionProblems(register.Components, central, shipped);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheVersionCheckReportsADriftedVersionAndAnUnregisteredPackage()
    {
        Component[] components =
        [
            new("YamlDotNet", "18.1.0", "nuget", "YamlDotNet.dll"),
            new("WPF-UI", "4.3.0", "nuget", "Wpf.Ui.dll"),
            new("System.CodeDom", "10.0.16", "nuget", "System.CodeDom.dll"),
            new("Microsoft.NETCore.App.Runtime.win-x64", null, "dotnet-runtime-pack", "Microsoft.NETCore.App"),
        ];
        var central = new Dictionary<string, string>(StringComparer.Ordinal) { ["YamlDotNet"] = "18.1.1", ["WPF-UI"] = "4.3.0", ["New.Package"] = "1.0.0" };

        IReadOnlyList<string> problems = VersionProblems(components, central, ["YamlDotNet", "WPF-UI", "New.Package"]);

        // System.CodeDom arrives with another package and has no central version, and the
        // runtime pack carries none by design - neither is a problem.
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("YamlDotNet", StringComparison.Ordinal) && p.Contains("18.1.1", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("New.Package", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryComponentIsNamedInTheNoticesWithItsVersion()
    {
        string root = ProjectGraph.RepositoryRoot();
        Register register = Register.Read(root);
        string notices = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-NOTICES.md"), Encoding.UTF8);

        Assert.True(register.Components.Count >= 8, $"The register lists {register.Components.Count} components, and this product ships nine.");
        IReadOnlyList<string> problems = NoticeProblems(register.Components, notices);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheNoticeCheckReportsAMissingNameAndAStaleVersion()
    {
        const string notices = "`YamlDotNet.dll` from YamlDotNet 18.1.0\n`Microsoft.NETCore.App`\n";
        Component[] components =
        [
            new("YamlDotNet", "18.1.1", "nuget", "YamlDotNet.dll"),
            new("WPF-UI", "4.3.0", "nuget", "Wpf.Ui.dll"),
            new("Microsoft.NETCore.App.Runtime.win-x64", null, "dotnet-runtime-pack", "Microsoft.NETCore.App"),
        ];

        IReadOnlyList<string> problems = NoticeProblems(components, notices);

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("YamlDotNet 18.1.1", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("Wpf.Ui.dll", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("WPF-UI 4.3.0", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryPlaceThatSpellsAPublishedFileSpellsItTheWayTheRegisterDoes()
    {
        string root = ProjectGraph.RepositoryRoot();
        Register register = Register.Read(root);
        Package full = register.Packages[register.InstallerFrom];
        string Read(string relative) => File.ReadAllText(Path.Combine(root, relative), Encoding.UTF8);

        var expected = new List<(string Where, string Text, string Needed)>();
        foreach (Package package in register.Packages.Values)
        {
            expected.Add(("release.yml", Read(".github/workflows/release.yml"), $"dist/{package.Zip}"));
        }

        string attest = Read(".github/workflows/attest-signed.yml");
        expected.Add(("attest-signed.yml", attest, $"FULL_ZIP: {full.Zip}"));
        expected.Add(("attest-signed.yml", attest, $"CLI_ZIP: {register.Packages["cli"].Zip}"));
        expected.Add(("attest-signed.yml", attest, $"INSTALLER: {register.Installer}"));
        expected.Add(("installer.yml", Read(".github/workflows/installer.yml"), $"-Package dist/staging/{full.Folder}"));

        string readme = Read("README.md");
        string commands = VerifyCommands(readme);
        foreach (string file in register.Packages.Values.Select(package => package.Zip).Append(register.Installer))
        {
            expected.Add(("README.md, the table of files", readme, $"| `{file}` |"));
            expected.Add(("README.md, the checksum commands", commands, $"(Get-FileHash {file} -Algorithm SHA256)"));
            expected.Add(("README.md, the attestation commands", commands, $"gh attestation verify {file} "));
            expected.Add(("README.md, the attestation commands", commands, $"--bundle {file}.sigstore.json"));
        }

        Assert.True(expected.Count >= 15, $"Only {expected.Count} spellings were collected, so the check below would prove nothing.");
        IReadOnlyList<string> problems = Absent(expected);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheSpellingCheckReportsANameTheTextDoesNotCarry()
    {
        IReadOnlyList<string> problems = Absent(
        [
            ("a.yml", "subject-path: dist/VirtualPeripheralLab-win-x64.zip", "dist/VirtualPeripheralLab-win-x64.zip"),
            ("b.yml", "INSTALLER: Old-Name.msi", "INSTALLER: VirtualPeripheralLab-win-x64.msi"),
        ]);

        Assert.Equal(["b.yml does not carry 'INSTALLER: VirtualPeripheralLab-win-x64.msi'"], problems);
    }

    [Fact]
    public void TheVerifyCommandsAreReadOnlyFromTheirMarkedBlock()
    {
        const string readme = "```powershell\noutside\n```\n<!-- verify-commands -->\n```powershell\ninside one\ninside two\n```\n<!-- /verify-commands -->\n";

        Assert.Equal("\ninside one\ninside two\n", VerifyCommands(readme));
        Assert.Equal(string.Empty, VerifyCommands("no block at all"));
    }

    [Fact]
    public void TheInstallerKeepsItsUpgradeCode()
    {
        string script = File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot(), "packaging", "build-msi.ps1"), Encoding.UTF8);

        Assert.Contains($"$UpgradeCode = '{UpgradeCode}'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInstallerTemplateRunsNoCodeOfItsOwn()
    {
        XDocument template = XDocument.Load(Path.Combine(ProjectGraph.RepositoryRoot(), "packaging", "msi", "VirtualPeripheralLab.wxs"));

        IReadOnlyList<string> problems = TemplateProblems(template);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheTemplateCheckReportsACustomActionAnExtensionAndARestartManager()
    {
        XDocument template = XDocument.Parse(
            """
            <Wix xmlns="http://wixtoolset.org/schemas/v4/wxs" xmlns:util="http://wixtoolset.org/schemas/v4/wxs/util">
              <Package>
                <CustomAction Id="Run" />
                <Property Id="MSIRESTARTMANAGERCONTROL" Value="Enable" />
              </Package>
            </Wix>
            """);

        IReadOnlyList<string> problems = TemplateProblems(template);

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("CustomAction", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("wxs/util", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("MSIRESTARTMANAGERCONTROL", StringComparison.Ordinal));
    }

    [Fact]
    public void TheSigningPinIsAFingerprintWithATimestampAuthority()
    {
        using JsonDocument pin = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot(), "packaging", "codesign.json"), Encoding.UTF8));

        Assert.Matches("^[0-9a-f]{64}$", pin.RootElement.GetProperty("certificate_sha256").GetString());
        Assert.StartsWith("http", pin.RootElement.GetProperty("timestamp_url").GetString(), StringComparison.Ordinal);
    }

    /// <summary>One program of the register.</summary>
    internal sealed record ReleaseProgram(string Project, string Executable);

    /// <summary>One archive of the register.</summary>
    internal sealed record Package(string Zip, string Folder);

    /// <summary>One third-party component of the register, and the programs it ships in.</summary>
    internal sealed record Component(string Name, string? Version, string Kind, string Notice)
    {
        /// <summary>The program ids of the register this component is inside, such as window and cli.</summary>
        public IReadOnlyList<string> In { get; init; } = [];
    }

    /// <summary>The parts of <c>packaging/components.json</c> these checks read.</summary>
    /// <remarks>
    /// Internal rather than private since the outbound guard (<see cref="OutboundGuards"/>)
    /// reads the same register to know which libraries it must have looked inside - one reader
    /// of one file, so the two guards cannot disagree about what ships.
    /// </remarks>
    internal sealed record Register(
        IReadOnlyDictionary<string, ReleaseProgram> Programs,
        IReadOnlyDictionary<string, Package> Packages,
        IReadOnlyList<Component> Components,
        string Installer,
        string InstallerFrom)
    {
        public static Register Read(string root)
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "packaging", "components.json"), Encoding.UTF8));
            JsonElement top = document.RootElement;

            var programs = top.GetProperty("programs").EnumerateObject().ToDictionary(
                entry => entry.Name,
                entry => new ReleaseProgram(entry.Value.GetProperty("project").GetString()!, entry.Value.GetProperty("executable").GetString()!),
                StringComparer.Ordinal);
            var packages = top.GetProperty("packages").EnumerateObject().ToDictionary(
                entry => entry.Name,
                entry => new Package(entry.Value.GetProperty("zip").GetString()!, entry.Value.GetProperty("folder").GetString()!),
                StringComparer.Ordinal);
            var components = top.GetProperty("components").EnumerateArray().Select(entry => new Component(
                entry.GetProperty("name").GetString()!,
                entry.TryGetProperty("version", out JsonElement version) ? version.GetString() : null,
                entry.GetProperty("kind").GetString()!,
                entry.GetProperty("notice").GetString()!)
            {
                In = [.. entry.GetProperty("in").EnumerateArray().Select(program => program.GetString()!)],
            }).ToList();
            JsonElement installer = top.GetProperty("installer");

            return new Register(programs, packages, components, installer.GetProperty("file").GetString()!, installer.GetProperty("from").GetString()!);
        }
    }

    /// <summary>Every program whose project is missing or builds another executable.</summary>
    private static List<string> ProgramMismatches(IReadOnlyDictionary<string, ReleaseProgram> programs, Func<string, string?> assemblyNameOf)
    {
        var problems = new List<string>();
        foreach ((string id, ReleaseProgram program) in programs)
        {
            string? name = assemblyNameOf(program.Project);
            if (name is null)
            {
                problems.Add($"program '{id}' names {program.Project}, which is not a project of this repository.");
            }
            else if (!string.Equals(name + ".exe", program.Executable, StringComparison.Ordinal))
            {
                problems.Add($"program '{id}' says {program.Executable}, and {program.Project} builds {name}.exe.");
            }
        }

        return problems;
    }

    /// <summary>
    /// Every package version that disagrees with the central one, and every package a shipped
    /// project references that the register does not name.
    /// </summary>
    private static List<string> VersionProblems(IEnumerable<Component> components, IReadOnlyDictionary<string, string> central, IEnumerable<string> shipped)
    {
        var problems = new List<string>();
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Component component in components)
        {
            named.Add(component.Name);
            if (component.Version is not null && central.TryGetValue(component.Name, out string? version)
                && !string.Equals(version, component.Version, StringComparison.Ordinal))
            {
                problems.Add($"packaging/components.json says {component.Name} {component.Version}, and Directory.Packages.props says {version}.");
            }
        }

        foreach (string package in shipped.Where(package => !named.Contains(package)))
        {
            problems.Add($"a project under src references {package}, and packaging/components.json does not name it.");
        }

        return problems;
    }

    /// <summary>
    /// Every component the notices do not name, and every package whose name and version do
    /// not stand together in them.
    /// </summary>
    private static List<string> NoticeProblems(IEnumerable<Component> components, string notices)
    {
        var problems = new List<string>();
        foreach (Component component in components)
        {
            if (!notices.Contains(component.Notice, StringComparison.Ordinal))
            {
                problems.Add($"THIRD-PARTY-NOTICES.md does not name {component.Notice} ({component.Name}).");
            }

            if (component.Version is not null && !notices.Contains($"{component.Name} {component.Version}", StringComparison.Ordinal))
            {
                problems.Add($"THIRD-PARTY-NOTICES.md does not say {component.Name} {component.Version}.");
            }
        }

        return problems;
    }

    /// <summary>Every expected spelling the text it belongs to does not carry.</summary>
    private static List<string> Absent(IEnumerable<(string Where, string Text, string Needed)> expected) =>
        expected
            .Where(entry => !entry.Text.Contains(entry.Needed, StringComparison.Ordinal))
            .Select(entry => $"{entry.Where} does not carry '{entry.Needed}'")
            .ToList();

    /// <summary>
    /// The PowerShell inside the README's marked verification block - the commands
    /// verify-release.yml runs as written. Empty when there is no such block.
    /// </summary>
    private static string VerifyCommands(string readme)
    {
        Match block = Regex.Match(
            readme,
            @"<!-- verify-commands -->\s*```powershell(?<body>.*?)```\s*<!-- /verify-commands -->",
            RegexOptions.Singleline | RegexOptions.CultureInvariant,
            RegexLimit.Time);
        return block.Success ? block.Groups["body"].Value.Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;
    }

    /// <summary>What an installer template must not carry: code of its own or of WiX's.</summary>
    private static List<string> TemplateProblems(XDocument template)
    {
        const string wix = "http://wixtoolset.org/schemas/v4/wxs";
        string[] forbidden = ["CustomAction", "CustomActionRef", "Binary", "BinaryRef", "UI", "UIRef"];
        var problems = new List<string>();

        foreach (XAttribute space in template.Descendants().Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
        {
            if (!string.Equals(space.Value, wix, StringComparison.Ordinal))
            {
                problems.Add($"the template declares {space.Value}, an extension of WiX - an extension brings code of its own.");
            }
        }

        foreach (XElement element in template.Descendants().Where(element => forbidden.Contains(element.Name.LocalName, StringComparer.Ordinal)))
        {
            problems.Add($"the template carries <{element.Name.LocalName}>, which runs or embeds code.");
        }

        XElement? restart = template.Descendants().FirstOrDefault(element =>
            element.Name.LocalName == "Property" && (string?)element.Attribute("Id") == "MSIRESTARTMANAGERCONTROL");
        if ((string?)restart?.Attribute("Value") != "Disable")
        {
            problems.Add("the template does not set MSIRESTARTMANAGERCONTROL to Disable, so an upgrade could close a run that holds a device.");
        }

        return problems;
    }

    /// <summary>The assembly name a project builds, or null when there is no such project.</summary>
    private static string? AssemblyNameOf(string project)
    {
        if (!File.Exists(project))
        {
            return null;
        }

        string? declared = XDocument.Load(project).Descendants().FirstOrDefault(element => element.Name.LocalName == "AssemblyName")?.Value;
        return string.IsNullOrWhiteSpace(declared) ? Path.GetFileNameWithoutExtension(project) : declared.Trim();
    }

    /// <summary>The central version of every package, by name.</summary>
    private static Dictionary<string, string> CentralVersions(string props) =>
        XDocument.Load(props).Descendants()
            .Where(element => element.Name.LocalName == "PackageVersion")
            .ToDictionary(
                element => (string)element.Attribute("Include")!,
                element => (string)element.Attribute("Version")!,
                StringComparer.OrdinalIgnoreCase);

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
}
