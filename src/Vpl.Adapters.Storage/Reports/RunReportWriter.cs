using System.Globalization;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;
using static Vpl.Adapters.Storage.Reports.ReportJson;

namespace Vpl.Adapters.Storage.Reports;

/// <summary>Writes the machine report of one scenario run.</summary>
/// <remarks>
/// Here since A4a, from the command line, and nothing in the output moved - architecture 1d.
/// The writer takes a TextWriter so that the command line can hand it the data channel and a
/// screen can hand it a file, and both get the same document.
/// </remarks>
public static class RunReportWriter
{
    public static void WriteMachineReport(TextWriter output, RunReport report)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(report);

        ExitCode code = report.Code;
        RunOutcome outcome = report.Outcome;
        LaunchStep launch = report.Launch;
        DeviceHold hold = report.Hold;

        // What the scenario said about itself. Only the seed reaches the report - the
        // name and the description stay in the file the reader already has, while the
        // seed is the one input a run cannot be repeated without.
        ScenarioMeta? meta = report.Meta;

        // Hand written rather than serialized. The report format is a public contract
        // with its own schema version, and it does not exist yet - inventing one here
        // as a side effect of the skeleton would freeze a shape nobody designed.
        output.WriteLine("{");
        output.WriteLine($"  \"exitCode\": {(int)code},");
        output.WriteLine($"  \"faultsRequested\": {outcome.FaultsRequested},");
        output.WriteLine($"  \"faultsInjected\": {outcome.FaultsInjected},");
        output.WriteLine($"  \"rulesPassed\": {outcome.RulesPassed},");
        // Every rule that broke, and then the subset somebody raised. A pipeline
        // reading only the second one sees a green run with warnings in it, which is
        // what D5 intends - but the first number has to be there to be seen at all.
        output.WriteLine($"  \"rulesFailed\": {outcome.RulesFailed},");
        output.WriteLine($"  \"assertionsFailed\": {outcome.AssertionsFailed},");
        output.WriteLine($"  \"rulesBlocked\": {outcome.RulesBlocked},");

        // The fourth counter, so the four together account for every rule in the
        // catalogue. Without it a reader adding them up finds a gap with no name,
        // which is worse than a number they can act on - OBS-10.
        output.WriteLine($"  \"rulesNotApplicable\": {outcome.RulesNotApplicable},");

        // 🔴 ASKED FOR AND PERFORMED ARE TWO FIELDS BECAUSE THEY ARE TWO CLAIMS, exactly
        // as with a fault. A run that never asked to start anything and a run whose
        // launch was refused are the same picture through one boolean, and they call for
        // opposite responses from whoever reads the report.
        output.WriteLine($"  \"launchRequested\": {Lower(launch.Requested)},");
        output.WriteLine($"  \"launchPerformed\": {Lower(launch.Performed)},");

        // 🔴 THE APPLICATION'S CODE, NOT OURS, and null when nothing ran. Zero here for
        // a launch that never happened would read as an application that finished
        // cleanly, which is the one wrong answer a pipeline acts on without hesitating.
        output.WriteLine($"  \"applicationExitCode\": {Number(launch.ApplicationExitCode)},");

        output.WriteLine($"  \"deviceHeld\": {Lower(hold.Created)},");
        output.WriteLine($"  \"deviceId\": {Quoted(hold.Created ? hold.DeviceId : null)},");

        // 🔴 WHERE EVERY ...AtSeconds FIELD COUNTS FROM - ADR-67 point 3. The moment this run began
        // creating its device, in UTC and only for a person to read: the seconds themselves come from
        // the performance counter, which no time zone or clock adjustment moves. Null when no device
        // was held, and then every field counted from it is null too.
        RunClockAnchor? clock = report.Clock;
        output.WriteLine($"  \"runStartedAtUtc\": {Quoted(clock?.StartedAtUtcText)},");

