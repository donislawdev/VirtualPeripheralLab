using System.Diagnostics;
using System.Runtime.InteropServices;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>
/// The line a program receives reads back as exactly the arguments the person approved.
/// </summary>
/// <remarks>
/// 🔴 WINDOWS IS THE JUDGE. Every line is read back by CommandLineToArgvW, the documented reader of
/// the format, so these tests cannot agree with a mistake both sides share.
/// </remarks>
public sealed class WindowsCommandLineTests
{
    private const string Program = "C:\\Program Files\\App\\app.exe";

    public static IEnumerable<TheoryDataRow<string[]>> AwkwardArguments =>
    [
        new([]),
        new(["plain"]),
        new(["a b", "c"]),
        new([string.Empty, "after an empty one"]),
        new(["C:\\folder with space\\", "next"]),
        new(["C:\\folder\\", "next"]),
        new(["he said \"no\"", "next"]),
        new(["\"", "\\\"", "\\\\\"", "ends with a quote\""]),
        new(["back\\slashes \\\\ inside\\\\", "next"]),
        new(["tab\there", "line\nbreak", "return\rhere"]),
        new(["--path=C:\\Program Files\\App\\", "%PATH%", "^&|<>", "'single'"]),
        new(["za\u017C\u00F3\u0142\u0107 g\u0119\u015Bl\u0105", "\u65E5\u672C\u8A9E", "\u00A0"]),
    ];

    [Theory]
    [MemberData(nameof(AwkwardArguments))]
    public void EveryArgumentIsReadBackExactlyAsItWasGiven(string[] arguments)
    {
        string line = WindowsCommandLine.For(RequestFor(arguments));

        Assert.Equal([Program, .. arguments], ReadBack(line));
    }

    /// <summary>The check above can fail: quotes alone are not enough, and Windows says so.</summary>
    [Fact]
    public void AFolderEndingInABackslashSwallowsItsNeighbourWhenItIsOnlyQuoted()
    {
        const string careless = "\"app.exe\" \"C:\\folder with space\\\" next";

        Assert.Equal(["app.exe", "C:\\folder with space\" next"], ReadBack(careless));
    }

    [Theory]
    [InlineData(Program, "fine", "cut\0here")]
    [InlineData("C:\\app.exe\0.txt", "fine", "fine")]
    public void AValueWindowsWouldCutShortIsRefused(string program, string first, string second)
    {
        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = program, Arguments = [first, second] });

        Assert.Throws<InvalidOperationException>(() => WindowsCommandLine.For(request));
    }

    [Fact]
    public void AFolderWindowsWouldCutShortIsRefused()
    {
        ProcessStartInfo request = LaunchRequest.For(
            new LaunchProfile { Executable = Program, WorkingDirectory = "C:\\work\0elsewhere" });

        Assert.Throws<InvalidOperationException>(() => WindowsCommandLine.For(request));
    }

    private static ProcessStartInfo RequestFor(string[] arguments) =>
        LaunchRequest.For(new LaunchProfile { Executable = Program, Arguments = arguments });

    private static string[] ReadBack(string line)
    {
        IntPtr items = CommandLineToArgvW(line, out int count);
        Assert.NotEqual(IntPtr.Zero, items);

        try
        {
            return [.. Enumerable.Range(0, count).Select(
                index => Marshal.PtrToStringUni(Marshal.ReadIntPtr(items, index * IntPtr.Size))!)];
        }
        finally
        {
            Assert.Equal(IntPtr.Zero, LocalFree(items));
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string line, out int count);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
