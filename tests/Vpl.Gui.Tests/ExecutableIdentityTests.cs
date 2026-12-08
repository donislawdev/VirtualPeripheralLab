using System.Diagnostics;
// A WPF project leaves System.IO out of its implicit usings, because its Path would clash
// with the shape of the same name.
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>What Windows shows about vpl-gui.exe: the product, its holder, a version and the icon.</summary>
/// <remarks>
/// Read from the executable the build produced rather than from the project file. A property
/// in a project file can be ignored by the build and still look exactly like one that works,
/// and what a person sees in the file's properties, in Task Manager and in Explorer comes from
/// the file. The command line's executable has the same test in Vpl.Cli.Tests.
///
/// THE CANARY IS A REAL FILE: the runtime's own core library, which carries somebody else's name
/// and no icon. Every check below but the version's is seen failing on it (that library has a
/// version of its own), so a check that could not fail - a wrong property name, an icon count
/// that is always one - does not pass here unnoticed.
/// </remarks>
public sealed class ExecutableIdentityTests
{
    private const string Product = "Virtual Peripheral Lab";
    private const string Description = "Virtual Peripheral Lab";

    [Fact]
    public void TheExecutableNamesTheProductItsHolderAndAVersionAndCarriesTheIcon()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows builds a vpl-gui.exe with resources.");

        string executable = Path.Combine(AppContext.BaseDirectory, "vpl-gui.exe");

        Assert.Empty(ProblemsWith(executable));
    }

    [Fact]
    public void EveryCheckFailsOnAFileThatIsNotThisProducts()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows builds a vpl-gui.exe with resources.");

        List<string> problems = ProblemsWith(typeof(object).Assembly.Location);

        Assert.Contains(problems, problem => problem.StartsWith("description", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith("product", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith("company", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith("copyright", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith("icon", StringComparison.Ordinal));
    }

    private static List<string> ProblemsWith(string path)
    {
        Assert.True(File.Exists(path), $"No file at {path}.");

        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        var problems = new List<string>();

        if (info.FileDescription != Description)
        {
            problems.Add($"description is '{info.FileDescription}'");
        }

        if (info.ProductName != Product)
        {
            problems.Add($"product is '{info.ProductName}'");
        }

        if (info.CompanyName != "DonislawDev")
        {
            problems.Add($"company is '{info.CompanyName}'");
        }

        if (info.LegalCopyright?.StartsWith("Copyright (C) 2026 DonislawDev.", StringComparison.Ordinal) != true)
        {
            problems.Add($"copyright is '{info.LegalCopyright}'");
        }

        // The SDK's own number when nothing sets a version, which would claim a first release.
        if (string.IsNullOrEmpty(info.FileVersion) || info.FileVersion == "1.0.0.0")
        {
            problems.Add($"version is '{info.FileVersion}'");
        }

        // Called with index -1 and no buffers, it counts the icons in the file and loads none.
        if (ExtractIconEx(path, -1, IntPtr.Zero, IntPtr.Zero, 0) == 0)
        {
            problems.Add("icon: the file carries none");
        }

        return problems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")]
    private static extern uint ExtractIconEx(string file, int index, IntPtr large, IntPtr small, uint icons);
}
