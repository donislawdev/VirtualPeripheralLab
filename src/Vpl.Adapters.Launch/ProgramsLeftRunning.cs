using System.ComponentModel;
using System.Diagnostics;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Launch;

/// <summary>Finds what the application left running after it ended by itself.</summary>
/// <remarks>
/// ADR-72. The run releases the device either way and says which programs lose it. Anything that
/// ends within the settling time is not a program left running: a console window of an application
/// that has just ended closes a moment after it, and so does a helper finishing its work.
/// </remarks>
internal static class ProgramsLeftRunning
{
    /// <summary>How often the job is asked again.</summary>
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(20);

    /// <summary>
    /// Windows' own console, there for as long as a console program is. Nobody started it, and the
    /// program it belongs to is on the list itself.
    /// </summary>
    private const string WindowsConsole = "conhost";

    /// <summary>Looks until nothing is left or the settling time has passed since the application ended.</summary>
    public static IReadOnlyList<ProgramLeftRunning> Find(
        ApplicationTreeJob tree, RunInstant applicationEndedAt, TimeSpan settlingTime)
    {
        while (true)
        {
            IReadOnlyList<ProgramLeftRunning> left = Named(tree.Members() ?? []);
            if (left.Count == 0 || Stopwatch.GetElapsedTime(applicationEndedAt.Ticks) >= settlingTime)
            {
                return left;
            }

            Thread.Sleep(BetweenLooks);
        }
    }

    private static List<ProgramLeftRunning> Named(IReadOnlyList<int> processIds)
    {
        var named = new List<ProgramLeftRunning>();
        foreach (int id in processIds)
        {
            if (NameOf(id) is { } name && !name.Equals(WindowsConsole, StringComparison.OrdinalIgnoreCase))
            {
                named.Add(new ProgramLeftRunning(name, id));
            }
        }

        return named;
    }

    /// <summary>The program's name, empty when Windows will not tell it, null when it has ended meanwhile.</summary>
    private static string? NameOf(int processId)
    {
        try
        {
            using Process running = Process.GetProcessById(processId);
            return running.ProcessName;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
        {
            // It ended between the list and this question, so there is nothing left to name.
            return null;
        }
        catch (Win32Exception)
        {
            // Still there, and the run says so by its number alone.
            return string.Empty;
        }
    }
}
