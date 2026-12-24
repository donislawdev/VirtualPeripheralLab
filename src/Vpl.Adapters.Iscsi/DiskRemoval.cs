using System.Diagnostics;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>Makes Windows notice that this run's device has gone, and waits until its disk is gone too.</summary>
/// <remarks>
/// Shared by the two things that take a device away: a release Windows kept refusing (ADR-68) and
/// abrupt-disconnect (ADR-76). The device has to be gone already, or Windows finds it again and keeps it.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class DiskRemoval
{
    /// <summary>How long Windows gets to take away a disk that has disappeared.</summary>
    /// <remarks>Measured 2026-12-22 and 2026-12-23: 0.06 to 2.1 s, the longest while a program kept using it.</remarks>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan PollStep = TimeSpan.FromMilliseconds(100);

    /// <summary>Asks Windows to look at its disks again and waits for this one to leave the list.</summary>
    /// <param name="serial">This run's serial, which is how its disk is told from every other one.</param>
    /// <param name="driveNumber">Where the disk was last seen, as a hint for finding it.</param>
    /// <returns>Whether the disk is gone. False also when Windows could not be asked.</returns>
    public static bool Confirm(string serial, int driveNumber)
    {
        if (!StorageRescan.Ask())
        {
            return false;
        }

        Stopwatch elapsed = Stopwatch.StartNew();
        while (PhysicalDrive.FindBySerial(serial, driveNumber) >= 0)
        {
            if (elapsed.Elapsed >= Timeout)
            {
                return false;
            }

            Thread.Sleep(PollStep);
        }

        return true;
    }
}
