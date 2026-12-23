using System.Globalization;
using Vpl.Application.Runs;
using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>What the result card says about a run beside its code and its rules, one row a fact.</summary>
/// <remarks>
/// Every value comes from the report the command line writes, so the two surfaces cannot tell one run two
/// ways. A fact with nothing to say - no application ran, no monitor listened - has no row, because a row of
/// zeroes would read as a finding.
/// </remarks>
public static class RunFacts
{
    /// <summary>The rows, in the order a person asks: the faults, the application, its files, the device.</summary>
    internal static IEnumerable<RunFactRow> Of(RunReport report, string culture)
    {
        DeviceHold hold = report.Hold;
        string faults = UiStrings.Render(
            UiStrings.FactFaultsValue, culture, report.Outcome.FaultsRequested, report.Outcome.FaultsInjected);

        (string Key, string? Value)[] rows =
        [
            (UiStrings.FactFaults, faults),
            (UiStrings.FactFaultEffects, FaultEffects(report.Steps, hold, culture)),
            (UiStrings.FactApplication, Application(report.Launch, culture)),
            (UiStrings.FactApplicationPeriod, ApplicationPeriod(hold.ApplicationPeriod, culture)),
            (UiStrings.FactApplicationFiles, ApplicationFiles(hold.Files.Monitor, report.Launch, culture)),
            (UiStrings.FactMedium, Medium(hold.Files.Medium, culture)),
            (UiStrings.FactDevice, Device(hold, culture)),

            // ADR-64: shown only when the device was mounted in a folder, read back from the partition.
            (UiStrings.FactMountFolder, hold.MountPath),
        ];

        return rows
            .Where(row => row.Value is not null)
            .Select(row => new RunFactRow(UiStrings.Render(row.Key, culture), row.Value!));
    }

    /// <summary>What became of the application, in one value.</summary>
    private static string Application(LaunchStep launch, string culture)
    {
        if (!launch.Requested)
        {
            return UiStrings.Render(UiStrings.FactApplicationNotRequested, culture);
        }

        if (!launch.Performed)
        {
            return UiStrings.Render(UiStrings.FactApplicationNotStarted, culture);
        }

        // Ended by Stop, the code it ended with is the one ending it gave it, not its own - so it
        // is not offered as the application's answer.
        return launch.EndedByInterruption
            ? UiStrings.Render(UiStrings.FactApplicationStopped, culture)
            : UiStrings.Render(UiStrings.FactApplicationExited, culture, launch.ApplicationExitCode ?? 0);
    }

    /// <summary>What each step of the timeline did, one line per step, or null when no device carried any.</summary>
    /// <remarks>
    /// 🔴 EVERY STEP, SO THE LINES ADD UP TO THE COUNT ABOVE THEM. A step that took effect shows the
    /// run's own line for it (FaultStepEffect, the one the command line says), a step that did not
    /// points at the log, which carries its reason with the numbers behind it. Public so that the
    /// gallery shows the value the screen will, from the same code.
    /// </remarks>
    public static string? FaultEffects(IReadOnlyList<FaultStepEvidence> steps, DeviceHold hold, string culture)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(culture);

        if (!hold.Created || steps.Count == 0)
        {
            return null;
        }