        // Read from the partition rather than from the scenario. A scenario asking for
        // "auto" has no letter to repeat, and one naming a letter can have been refused.
        output.WriteLine($"  \"driveLetter\": {Quoted(hold.DriveLetter?.ToString())},");

        // ADR-64: the folder the device also appeared in, read back from the partition the same
        // way as the letter, so a mount that failed is null here rather than the folder asked for.
        output.WriteLine($"  \"mountPath\": {Quoted(hold.MountPath)},");

        // 🔴 FOUR SEPARATE CLAIMS AND NOT ONE, exactly as on the create path: asked for
        // is not armed, armed is not proven, and neither of them says whether the
        // application ever went near the device.
        output.WriteLine($"  \"faultRequested\": {Quoted(hold.FaultName)},");
        output.WriteLine($"  \"faultArmed\": {Lower(hold.FaultArmed)},");
        output.WriteLine($"  \"faultTookEffect\": {Lower(hold.FaultTookEffect)},");
        output.WriteLine($"  \"faultRefusedOperations\": {hold.RefusedOperations},");
        output.WriteLine($"  \"faultAlteredBytes\": {hold.AlteredBytes},");

        // 🔴 THE EVIDENCE FOR latency, WHICH MOVES NEITHER COUNTER ABOVE EITHER. It
        // serves every operation correctly and late, so refusals and altered bytes both
        // stay at zero however slow the medium was. Counted rather than timed on purpose:
        // an elapsed figure here would differ between two machines running the same
        // scenario, and D24 promises they do not.
        output.WriteLine($"  \"faultDelayedOperations\": {hold.DelayedOperations},");

        // 🔴 THE EVIDENCE A FREQUENCY MODIFIER LEAVES, AND IT IS A PAIR BECAUSE NEITHER
        // HALF CAN BE READ ALONE. "Twelve refused" says a fault fired. "Twelve of the
        // sixty one writes it judged" says it fired as often as the scenario asked, which
        // is the entire claim `oneIn` makes. A run whose strikes are far off a fifth of
        // its candidates did something other than what its file says.
        //
        // ⚠️ BOTH ARE ZERO WHEN NO STEP CARRIED A MODIFIER, and that is an answer rather
        // than a gap: nothing judged anything. They are named after the modifier for
        // exactly that reason - a field called "candidate operations" sitting at zero
        // beside twelve refusals would read as a contradiction instead of an absence.
        output.WriteLine($"  \"faultFrequencyCandidates\": {hold.FrequencyCandidates},");
        output.WriteLine($"  \"faultFrequencyStrikes\": {hold.FrequencyStrikes},");

        // 🔴 THE EVIDENCE FOR unflushed-write-cache, WHICH MOVES NO COUNTER ABOVE. Three
        // fields rather than one, because each zero means something different: no
        // unflushed bytes beside flushed ones is an application that flushed everything,
        // no flush requests beside unflushed bytes is an application that never asked -
        // and measured 2026-09-22, during a run only the application asks. Read one line
        // before the release, which drops the cache. The port's definition is what makes
        // that the right line.
        output.WriteLine($"  \"faultUnflushedBytes\": {hold.UnflushedBytes},");
        output.WriteLine($"  \"faultFlushedBytes\": {hold.FlushedBytes},");
        output.WriteLine($"  \"faultFlushRequests\": {hold.FlushRequests},");

        // 🔴 THREE FIELDS A SCHEDULED TIMELINE NEEDS, AND NONE OF THEM WORKS ALONE. The
        // byte count says how far the application got. The pair of switch counts says how
        // much of the scenario that was enough for. A run reporting one switch fired out of
        // three did a third of the experiment, which is a finding - and without these
        // numbers it is indistinguishable from a run that did all of it.
        output.WriteLine($"  \"deviceBytesWritten\": {hold.MediumBytesWritten},");
        output.WriteLine($"  \"faultScheduledSwitches\": {hold.ScheduledSwitches},");
        output.WriteLine($"  \"faultFiredSwitches\": {hold.FiredSwitches},");

