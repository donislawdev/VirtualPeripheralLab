using System.Runtime.Versioning;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Observation;
using Vpl.Adapters.Storage;
using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Cli.Terminal;
using Vpl.Core.Devices;
using Vpl.Core.Scenarios;
using Vpl.Core.Sessions;

namespace Vpl.Cli.Commands;

/// <summary>`vpl device hold`: creates a device and changes it as somebody types - ADR-78.</summary>
/// <remarks>
/// 🔴 THIS COMMAND MAKES A DEVICE WITHOUT BEING GIVEN A FILE, the only one that does. Tests that run the program
/// refuse to run it that way (CommandRunner.CouldReachTheMachine).
/// </remarks>
internal static class DeviceHoldCommand
{
    [SupportedOSPlatform("windows")]
    public static int Run(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var narrator = new ConsoleNarrator();
        DeviceProperties device = SessionDevice.Usual;

        if (options.Arguments is [{ } path])
        {
            DeviceReadOutcome read = ScenarioFileReading.ReadDeviceFromScenario(path, narrator);

            if (read is not { Properties: { } described, Document: { } document })
            {
                return (int)read.ExitCode;
            }

            device = described;

            if (Timeline.Read(document).Count > 0)
            {
                narrator.Say(NarratorLine.Of(Messages.TimelineLeftToThePerson));
            }
        }

        using var inbox = new SessionInbox();
        SessionInput.Start(device, inbox);

        var session = new ManualSession(
            narrator,
            Program.Interruption,
            DeviceExecutors.Create,
            new SessionInstruments(
                new MachineRunLock(), TimeProvider.System, new SessionFile(mayReplace: false), new EtwIoMonitor { NameOf = ProcessNames.Of }));

        return (int)session.Run(device, inbox);
    }
}
