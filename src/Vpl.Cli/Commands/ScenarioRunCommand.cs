using System.Runtime.Versioning;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Storage.Reports;
using Vpl.Application.Runs;
using Vpl.Cli.Terminal;

namespace Vpl.Cli.Commands;

/// <summary>`vpl run`: runs a scenario and reports what the run proved.</summary>
/// <remarks>
/// A surface and nothing else since A4a: it reads the file, composes the use case with real
/// adapters and the terminal's narrator and prompt, and writes the report the run hands back
/// to the data channel. The run itself is ScenarioRun in the application layer.
///
/// ⚠️ WINDOWS ONLY SINCE 2026-09-01, and the annotation is honest rather than defensive: this
/// command can create a device, and the executor that does it talks to the Windows storage
/// stack. The path that reads a scenario and creates nothing would run anywhere, but a method
/// cannot be half annotated and pretending otherwise would move the complaint to whoever ran
/// it on the wrong system.
/// </remarks>
internal static class ScenarioRunCommand
{
    [SupportedOSPlatform("windows")]
    public static int Run(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var narrator = new ConsoleNarrator();

        ScenarioReadOutcome scenario = ScenarioFileReading.ReadScenario(options.Arguments[0], narrator);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        // 🔴 THE PROFILE IS READ ONLY BECAUSE THE USER NAMED IT, never found (ADR-31). Consent
        // given in advance comes from the command the person typed, never from a file.
        RequestedLaunch? launch = options.LaunchProfilePath is { } profilePath
            ? new RequestedLaunch(new FileLaunchProfileSource(profilePath), options.LaunchAllowed)
            : null;

        // The launcher writes the application's own output to the DIAGNOSTIC channel. Letting
        // it inherit ours would put a child process's words in the middle of the machine
        // report, and the report is what somebody's pipeline parses.
        var run = new ScenarioRun(
            narrator,
            Program.Interruption,
            DeviceExecutors.Create,
            new ProcessLauncher(Console.Error),
            new ConsoleConsentPrompt());

        RunResult result = run.Execute(document, scenario.Meta, launch);

        if (result.Report is { } report)
        {
            RunReportWriter.WriteMachineReport(Console.Out, report);
        }

        return (int)result.Code;
    }
}
