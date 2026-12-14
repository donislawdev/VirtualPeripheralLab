using System.Runtime.Versioning;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Observation;
using Vpl.Adapters.Storage;
using Vpl.Adapters.Storage.Reports;
using Vpl.Application.Runs;
using Vpl.Cli.Terminal;
using Vpl.Core;
using Vpl.Core.Runs;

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

        string scenarioPath = options.Arguments[0];

        // 🔴 BEFORE ANYTHING IS READ OR CREATED. A JUnit path naming the scenario or the profile
        // would replace a file of the person's with a report at the end of the run - rule 31.
        if (options.JUnitPath is { } asked && !IsDataChannel(asked)
            && (SameFile(asked, scenarioPath) || (options.LaunchProfilePath is { } profile && SameFile(asked, profile))))
        {
            Console.Error.WriteLine(Messages.Render(Messages.JUnitPathIsAnInput, VerbatimDisplay.Of(asked).Source));
            return (int)ExitCode.Usage;
        }

        var narrator = new ConsoleNarrator();
        (ExitCode code, RunReport? report) = Execute(options, scenarioPath, narrator);
        bool dataChannelTaken = false;

        if (options.JUnitPath is { } junit && IsDataChannel(junit))
        {
            // The data channel carries one document, so the JUnit one takes the JSON one's place.
            WriteJUnit(Console.Out, scenarioPath, code, report);
            dataChannelTaken = true;
        }
        else if (options.JUnitPath is { } file)
        {
            ExitCode written = code;
            RunReport? described = report;

            try
            {
                AtomicFile.WriteText(file, writer => WriteJUnit(writer, scenarioPath, written, described));
                Console.Error.WriteLine(Messages.Render(Messages.JUnitWritten, VerbatimDisplay.Of(Path.GetFullPath(file)).Source));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.JUnitNotWritten, VerbatimDisplay.Of(file).Source, refused.Message));

                // The JSON report below carries the code the process ends with, so it says IO too.
                code = ExitCodePrecedence.WithReportNotWritten(code);
                report = report is null ? null : report with { Code = code };
            }
        }

        if (report is not null && !dataChannelTaken)
        {
            RunReportWriter.WriteMachineReport(Console.Out, report);
        }

        return (int)code;
    }

    /// <summary>Reads the scenario and runs it, giving back the code and, when the run started, its report.</summary>
    [SupportedOSPlatform("windows")]
    private static (ExitCode Code, RunReport? Report) Execute(CommandOptions options, string scenarioPath, ConsoleNarrator narrator)
    {
        ScenarioReadOutcome scenario = ScenarioFileReading.ReadScenario(scenarioPath, narrator);
        if (scenario.Document is not { } document)
        {
            return (scenario.ExitCode, null);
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
            new ConsoleConsentPrompt(),
            new PerformanceCounterClock(),
            new MachineRunLock(),
            new EtwIoMonitor());

        RunResult result = run.Execute(document, scenario.Meta, launch);

        return (result.Code, result.Report);
    }

    private static void WriteJUnit(TextWriter output, string scenarioPath, ExitCode code, RunReport? report)
    {
        if (report is null)
        {
            JUnitReportWriter.WriteRefused(output, scenarioPath, code);
        }
        else
        {
            JUnitReportWriter.Write(output, scenarioPath, report);
        }
    }

    private static bool IsDataChannel(string path) =>
        string.Equals(path, CommandOptions.DataChannel, StringComparison.Ordinal);

    /// <summary>Whether two paths name the same file, as far as their text can tell.</summary>
    /// <remarks>
    /// ⚠️ TEXT, NOT IDENTITY. Full paths compared without regard to case, which is how Windows names
    /// files. A hard link, a junction or a short 8.3 name reaching the same file under another
    /// spelling passes here - closing that would mean opening both files, and the scenario may not
    /// exist yet at all.
    /// </remarks>
    private static bool SameFile(string first, string second)
    {
        try
        {
            return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception unreadable) when (unreadable is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path the system cannot even resolve is not the scenario. Writing to it fails later,
            // with the system's own sentence about why.
            return false;
        }
    }
}
