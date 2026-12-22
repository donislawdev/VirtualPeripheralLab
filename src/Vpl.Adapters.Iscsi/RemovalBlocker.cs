using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The name of the program that kept Windows from removing this tool's device, when Windows named one.
/// </summary>
/// <remarks>
/// Windows writes event 225 of Kernel-PnP into its system log when a program stops a removal, with
/// the program's path and the device. It does so when the DISK is held. For a held volume or file it
/// writes nothing about the program - measured 2026-12-22 - so no name is an ordinary answer.
///
/// 🔴 ONLY THE FILE NAME LEAVES THIS TYPE. The event also carries the full path and the program's
/// command line, which can hold an account name or a password, and none of that is needed to know
/// which window to close.
/// </remarks>
internal static class RemovalBlocker
{
    /// <summary>What the device id of every device this tool makes contains.</summary>
    /// <remarks>Windows builds the id from the vendor and product strings, which are constants (ADR-44).</remarks>
    private const string OurDevice = "Ven_VPL&Prod_VirtualDevice";

    /// <summary>Where the event keeps the program's path and the device, counted from zero.</summary>
    private const int ProgramPath = 2;
    private const int DeviceInstance = 4;

    /// <summary>How far back to look. It covers the longest logout there is, and nothing from an earlier run.</summary>
    /// <remarks>
    /// 🔴 THE LIMIT IS ALSO WHAT MAKES THE QUESTION CHEAP. Measured 2026-12-22 on a log of 4914 events:
    /// 0.15 s with it and 4.7 s without.
    /// </remarks>
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(1);

    /// <summary>A name is a courtesy, so a log that does not answer is not waited for.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>Asks the system log. Null when it names nobody or could not be read.</summary>
    [SupportedOSPlatform("windows")]
    public static string? Ask()
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\cimv2");
            scope.Connect();

            string since = ManagementDateTimeConverter.ToDmtfDateTime(DateTime.Now - Recent);
            using var searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery(
                    "SELECT RecordNumber, InsertionStrings FROM Win32_NTLogEvent WHERE Logfile = 'System' "
                    + $"AND SourceName = 'Microsoft-Windows-Kernel-PnP' AND EventCode = 225 AND TimeGenerated > '{since}'"));
            searcher.Options.Timeout = Patience;

            using ManagementObjectCollection found = searcher.Get();
            var entries = new List<(uint Number, string[] Values)>();

            foreach (ManagementBaseObject entry in found)
            {
                using (entry)
                {
                    entries.Add((
                        Convert.ToUInt32(entry["RecordNumber"], CultureInfo.InvariantCulture),
                        entry["InsertionStrings"] as string[] ?? []));
                }
            }

            return NamedIn(entries);
        }
        catch (Exception refused) when (refused is ManagementException or UnauthorizedAccessException or COMException)
        {
            // Nobody is named, and the release says the same thing without a name.
            return null;
        }
    }

    /// <summary>The program named by the newest event about our device, or null.</summary>
    internal static string? NamedIn(IEnumerable<(uint Number, string[] Values)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .OrderByDescending(entry => entry.Number)
            .Select(entry => NamedBy(entry.Values))
            .FirstOrDefault(program => program is not null);
    }

    private static string? NamedBy(string[] values)
    {
        if (values.Length <= DeviceInstance
            || !values[DeviceInstance].Contains(OurDevice, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string path = values[ProgramPath];
        string file = path[(path.LastIndexOf('\\') + 1)..].Trim();
        return file.Length > 0 ? file : null;
    }
}
