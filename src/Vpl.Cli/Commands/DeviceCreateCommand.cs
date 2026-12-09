using System.Runtime.Versioning;
using Vpl.Adapters.Observation;
using Vpl.Adapters.Storage.Reports;
using Vpl.Application.Devices;
using Vpl.Cli.Terminal;

namespace Vpl.Cli.Commands;

/// <summary>`vpl device create`: creates the device a scenario describes, proves it, releases it.</summary>
/// <remarks>
/// A surface and nothing else since A4a: the use case is DeviceProofRun in the application
/// layer. The report goes to the data channel at the moment the use case hands it over, before
/// the sentences that follow it - the order a person at a terminal has always seen.
/// </remarks>
internal static class DeviceCreateCommand
{
    [SupportedOSPlatform("windows")]
    public static int Run(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var narrator = new ConsoleNarrator();

        DeviceReadOutcome read = ScenarioFileReading.ReadDeviceFromScenario(options.Arguments[0], narrator);
        if (read.Properties is null)
        {
            return (int)read.ExitCode;
        }

        var proof = new DeviceProofRun(narrator, Program.Interruption, DeviceExecutors.Create, new MachineRunLock());

        return (int)proof.Execute(
            read.Properties,
            read.Document,
            read.Meta,
            report => CreationReportWriter.WriteCreateReport(Console.Out, report));
    }
}
