using System.Diagnostics;
using System.Runtime.Versioning;

namespace Vpl.Adapters.Iscsi;

/// <summary>Waits until Windows shows this run's disk, and then its volume.</summary>
/// <remarks>
/// 🔴 A MONOTONIC CLOCK, NEVER THE WALL CLOCK. Time of day jumps - a machine
/// syncing at boot is the ordinary case and QA machines reboot often - and a
/// jump backwards stretches a wait far past its limit while a jump forwards
/// ends it early. Neither failure looks like a clock problem: one reads as a
/// hang, the other as a device that never appeared.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class AttachWait
{
    /// <summary>How long to wait for Windows to surface a freshly attached device.</summary>
    /// <remarks>
    /// A named limit rather than an unbounded wait. Exceeding it ends as an explicit
    /// "I do not know" - never as a silent skip, and never as a success.
    /// </remarks>
    private static readonly TimeSpan AttachTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long to wait between two looks for the attached drive and for its volume.</summary>
    /// <remarks>
    /// Each look is a handful of handle opens or one volume enumeration - no WMI - so a short step
    /// costs little and the device is used as soon as Windows has it. At 500 ms a run waited about
    /// 0.6 s here for a disk that had appeared long before the next look (measured 2026-12-15,
    /// ETW trace of a run, tools/sondy/czas-tworzenia).
    /// </remarks>
    private static readonly TimeSpan AttachPollStep = TimeSpan.FromMilliseconds(100);

    /// <summary>How long to wait for a device that was there before, and for its volume.</summary>
    /// <remarks>
    /// Measured 2026-12-23: 0.06 to 0.25 s for both together. Shorter than for a new device, because this
    /// is spent between the end of the application and the release.
    /// </remarks>
    public static readonly TimeSpan ReturnTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The number of the disk carrying this serial once it appears, or -1.</summary>
    /// <param name="serial">This run's serial.</param>
    /// <param name="patience">How long to wait, or null for as long as a new device may take.</param>
    public static int ForOurDrive(string serial, TimeSpan? patience = null)
    {
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < (patience ?? AttachTimeout))
        {
            int number = PhysicalDrive.FindBySerial(serial);
            if (number >= 0)
            {
                return number;
            }

            Thread.Sleep(AttachPollStep);
        }

        return -1;
    }

    /// <summary>The volume path of this run's device once it appears, or null.</summary>
    /// <remarks>
    /// One wait for the two steps that need the volume: formatting it, and settling the
    /// letter of a device left unformatted (W18). Null when the attach limit ran out or
    /// volumes cannot be listed at all.
    /// </remarks>
    /// <param name="drive">This run's disk.</param>
    /// <param name="patience">How long to wait, or null for as long as a new device may take.</param>
    public static string? ForOurVolume(OurDrive drive, TimeSpan? patience = null)
    {
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < (patience ?? AttachTimeout))
        {
            if (WindowsVolume.FindPath(drive, out bool cannotList) is { } volume)
            {
                return volume;
            }

            // Waiting makes sense while volumes can be listed at all. Once they cannot,
            // the remaining seconds are pure delay in front of the same answer.
            if (cannotList)
            {
                return null;
            }

            Thread.Sleep(AttachPollStep);
        }

        return null;
    }

    /// <summary>Waits until our partition carries a drive letter, and hands it over.</summary>
    public static char? ForALetter(OurDrive drive, TimeSpan patience)
    {
        Stopwatch elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < patience)
        {
            if (WindowsStorage.ReadDriveLetter(drive) is { } letter)
            {
                return letter;
            }

            Thread.Sleep(AttachPollStep);
        }

        return null;
    }
}