        return string.Join(
            Environment.NewLine,
            steps.Select(step => UiStrings.Render(
                UiStrings.FactFaultEffectLine,
                culture,
                step.Step,
                step.FaultName ?? "-",
                FaultStepEffect.Of(step, hold) is { } effect
                    ? ScreenNarrator.Render(effect, culture)
                    : UiStrings.Render(UiStrings.FactFaultEffectNone, culture))));
    }

    /// <summary>What the device did while the application ran, or null when no application ran - ADR-66.</summary>
    /// <remarks>
    /// The numbers go out with what they cannot show: they are the device's, and Windows uses the
    /// device too (OBS-117). Digits are invariant (D24). Public for the reason FaultEffects is.
    /// </remarks>
    public static string? ApplicationPeriod(ApplicationPeriod? period, string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (period is not { } measured)
        {
            return null;
        }

        return measured.DeviceUntouched
            ? UiStrings.Render(UiStrings.FactApplicationPeriodNothing, culture)
            : UiStrings.Render(
                UiStrings.FactApplicationPeriodValue,
                culture,
                measured.Counters.ServedOperations.ToString(CultureInfo.InvariantCulture),
                measured.Counters.RefusedOperations.ToString(CultureInfo.InvariantCulture),
                measured.MediumBytesWritten.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// What the application's own processes did on the device, or null when no monitor ran or no
    /// application started - ADR-62.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ROW BESIDE THE DEVICE'S PERIOD, AND THE ONE THAT LEAVES WINDOWS OUT (OBS-117). A monitor
    /// that saw less says so in the same value, with the reasons as the report spells them, so the
    /// numbers are never read as the whole of it. One that cannot say anything about the application
    /// says "unknown" rather than zeroes. Digits are invariant (D24). Public for the reason
    /// FaultEffects is.
    /// </remarks>
    public static string? ApplicationFiles(MonitorEvidence? monitor, LaunchStep launch, string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (monitor is null || !launch.Performed)
        {
            return null;
        }

        string reasons = string.Join(", ", monitor.CoverageReasons.Select(MonitorWords.Of));

        if (monitor.Coverage == MonitorCoverage.NotStarted
            || monitor.CoverageReasons.Contains(MonitorCoverageReason.RootNotSeen))
        {
            return UiStrings.Render(UiStrings.FactApplicationFilesUnknown, culture, reasons);
        }

        ApplicationOnDevice onDevice = monitor.OnDevice;
        string seen = onDevice.DeviceLeftAlone
            ? UiStrings.Render(UiStrings.FactApplicationFilesNothing, culture)
            : UiStrings.Render(
                UiStrings.FactApplicationFilesValue,
                culture,
                onDevice.BytesWritten.ToString(CultureInfo.InvariantCulture),
                onDevice.FilesWritten.ToString(CultureInfo.InvariantCulture),
                onDevice.BytesRead.ToString(CultureInfo.InvariantCulture),
                onDevice.FailedOperations.ToString(CultureInfo.InvariantCulture));

        return monitor.Coverage == MonitorCoverage.Complete
            ? seen
            : UiStrings.Render(UiStrings.FactApplicationFilesIncomplete, culture, seen, reasons);
    }

    /// <summary>
    /// What became of the files once the device was, in effect, unplugged and plugged in again, or null when
    /// no application ran on it - ADR-75.
    /// </summary>
    /// <remarks>
    /// Said for a device that kept everything as well, because "nothing was lost" is what a person ran a
    /// healthy device to hear. Public for the reason FaultEffects is.
    /// </remarks>
    public static string? Medium(MediumEvidence? medium, string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (medium is null)
        {
            return null;
        }

        string reasons = MediumNarration.ReasonsOf(medium);

        if (medium.Check == MediumCheck.NotMade)
        {
            return UiStrings.Render(UiStrings.FactMediumNotChecked, culture, reasons);
        }

        var lines = new List<string>();

        if (medium.Files.Count > 0)
        {
            lines.Add(UiStrings.Render(
                UiStrings.FactMediumChanged, culture, medium.Files.Count.ToString(CultureInfo.InvariantCulture)));
            lines.AddRange(medium.Files.Take(MediumNarration.FilesNamed)
                .Select(MediumNarration.About)
                .Select(line => ScreenNarrator.Render(line, culture)));
        }

        if (medium.Check == MediumCheck.Incomplete)
        {
            bool pulledOut = MediumNarration.WasPulledOut(medium);

            if (pulledOut && medium.Files.Count == 0)
            {
                lines.Add(UiStrings.Render(UiStrings.FactMediumNoneMissing, culture));
            }

            lines.Add(UiStrings.Render(
                pulledOut ? UiStrings.FactMediumContentNotCompared : UiStrings.FactMediumPartly, culture, reasons));
        }

        return lines.Count == 0 ? UiStrings.Render(UiStrings.FactMediumWhole, culture) : string.Join(Environment.NewLine, lines);
    }

    /// <summary>What became of the device, in one value.</summary>
    /// <remarks>
    /// 🔴 A DEVICE THAT WAS NOT FULLY RELEASED SAYS SO HERE, not only in the log. It is the one
    /// thing a run can leave on the machine, and a result card that named the device and said
    /// nothing else would read as a device that came and went.
    /// </remarks>
    private static string Device(DeviceHold hold, string culture)
    {
        if (!hold.Created)
        {
            return UiStrings.Render(UiStrings.FactDeviceNone, culture);
        }

        if (!hold.Released)
        {
            return UiStrings.Render(UiStrings.FactDeviceNotReleased, culture, hold.DeviceId);
        }

        return hold.DriveLetter is { } letter
            ? UiStrings.Render(UiStrings.FactDeviceValue, culture, hold.DeviceId, letter)
            : UiStrings.Render(UiStrings.FactDeviceNoLetter, culture, hold.DeviceId);
    }
}
