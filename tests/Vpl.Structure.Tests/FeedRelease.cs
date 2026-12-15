using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vpl.Structure.Tests;

/// <summary>
/// The release folders the feed tests hand to <c>packaging/build-feeds.ps1</c>, and the run
/// of the script itself.
/// </summary>
/// <remarks>
/// A real release needs its files signed by our certificate, so a folder built here gets at
/// most as far as the signatures: this assembly stands in for every program - its product
/// version is the build's - and a copy of the pwsh.exe that runs the script stands in for the
/// installer, validly signed by somebody else.
/// </remarks>
internal static class FeedRelease
{
    /// <summary>The installer's stand-in: a file validly signed by somebody else's certificate.</summary>
    private static readonly Lazy<string> SignedBySomebodyElse = new(() => Path.Combine(PwshScript.Home(), "pwsh.exe"));

    /// <summary>
    /// The size an archive's headers declare for its program, where a change has it lie: far past
    /// what the script copies out of an archive, or less than the program it holds. What the .NET
    /// reader does with the second depends on the runtime that runs the script, so the sentence a
    /// test holds is the part both answers share.
    /// </summary>
    private static readonly Dictionary<string, uint> Declared = new(StringComparer.Ordinal)
    {
        ["declares-huge:cli"] = 0xF0000000,
        ["declares-less:cli"] = 1000,
    };

    /// <summary>
    /// A release folder that gets as far as the signatures: the installer as a copy of pwsh.exe,
    /// each archive holding its programs as this assembly plus a licence, and a SHA256SUMS listing
    /// the three as they are. The change names one thing the folder holds otherwise: an archive
    /// that is not one, an archive without its program, programs of no version, programs of
    /// another release, or an archive whose headers declare a size its program does not have.
    /// </summary>
    internal static string Folder(string dir, string change)
    {
        string release = Directory.CreateDirectory(Path.Combine(dir, "release")).FullName;
        File.Copy(SignedBySomebodyElse.Value, Path.Combine(release, Installer()));
        foreach (IGrouping<string, (string Package, string Zip, string Program)> package in Programs().GroupBy(program => program.Package))
        {
            string zip = package.First().Zip;
            string path = Path.Combine(release, zip);
            if (change == "not-an-archive:" + package.Key)
            {
                File.WriteAllText(path, "stand-in for " + zip);
                continue;
            }

            string? source = change == "foreign:" + package.Key ? SignedBySomebodyElse.Value
                : change == "as-text:" + package.Key ? null
                : typeof(FeedRelease).Assembly.Location;
            string first = package.First().Program;
            (string, string?) licence = (first[..first.IndexOf('/', StringComparison.Ordinal)] + "/LICENSE", null);
            (string, string?)[] entries = change == "without:" + package.Key
                ? [licence]
                : [.. package.Select(program => (program.Program, source)), licence];
            ReleaseArchive.Write(path, entries);
            if (Declared.TryGetValue(change, out uint declared) && change.EndsWith(":" + package.Key, StringComparison.Ordinal))
            {
                ReleaseArchive.Declare(path, package.Last().Program, declared);
            }
        }

        IEnumerable<string> names = new[] { Installer() }.Concat(Programs().Select(program => program.Zip).Distinct());
        File.WriteAllText(Path.Combine(release, "SHA256SUMS"), string.Concat(names.Select(name => $"{Sha256(Path.Combine(release, name))}  {name}\n")));
        Change(release, change);
        return release;
    }

    /// <summary>
    /// Every program the release signs inside an archive, as its package in the register, its
    /// archive and its name in that archive - the names sign-release.ps1 signs.
    /// </summary>
    internal static (string Package, string Zip, string Program)[] Programs()
    {
        JsonElement register = Register();
        JsonElement programs = register.GetProperty("programs");
        return register.GetProperty("packages").EnumerateObject().SelectMany(package => package.Value.GetProperty("programs").EnumerateArray().Select(id =>
            (package.Name,
             package.Value.GetProperty("zip").GetString()!,
             package.Value.GetProperty("folder").GetString() + "/" + programs.GetProperty(id.GetString()!).GetProperty("executable").GetString()))).ToArray();
    }

    internal static string Installer() => Register().GetProperty("installer").GetProperty("file").GetString()!;

    /// <summary>The tag of the version this build carries, which the programs of the release folders carry too.</summary>
    internal static string Tag() =>
        "v" + typeof(FeedRelease).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    internal static (int Code, string Said) BuildFeeds(string tag, string release, string outDir) =>
        PwshScript.Run("packaging/build-feeds.ps1", TimeSpan.FromSeconds(120), "-Tag", tag, "-Release", release, "-OutDir", outDir);

    /// <summary>A new empty folder of its own for one case.</summary>
    internal static string Case() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "vpl-feeds-test-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>What a run left in the folder of its case.</summary>
    internal static string[] Left(string dir) => Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).OfType<string>().ToArray();

    /// <summary>The changes made to a release folder once it is built, each one thing a published one never is.</summary>
    private static void Change(string release, string change)
    {
        string sums = Path.Combine(release, "SHA256SUMS");
        int colon = change.IndexOf(':', StringComparison.Ordinal);
        (string kind, string what) = colon < 0 ? (change, "") : (change[..colon], change[(colon + 1)..]);
        switch (kind)
        {
            case "remove": File.Delete(Path.Combine(release, what)); break;
            case "unlist": File.WriteAllLines(sums, File.ReadAllLines(sums).Where(line => !line.EndsWith(what, StringComparison.Ordinal))); break;
            case "overwrite": File.WriteAllText(Path.Combine(release, what), "other bytes"); break;
            case "append": File.AppendAllText(sums, what + "\n"); break;
            case "twice": File.AppendAllText(sums, File.ReadAllLines(sums)[0] + "\n"); break;
            case "remove-folder": Directory.Delete(release, recursive: true); break;
        }
    }

    private static JsonElement Register()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot(), "packaging", "components.json")));
        return document.RootElement.Clone();
    }

    private static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
