using System.ComponentModel;
using System.Diagnostics;

namespace Vpl.Adapters.Launch;

/// <summary>What a running program is called.</summary>
/// <remarks>Here and not beside whoever asks, because only this part of the product may touch processes - threat model 6.</remarks>
public static class ProcessNames
{
    /// <summary>The program's name, empty when Windows will not tell it, null when it has ended meanwhile.</summary>
    /// <param name="processId">Its number.</param>
    public static string? Of(int processId)
    {
        try
        {
            using Process running = Process.GetProcessById(processId);
            return running.ProcessName;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
        {
            // It ended before this question, so there is nothing left to name.
            return null;
        }
        catch (Win32Exception)
        {
            // Still there, and whoever asked says so without a name.
            return string.Empty;
        }
    }
}
