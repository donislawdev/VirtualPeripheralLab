using System.Runtime.InteropServices;
using Xunit;

namespace Vpl.Tests;

/// <summary>A command line split into arguments by Windows itself, the way programs split their own.</summary>
/// <remarks>Linked into every test project that judges a line we wrote, so one of them cannot ask an easier judge.</remarks>
internal static class WindowsArguments
{
    /// <summary>The program and its arguments, as CommandLineToArgvW reads them out of the line.</summary>
    public static string[] Of(string line)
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