        // 🔴 WHERE EACH SWITCH LANDED, WHICH THE PAIR ABOVE CANNOT SAY - ADR-51. The
        // counts say how much of the scenario ran. This says how far the writing had got
        // when each step took hold, and the gap to the threshold in the file is the
        // reader's only measure of it. For write-protect under a trigger that gap also
        // carries the cost of a system call made off the serving path.
        output.WriteLine($"  \"faultFiredAtBytes\": {FiredAt(hold.FiredAtBytes)},");

        WriteFaultSteps(output, report.Steps, clock);

        // 🔴 THE ONE INPUT A RUN CANNOT BE REPEATED WITHOUT - ADR-52. The format makes a
        // seed mandatory even in a scenario with nothing random in it, and a report that
        // did not say which one produced it would describe a run nobody can reproduce
        // from the report alone. Null only where no scenario was read at all.
        output.WriteLine($"  \"scenarioSeed\": {meta?.Seed.ToString(null as IFormatProvider) ?? "null"},");

        // 🔴 THE EVIDENCE FOR THE FAULT THAT MOVES NEITHER COUNTER ABOVE. write-protect
        // is turned away by Windows before a command is sent, so a report without this
        // line would show faultTookEffect true with three zeroes under it and nothing to
        // read it against. False here beside a fault named write-protect says the arming
        // did not take, which is a different finding from an application that never
        // wrote - and read BACK from the system rather than remembered from the request.
        output.WriteLine(
            $"  \"mediumReportedProtected\": {Lower(hold.FaultState.MediumReadOnly)},");

        // 🔴 THE EVIDENCE FOR no-space, THE SECOND FAULT THAT MOVES NO COUNTER - ADR-65 point 7.
        // A full volume turns writes away in the file system. Null unless no-space was armed:
        // zero is a reading - nothing left free - and must never stand in for "not asked".
        output.WriteLine(
            $"  \"faultFreeBytes\": {hold.FaultState.FreeBytes?.ToString(CultureInfo.InvariantCulture) ?? "null"},");

        // The evidence for abrupt-disconnect, the third fault that moves no counter - ADR-76. Read back
        // from the system's list of disks. False beside a step of that fault says the disk stayed.
        output.WriteLine($"  \"deviceReportedGone\": {Lower(hold.FaultState.DiskGone)},");

        // 🔴 THE NUMBER THAT SEPARATES TWO FINDINGS NOTHING ELSE CAN. Zero refusals on a
        // device the application never opened is not the same as zero refusals on a
        // device it wrote to all run, and the repairs point in opposite directions.
        output.WriteLine($"  \"deviceServedOperations\": {hold.ServedOperations},");

        WriteApplicationPeriod(output, hold.ApplicationPeriod, clock, launch.Process);

        // The evidence closes just after the application and the device is released after that, so
        // the pair says how long the system had the device to itself before it went (ADR-67).
        output.WriteLine($"  \"evidenceClosedAtSeconds\": {Seconds(clock, hold.EvidenceClosedAt)},");

        // Taken from the outcome, never written as a constant. On the create path this
        // line once said true unconditionally while the device was still attached.
        output.WriteLine($"  \"released\": {Lower(hold.Released)},");
        output.WriteLine($"  \"releasedAtSeconds\": {Seconds(clock, hold.ReleasedAt)},");

        WriteMonitor(output, hold.Files.Monitor, clock);
        WriteMedium(output, hold.Files.Medium);

        output.WriteLine($"  \"anythingUnexamined\": {Lower(outcome.AnythingUnexamined)},");

        WriteVerdicts(output, report.Verdicts);

