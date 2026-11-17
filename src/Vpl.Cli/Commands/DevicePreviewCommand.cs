using Vpl.Adapters.Storage.Reports;
using Vpl.Application.Narration;
using Vpl.Cli.Terminal;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;

namespace Vpl.Cli.Commands;

/// <summary>`vpl device preview`: shows what a device described by a scenario WILL be, creating nothing.</summary>
/// <remarks>
/// The preview exists so that what a device WILL be is known before it exists:
/// what the scenario states and what it leaves unsaid, what creating would refuse
/// over, and what the plan derives on its own - the partition layout from ADR-25 and
/// the write cache bit from the timeline. Learning any of that from a run's exit code
/// is learning it too late.
///
/// ⚠️ This used to say the preview exists because removability decides whether the
/// system keeps write caching on. Measured and refuted 2026-09-23, OBS-66: what
/// decides how unflushed-write-cache behaves is the bit the device advertises, shown
/// as advertisesWriteCache, and the removal policy changed nothing at the device.
/// </remarks>
internal static class DevicePreviewCommand
{
    public static int Run(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var narrator = new ConsoleNarrator();
        string path = options.Arguments[0];

        // The same one path every command takes, including the shape guard - a preview
        // that skipped it would read a scenario the run would refuse.
        ScenarioReadOutcome scenario = ScenarioFileReading.ReadScenario(path, narrator);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceSectionMissing));
            return (int)ExitCode.Config;
        }

        if (!read.IsAccepted)
        {
            RefusalNarration.DeviceRefusal(narrator, read);
            return (int)read.RefusalExitCode;
        }

        DeviceProperties device = read.Properties!;
        DevicePlanWriter.WriteDevicePreview(Console.Out, device);

        // The unspecified ones are listed in the plan above. Naming here, on the
        // diagnostic channel, the ones that CREATING would refuse over is the whole
        // point of a preview: the difference between reading a scenario and acting on
        // it should be discovered before the run, not from its exit code.
        if (device.MissingForCreation.Count > 0)
        {
            narrator.Say(NarratorLine.Of(
                DeviceRefusalKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
        }

        // 🔴 NO SENTENCE ABOUT REMOVABILITY AND WRITE CACHING, and its absence is
        // deliberate. One stood here until 2026-10-13 and said the system keeps write
        // caching off for a removable device. Measured on the device it was false in both
        // halves - OBS-66 - and a test now reddens if any sentence about write caching
        // comes back on this channel.
        if (device.ReportsFalseCapacity)
        {
            narrator.Say(NarratorLine.Of(Messages.DeviceReportsFalseCapacity));
        }

        return (int)ExitCode.Ok;
    }
}