        output.WriteLine("}");
    }

    /// <summary>
    /// Every rule of the catalogue, with what it concluded and why.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY RULE, INCLUDING THE ONES WITH NOTHING TO SAY. A report listing only the
    /// interesting rules lets the reader assume the rest passed, and ADR-14 requires the
    /// summary to name every category of incomplete success even when the exit code
    /// carries one. The counters above are the same information collapsed. This is where
    /// it can be acted on.
    ///
    /// The reason travels as a KEY as well as a sentence. A pipeline filtering on
    /// "blocked because no threshold was measured" must not have to match on prose that
    /// changes whenever somebody improves the wording.
    /// </remarks>
    private static void WriteVerdicts(TextWriter output, IReadOnlyList<Verdict> verdicts)
    {
        output.WriteLine("  \"verdicts\": [");

        for (int index = 0; index < verdicts.Count; index++)
        {
            Verdict verdict = verdicts[index];
            string comma = index == verdicts.Count - 1 ? string.Empty : ",";

            output.WriteLine("    {");
            output.WriteLine($"      \"rule\": {Quoted(verdict.RuleName)},");
            output.WriteLine($"      \"status\": {Quoted(StatusName(verdict.Status))},");
            output.WriteLine($"      \"assertion\": {Lower(verdict.RaisedToAssertion)},");
            output.WriteLine($"      \"reason\": {Quoted(verdict.ReasonKey)},");
            output.WriteLine($"      \"evidence\": {{{Evidence(verdict)}}}");
            output.WriteLine($"    }}{comma}");
        }

        output.WriteLine("  ]");
    }

    /// <summary>Every timeline step, with what it did while it held and why it did or did not take effect.</summary>
    /// <remarks>
    /// 🔴 THE DATA BEHIND faultsInjected - ADR-59. Code 12 says some step did not work, and a
    /// pipeline must be able to find which one without parsing prose. One entry per step,
    /// refused ones included, so the list is as long as what the timeline asked for.
    ///
    /// The counters are the step's OWN, over its period. The device wide counters above stay
    /// the whole run's, so the two can be read side by side without one redefining the other.
    /// </remarks>
    private static void WriteFaultSteps(
        TextWriter output, IReadOnlyList<FaultStepEvidence> steps, RunClockAnchor? clock)
    {
        output.WriteLine("  \"faultSteps\": [");

        for (int index = 0; index < steps.Count; index++)
        {
            FaultStepEvidence step = steps[index];
            FaultCounters counters = step.Counters;
            string comma = index == steps.Count - 1 ? string.Empty : ",";

            output.WriteLine("    {");
            output.WriteLine($"      \"step\": {step.Step},");
            output.WriteLine($"      \"fault\": {Quoted(step.FaultName)},");
            output.WriteLine($"      \"thresholdBytes\": {Number(step.ThresholdBytes)},");
            output.WriteLine($"      \"firedAtBytes\": {Number(step.FiredAtBytes)},");

            // When the switch happened, so a file the monitor saw can be placed before or after it.
            output.WriteLine($"      \"firedAtSeconds\": {Seconds(clock, step.FiredAt)},");
            output.WriteLine($"      \"tookEffect\": {Lower(step.TookEffect)},");
            output.WriteLine($"      \"reason\": {Quoted(FindingName(step.Finding))},");
            output.WriteLine($"      \"servedOperations\": {counters.ServedOperations},");
            output.WriteLine($"      \"refusedOperations\": {counters.RefusedOperations},");
            output.WriteLine($"      \"alteredBytes\": {counters.AlteredBytes},");
            output.WriteLine($"      \"delayedOperations\": {counters.DelayedOperations},");
            output.WriteLine($"      \"unflushedBytes\": {counters.UnflushedBytes},");
            output.WriteLine($"      \"flushedBytes\": {counters.FlushedBytes},");
            output.WriteLine($"      \"flushRequests\": {counters.FlushRequests},");
            output.WriteLine($"      \"frequencyCandidates\": {counters.FrequencyCandidates},");
            output.WriteLine($"      \"frequencyStrikes\": {counters.FrequencyStrikes}");
            output.WriteLine($"    }}{comma}");
        }

        output.WriteLine("  ],");
    }

    /// <summary>What the device did while the application ran, or null when no application ran - ADR-66.</summary>
    /// <remarks>
    /// 🔴 THE NUMBER deviceServedOperations ABOVE COULD NOT GIVE. That one is the whole run, with the
    /// formatting and the mount in it, so on a device with a file system it is never zero - and zero
    /// is the reading that says the application was saving somewhere else (OBS-117).
    ///
    /// The keys inside are the whole run's names over a shorter period, so one word keeps one meaning
    /// in the report. ⚠️ The device's counters, not the application's: Windows uses the device too.
    /// Null rather than zeroes when nothing was started, because zeroes would say it ran.
    /// </remarks>
    private static void WriteApplicationPeriod(
        TextWriter output, ApplicationPeriod? period, RunClockAnchor? clock, LaunchedProcess? process)
    {
        if (period is not { } measured)
        {
            output.WriteLine("  \"applicationPeriod\": null,");
            return;
        }

        output.WriteLine("  \"applicationPeriod\": {");

        // When the tool started the application and when it saw it end (ADR-67 point 3). The counters
        // below run on to evidenceClosedAtSeconds, because the period closes with the evidence.
        output.WriteLine($"    \"applicationStartedAtSeconds\": {Seconds(clock, process?.StartRequestedAt)},");
        output.WriteLine($"    \"applicationEndedAtSeconds\": {Seconds(clock, process?.EndedAt)},");
        output.WriteLine($"    \"deviceServedOperations\": {measured.Counters.ServedOperations},");
        output.WriteLine($"    \"faultRefusedOperations\": {measured.Counters.RefusedOperations},");
        output.WriteLine($"    \"deviceBytesWritten\": {measured.MediumBytesWritten}");
        output.WriteLine("  },");
    }

    /// <summary>What the input-output monitor saw, or null when the run never started it - ADR-62, ADR-67.</summary>
    /// <remarks>
    /// 🔴 THE COVERAGE STANDS BESIDE WHAT IT COVERS. An empty list of files from a monitor that did
    /// not start would otherwise read as "the application wrote nothing", so the coverage and its
    /// reasons come first and a reader filtering on them needs no prose.
    ///
    /// Keys and their order are the owner's decision of 2026-12-09 (ADR-67). Words come from
    /// MonitorWords, the one spelling the sentence beside the report uses too.
    /// </remarks>
    private static void WriteMonitor(TextWriter output, MonitorEvidence? monitor, RunClockAnchor? clock)
    {
        if (monitor is null)
        {
            output.WriteLine("  \"monitor\": null,");
            return;
        }

        string reasons = string.Join(", ", monitor.CoverageReasons.Select(reason => Quoted(MonitorWords.Of(reason))));
        OutsideDeviceActivity outside = monitor.OutsideDevice;

        output.WriteLine("  \"monitor\": {");
        output.WriteLine($"    \"coverage\": {Quoted(MonitorWords.Of(monitor.Coverage))},");
        output.WriteLine($"    \"coverageReasons\": [{reasons}],");
        output.WriteLine($"    \"eventsLost\": {monitor.EventsLost},");
        output.WriteLine($"    \"buffersLost\": {monitor.BuffersLost},");
        output.WriteLine($"    \"startedAtSeconds\": {Seconds(clock, monitor.StartedAt)},");
        output.WriteLine($"    \"stoppedAtSeconds\": {Seconds(clock, monitor.StoppedAt)},");
        WriteMonitorProcesses(output, monitor.Processes, clock);
        WriteMonitorFiles(output, monitor.Files);
        output.WriteLine($"    \"filesOmitted\": {monitor.FilesOmitted},");
        output.WriteLine("    \"outsideDevice\": {");
        output.WriteLine($"      \"filesOpened\": {outside.FilesOpened},");
        output.WriteLine($"      \"bytesWritten\": {outside.BytesWritten},");
        output.WriteLine($"      \"bytesRead\": {outside.BytesRead}");
        output.WriteLine("    }");
        output.WriteLine("  },");
    }

    /// <summary>What the device still held once it was plugged in again, or null when no application ran on it - ADR-75.</summary>
    /// <remarks>
    /// 🔴 HOW MUCH WAS CHECKED COMES FIRST, for the reason the monitor's coverage does: an empty list from a
    /// check nobody made would read as "nothing was lost".
    /// </remarks>
    private static void WriteMedium(TextWriter output, MediumEvidence? medium)
    {
        if (medium is null)
        {
            output.WriteLine("  \"medium\": null,");
            return;
        }

        string reasons = string.Join(", ", medium.CheckReasons.Select(reason => Quoted(MediumWords.Of(reason))));
        MediumFile[] listed = medium.Files.Take(MediumEvidence.FileLimit).ToArray();

        output.WriteLine("  \"medium\": {");
        output.WriteLine($"    \"check\": {Quoted(MediumWords.Of(medium.Check))},");
        output.WriteLine($"    \"checkReasons\": [{reasons}],");
        output.WriteLine($"    \"bytesNotKept\": {medium.BytesNotKept},");
        output.WriteLine("    \"files\": [");

        for (int index = 0; index < listed.Length; index++)
        {
            MediumFile file = listed[index];
            string comma = index == listed.Length - 1 ? string.Empty : ",";

            output.WriteLine("      {");
            output.WriteLine($"        \"path\": {Quoted(file.Path)},");
            output.WriteLine($"        \"state\": {Quoted(MediumWords.Of(file.State))},");
            output.WriteLine($"        \"firstLostByte\": {Number(file.FirstLostByte)},");
            output.WriteLine($"        \"writtenByApplication\": {Flag(file.WrittenByApplication)},");
            output.WriteLine($"        \"applicationWasTold\": {Flag(file.ApplicationWasTold)}");
            output.WriteLine($"      }}{comma}");
        }

        output.WriteLine("    ],");
        output.WriteLine($"    \"filesOmitted\": {medium.Files.Count - listed.Length}");
        output.WriteLine("  },");
    }

    /// <summary>The application's tree as the monitor saw it, its first process first.</summary>
    /// <remarks>
    /// The program's file name alone, never its folder: a path off our device carries the name of
    /// the user's account (docs/model-zagrozen.md 8.4, ADR-67 point 1).
    /// </remarks>
    private static void WriteMonitorProcesses(
        TextWriter output, IReadOnlyList<MonitoredProcess> processes, RunClockAnchor? clock)
    {
        output.WriteLine("    \"processes\": [");

        for (int index = 0; index < processes.Count; index++)
        {
            MonitoredProcess process = processes[index];
            string comma = index == processes.Count - 1 ? string.Empty : ",";

            output.WriteLine("      {");
            output.WriteLine($"        \"processId\": {process.ProcessId},");
            output.WriteLine($"        \"parentProcessId\": {process.ParentProcessId},");
            output.WriteLine($"        \"image\": {Quoted(process.Image)},");
            output.WriteLine($"        \"root\": {Lower(process.Root)},");
            output.WriteLine($"        \"startedAtSeconds\": {Seconds(clock, process.StartedAt)},");
            output.WriteLine($"        \"endedAtSeconds\": {Seconds(clock, process.EndedAt)},");
            output.WriteLine($"        \"exitCode\": {Number(process.ExitCode)},");
            output.WriteLine($"        \"aliveAtEvidenceClose\": {Lower(process.AliveAtEvidenceClose)},");
            output.WriteLine($"        \"aliveAtRelease\": {Lower(process.AliveAtRelease)}");
            output.WriteLine($"      }}{comma}");
        }

        output.WriteLine("    ],");
    }

    /// <summary>The files on our device, in the order the evidence holds them.</summary>
    /// <remarks>
    /// The status in the form Windows prints it, 0x and eight hexadecimal digits, so it can be
    /// looked up as it stands. A number would be read as a count by somebody who was not told.
    /// </remarks>
    private static void WriteMonitorFiles(TextWriter output, IReadOnlyList<MonitoredFile> files)
    {
        output.WriteLine("    \"files\": [");

        for (int index = 0; index < files.Count; index++)
        {
            MonitoredFile file = files[index];
            string comma = index == files.Count - 1 ? string.Empty : ",";
            string? status = file.FirstFailureStatus is { } failure
                ? "0x" + failure.ToString("X8", CultureInfo.InvariantCulture)
                : null;

            output.WriteLine("      {");
            output.WriteLine($"        \"path\": {Quoted(file.Path)},");
            output.WriteLine($"        \"bytesWrittenByApplication\": {file.BytesWrittenByApplication},");
            output.WriteLine($"        \"bytesReadByApplication\": {file.BytesReadByApplication},");
            output.WriteLine($"        \"failedOperationsOfApplication\": {file.FailedOperationsOfApplication},");
            output.WriteLine($"        \"firstFailureStatus\": {Quoted(status)},");
            output.WriteLine($"        \"flushesByApplication\": {file.FlushesByApplication},");
            output.WriteLine($"        \"bytesWrittenAfterLastFlush\": {file.BytesWrittenAfterLastFlush},");
            output.WriteLine($"        \"bytesWrittenByOthers\": {file.BytesWrittenByOthers},");
            output.WriteLine(
                $"        \"bytesWrittenAfterApplicationEnded\": {Number(file.BytesWrittenAfterApplicationEnded)},");
            output.WriteLine($"        \"deleted\": {Lower(file.Deleted)}");
            output.WriteLine($"      }}{comma}");
        }

        output.WriteLine("    ],");
    }

    /// <summary>A step's finding as the report spells it, never as the enum happens to.</summary>
    /// <remarks>
    /// Written out for the reason StatusName is: these words travel in other people's pipelines,
    /// and a rename of the enum must not change the contract without anybody deciding to.
    ///
    /// Internal rather than private because the JUnit report says the same word for the same step,
    /// and one spelling is the only way the two reports cannot differ.
    /// </remarks>
    internal static string FindingName(FaultStepFinding finding) => finding switch
    {
        FaultStepFinding.TookEffect => "tookEffect",
        FaultStepFinding.RefusedByReader => "refusedByReader",
        FaultStepFinding.NoDevice => "noDevice",
        FaultStepFinding.ThresholdNotReached => "thresholdNotReached",
        FaultStepFinding.SwitchNotCompleted => "switchNotCompleted",
        FaultStepFinding.ReplacedBeforeAnyOperation => "replacedBeforeAnyOperation",
        FaultStepFinding.NoEffect => "noEffect",
        FaultStepFinding.NotArmed => "notArmed",
        _ => "noEffect",
    };

    /// <summary>
    /// The status as the glossary spells it, never as the enum happens to.
    /// </summary>
    /// <remarks>
    /// Written out rather than taken from ToString, because these four words are a
    /// public vocabulary that travels in other people's pipelines. A rename of the enum
    /// would otherwise change the contract without anybody deciding to.
    ///
    /// Public because the run screen shows the same word beside each verdict, and one
    /// spelling in two places is the only way the screen and the report cannot differ.
    /// </remarks>
    public static string StatusName(VerdictStatus status) => status switch
    {
        VerdictStatus.NotApplicable => "notApplicable",
        VerdictStatus.Passed => "passed",
        VerdictStatus.Failed => "failed",
        VerdictStatus.Blocked => "blocked",
        _ => "blocked",
    };

    private static string Evidence(Verdict verdict) =>
        string.Join(", ", verdict.Evidence.Select(fact => $"{Quoted(fact.Name)}: {Quoted(fact.Value)}"));
}
