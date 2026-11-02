using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Storage;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Cli;

/// <summary>
/// The walking skeleton: a complete path from a scenario file to an exit code.
/// </summary>
/// <remarks>
/// Not a layer but a whole path. Every element that is not built yet returns an
/// official "I do not know" using the same vocabulary the finished product will use
/// for real uncertainty, rather than a placeholder that quietly looks like success.
///
/// Because of that the system never passes through a period in which it appears
/// ready while pretending to have checked something.
///
/// Channels are separated and that separation is contract. Machine readable data
/// goes to standard output, everything a person reads goes to standard error, so a
/// pipeline can consume one without the other. Help is the one deliberate exception
/// and not a hole in the rule: it is the requested result of a successful run, so it
/// is data on standard output rather than a note about a run that went wrong.
/// </remarks>
internal static class Program
{
    /// <summary>The one request to end this run from outside - ADR-57.</summary>
    /// <remarks>
    /// Shared by the signal handlers, which write it on a thread of the system's choosing,
    /// and by the commands, which move it through the phases of their device. The decision
    /// about what each phase does lives in the type, not here.
    /// </remarks>
    private static readonly RunInterruption Interruption = new();

    /// <summary>The signal registrations, kept for the life of the process.</summary>
    /// <remarks>
    /// Held in a field because a registration that is collected is withdrawn - its
    /// finalizer unregisters it - and the process would go back to dying on Ctrl+C at
    /// whatever moment the collector chose.
    /// </remarks>
    private static PosixSignalRegistration[] signalRegistrations = [];

    private static int Main(string[] args)
    {
        // 🔴 WIRED BEFORE ANYTHING ELSE - W11. Until 2026-10-26 nothing here caught an
        // exception or answered a signal, and a probe measured the cost: Ctrl+C ended the
        // process with 0xC000013A and no cleanup, an exception on a thread other than this
        // one ran no `finally` anywhere, and an exception on this one ran only Dispose,
        // which stops our server and leaves the session alive. Every one of those left a
        // phantom disk once a device existed.
        ListenForInterruptions();
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
            EndAfterAFailureElsewhere(failure.ExceptionObject as Exception);

        try
        {
            return RunCommand(args);
        }
        catch (Exception failure)
        {
            // 🔴 REACHED ONLY AFTER EVERY `finally` BELOW HAS RUN, which is the point. A
            // command holding a device releases it on the way out, so by the time this
            // speaks the device is gone or named as left behind. The catch is everything
            // because anything that reaches it was not expected - 1 RUNTIME, which D22
            // declared and nothing returned until now.
            return ReportUnexpectedFailure(failure);
        }
    }

    /// <summary>Reads the command line and runs the command it names.</summary>
    private static int RunCommand(string[] args)
    {
        // Checked before anything else. Asking for help is a success, so it must not
        // fall through into the branch that reports a badly written invocation.
        if (IsHelpRequest(args))
        {
            Help.WriteTo(Console.Out);
            return (int)ExitCode.Ok;
        }

        // Dispatch reads the catalogue rather than a chain of branches, and that is
        // the whole point rather than a tidy up. Help renders the same array, so the
        // two cannot advertise different sets of commands - which they did, measured.
        CommandEntry? command = CommandCatalogue.Match(args);

        if (command is null)
        {
            // The list comes from the catalogue rather than the message. Until
            // 2026-08-22 this answered every unknown command with the usage line of
            // ONE command, so "vpl device" was told about "vpl run".
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageUnknownCommand, CommandCatalogue.KnownCommands()));
            return (int)ExitCode.Usage;
        }

        string[] remaining = args[command.Words.Length..];

        // 🔴 PARSED HERE FOR EVERY COMMAND, not inside the one command that has options.
        // Until 2026-09-03 the two device commands read their argument out of position
        // zero and never looked at the rest of the line, so an option meant for run was
        // accepted and dropped without a word. Doing this once, before dispatch, is what
        // makes "this command knows no options" a real answer rather than an absence.
        CommandOptions options = CommandOptions.From(
            remaining, command.AcceptedOptions, command.MaximumArguments);

        if (options.MalformedOptionMessageKey is { } malformed)
        {
            Console.Error.WriteLine(options.MalformedOptionArgument is { } detail
                ? Messages.Render(malformed, detail)
                : Messages.Render(malformed));
            return (int)CommandOptions.MalformedCode;
        }

        if (options.Arguments.Length == 0)
        {
            // The command was recognised and its argument is missing, which is a
            // different mistake from typing a command that does not exist. Saying so
            // with that command's own usage line beats naming an unrelated one.
            Console.Error.WriteLine(
                Messages.Render(Messages.UsageMissingArgument, CommandCatalogue.Invocation(command)));
            return (int)ExitCode.Usage;
        }

        return command.Run(options);
    }

    /// <summary>Answers Ctrl+C, Ctrl+Break, the console closing and the system shutting down.</summary>
    /// <remarks>
    /// Four signals, two sources: a person (130) and the system (143), as ADR-57 maps them.
    /// Logging off has no signal in .NET 10 and stays out of reach.
    /// </remarks>
    private static void ListenForInterruptions()
    {
        signalRegistrations =
        [
            PosixSignalRegistration.Create(
                PosixSignal.SIGINT, context => OnInterruption(context, InterruptionSource.Person)),
            PosixSignalRegistration.Create(
                PosixSignal.SIGQUIT, context => OnInterruption(context, InterruptionSource.Person)),
            PosixSignalRegistration.Create(
                PosixSignal.SIGHUP, context => OnInterruption(context, InterruptionSource.System)),
            PosixSignalRegistration.Create(
                PosixSignal.SIGTERM, context => OnInterruption(context, InterruptionSource.System)),
        ];
    }

    /// <summary>Carries out what the interruption decided for the phase the run is in.</summary>
    /// <remarks>
    /// 🔴 ENDING THE PROCESS HERE IS RIGHT ONLY BEFORE A DEVICE EXISTS. The run may be
    /// waiting at the consent question, and Console.ReadLine does not come back when a
    /// signal is cancelled (measured), so nothing would ever notice the request. With
    /// nothing created there is nothing to undo, and the sentence says no report was written.
    ///
    /// 🔴 FOR THE CONSOLE CLOSING, THIS BLOCKS FOR GOOD. Returning ends the process at once
    /// whatever the handler said - measured 13 to 14 ms - so the only way to let the run
    /// release its device is to keep this thread here while it does. The run's own return
    /// from Main ends the process with its code (measured), and the system ends it after
    /// 5 s otherwise (measured 5021 to 5037 ms). Those 5 s are the system's, not ours.
    /// </remarks>
    private static void OnInterruption(PosixSignalContext context, InterruptionSource source)
    {
        InterruptionResponse response = Interruption.Request(source);
        TryWriteLine(Messages.Render(RunInterruption.MessageKeyFor(response)));

        if (response == InterruptionResponse.EndNow)
        {
            Environment.Exit((int)Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }

        context.Cancel = true;

        if (source == InterruptionSource.System)
        {
            Thread.Sleep(Timeout.Infinite);
        }
    }

    /// <summary>Says that something nothing expected has failed, and ends with 1.</summary>
    /// <remarks>
    /// The sentence first, then the exception whole - type, message and stack - because the
    /// repair D22 names for this code is "report it to us", and a report without the stack
    /// is a report nobody can act on. There is no machine report: the run did not get far
    /// enough to describe itself honestly, and the sentence says so.
    /// </remarks>
    private static int ReportUnexpectedFailure(Exception failure)
    {
        TryWriteLine(Messages.Render(RunMessageKeys.UnexpectedFailure));
        TryWriteLine(failure.ToString());
        return (int)ExitCode.Runtime;
    }

    /// <summary>Releases what is held after a failure on a thread nobody owns, then ends with 1.</summary>
    /// <remarks>
    /// 🔴 THE RELEASE COMES FIRST AND THE SENTENCE SECOND, as in the interface. The process
    /// ends the moment this returns, and the sentence is worth nothing beside a disk left
    /// attached. LastResort reaches the run's single release, so a failure in the middle
    /// of an ordinary release waits for it rather than starting a second one.
    ///
    /// Ending with 1 rather than letting the runtime end the process is measured to work
    /// from here, and it is what D22 promises - the runtime's own code is 0xE0434352.
    /// </remarks>
    private static void EndAfterAFailureElsewhere(Exception? failure)
    {
        IReadOnlyList<string> released = LastResort.Release();

        TryWriteLine(Messages.Render(RunMessageKeys.UnexpectedFailure));
        TryWriteLine(failure?.ToString() ?? string.Empty);

        foreach (string sentence in released)
        {
            TryWriteLine(sentence);
        }

        Environment.Exit((int)ExitCode.Runtime);
    }

    /// <summary>Writes a line to the diagnostic channel unless that channel is what failed.</summary>
    /// <remarks>
    /// For the paths that speak while something is already going wrong. A full disk under
    /// a redirected channel throws (read in the .NET source), and so may a console that is
    /// closing - and an exception here would replace the report it was trying to make.
    /// </remarks>
    private static void TryWriteLine(string text)
    {
        try
        {
            Console.Error.WriteLine(text);
        }
        catch (IOException)
        {
            // Nowhere left to say it.
        }
    }

    /// <summary>Releases the device if the run is leaving without having done so.</summary>
    /// <remarks>
    /// Called from `finally` in both commands that create a device, so it runs on the way
    /// out of an exception as well as after an ordinary end. On the ordinary path the
    /// release has already happened and this only withdraws the last resort.
    /// </remarks>
    private static void ReleaseIfStillHeld(SingleRelease release)
    {
        if (!release.HasReleased)
        {
            _ = Interruption.TryEnter(RunPhase.ReleasingDevice);

            foreach (string sentence in SentencesAbout(release))
            {
                TryWriteLine(sentence);
            }
        }

        LastResort.Forget();
    }

    /// <summary>Releases, if nobody has yet, and says what the release left behind.</summary>
    private static IReadOnlyList<string> SentencesAbout(SingleRelease release)
    {
        ReleaseOutcome outcome = release.Release();
        var sentences = new List<string>();

        foreach (string residue in outcome.ResidueMessageKeys)
        {
            sentences.Add(Messages.Render(residue));
        }

        if (release.FailureDetail.Length > 0)
        {
            sentences.Add(release.FailureDetail);
        }

        // A failed release already names itself in the residue, so only success needs a
        // sentence of its own - otherwise the person would read about a release and not
        // learn whether it happened.
        if (outcome.Succeeded)
        {
            sentences.Add(Messages.Render(Messages.DeviceReleasedAfterFailure));
        }

        return sentences;
    }

    /// <summary>
    /// Runs a scenario and reports what the run proved.
    /// </summary>
    /// <remarks>
    /// Reached through the catalogue rather than called from a branch, so that the
    /// list of commands has exactly one copy.
    ///
    /// ⚠️ WINDOWS ONLY SINCE 2026-09-01, and the annotation is honest rather than
    /// defensive: this command can now create a device, and the executor that does it
    /// talks to the Windows storage stack. The path that reads a scenario and creates
    /// nothing would run anywhere, but a method cannot be half annotated and pretending
    /// otherwise would move the complaint to whoever ran it on the wrong system.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static int RunScenario(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        string path = options.Arguments[0];

        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        Console.Error.WriteLine(Messages.Render(Messages.ScenarioAccepted));

        // 🔴 SAYING WHY, not only that nothing happened. Until now this command
        // reported "3 requested, 0 injected" and left the reader to guess whether the
        // faults were unknown, the triggers unsupported, or the tool simply broken.
        // Reading the timeline turns that silence into a named reason per step.
        //
        // Read BEFORE anything is started, so that a person watching sees what this run
        // can and cannot do before their own application takes over the screen.
        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        ReportTimelineRefusals(timeline);

        // 🔴 SAID HERE, BEFORE ANYTHING STARTS, FOR THE SAME REASON - ADR-59. An "apply" outside
        // the timeline is a field the format does not have, so it arms nothing, and it still
        // counts as asked for: a run that then claimed it injected everything the file asked
        // for would be keeping quiet about it.
        int appliesOutsideTimeline = RequestedFaults.OutsideTimeline(document);

        if (appliesOutsideTimeline > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                RunMessageKeys.ApplyOutsideTimeline, appliesOutsideTimeline));
        }

        // 🔴 THE RULES THE SCENARIO RAISED, READ BEFORE ANY DEVICE EXISTS. A name that
        // is not in the catalogue ends the run here rather than being skipped: rule
        // names are a closed vocabulary, so a scenario asking to assert
        // "data-integrety" would otherwise run with no assertion at all and report
        // success for a check nobody made.
        //
        // 🔴 AN ENTRY THAT IS NO NAME AT ALL ENDS IT TOO - ADR-60. A list or a block in the
        // list, or an empty entry, used to be skipped without a word, which is the same
        // silent green by another route.
        AssertionsReading assertions = RequestedAssertions.Read(document);

        if (assertions.AnythingWrong)
        {
            ReportRefusedAssertions(assertions);
            return (int)ExitCode.Config;
        }

        // ⚠️ SAID, NOT REFUSED. Raising a soft rule is the user's call - D5 puts the
        // consequence axis in their hands - but soft rules treated as hard are the
        // source of the avalanche acceptance criterion 7 exists to prevent, so the tool
        // says so rather than letting it happen quietly.
        foreach (string soft in assertions.SoftRulesRaised)
        {
            Console.Error.WriteLine(Messages.Render(Messages.SoftRuleRaisedToAssertion, soft));
        }

        // Every rule in the catalogue gets a verdict, including the ones with nothing to
        // say. Judging is a pure function over recorded evidence - architecture 5 - so
        // this is the only place the run touches it.
        IReadOnlyList<Verdict> VerdictsFor(FaultProof proof) =>
            VerdictJudgement.Judge(proof, assertions.Raised);

        // A local function rather than a value, because the number of faults injected is
        // only known after the application has finished - and the refusal paths below
        // need the same counters before it ever starts. Two hand written copies of this
        // shape would drift the first time a field is added.
        //
        // 🔴 BOTH NUMBERS COUNT STEPS SINCE W14 - ADR-59. Requested is every timeline step plus
        // every stray "apply", injected is every step that took effect on its own counters.
        // Until then injected was 0 or 1 against a count of every "apply" in the file, so a
        // timeline with three working steps ended with code 12 (OBS-79).
        RunOutcome OutcomeOf(int faultsInjected, IReadOnlyList<Verdict> verdicts) => new()
        {
            FaultsRequested = RequestedFaults.Count(document, timeline),
            FaultsInjected = faultsInjected,

            // Counted from the verdicts rather than stated, so the numbers and the list
            // cannot disagree. Before ADR-39 this line said "9 blocked" as a constant,
            // which was true, unattributable and impossible to act on.
            AssertionsFailed = verdicts.Count(verdict => verdict.BrokeAnAssertion),
            RulesFailed = verdicts.Count(verdict => verdict.Status == VerdictStatus.Failed),
            RulesBlocked = verdicts.Count(verdict => verdict.Status == VerdictStatus.Blocked),
            RulesPassed = verdicts.Count(verdict => verdict.Status == VerdictStatus.Passed),
            RulesNotApplicable = verdicts.Count(
                verdict => verdict.Status == VerdictStatus.NotApplicable),
        };

        // Every step judged, with or without a device. A run that held none still owes the
        // report one entry per step, each saying why nothing could carry it.
        IReadOnlyList<FaultStepEvidence> StepsOf(DeviceHold held) =>
            held.Created ? held.Steps : FaultStepEvidence.Judge(timeline, evidence: null);

        // 🔴 THE PROFILE IS READ ONLY BECAUSE THE USER NAMED IT, never found. Searching
        // beside the scenario would let an archive carry one along, and then unpacking
        // somebody's download would be enough to hand them execution (ADR-31).
        LaunchStep launch = LaunchStep.NotRequested;
        DeviceHold hold = DeviceHold.None;

        if (options.LaunchProfilePath is { } profilePath)
        {
            LaunchPlan plan = PrepareLaunch(profilePath, options.LaunchAllowed);

            if (plan.Stop is { } refused)
            {
                // 🔴 THE REPORT IS WRITTEN HERE TOO, and until 2026-09-01 it was not.
                // Every earlier way of stopping happens before the scenario is accepted,
                // so there is no run to account for. This one happens after: the scenario
                // was read, the timeline was reported, and then the run declined to start
                // a program. Leaving the data channel empty would mean the only artifact
                // a pipeline keeps says nothing about a run that did happen, which is
                // inviolable rule 1 read one artifact too shallowly.
                IReadOnlyList<Verdict> refusedVerdicts = VerdictsFor(FaultProof.NothingAsked());
                WriteMachineReport(
                    OutcomeOf(0, refusedVerdicts), refused, LaunchStep.StoppedAt(refused), hold,
                    StepsOf(hold), refusedVerdicts, scenario.Meta);
                return (int)refused;
            }

            // 🔴 THE DEVICE IS CREATED ONLY BECAUSE SOMETHING WILL USE IT - ADR-33. Its
            // life is the application's life, so with no application there is no lifetime
            // to hold one for, and a run without a profile stays the reading it has always
            // been: what this scenario would prove, creating nothing.
            DeviceReadResult read = DeviceSection.Read(document);

            if (read.IsMissing)
            {
                Console.Error.WriteLine(Messages.Render(Messages.DeviceSectionMissing));
                return (int)ExitCode.Config;
            }

            if (!read.IsAccepted)
            {
                ReportDeviceRefusal(read);
                return (int)read.RefusalExitCode;
            }

            (hold, launch) = HoldADeviceAndRun(
                plan.Profile!, read.Properties!, timeline, scenario.Meta?.Seed ?? 0);

            // 🔴 ASKED AFTER THE RELEASE, NOT ONLY WHEN THE SIGNAL CAME - ADR-57. The
            // application shares our console and can end from the same Ctrl+C before our
            // handler runs (measured on the test machine), in which case everything above
            // went down the ordinary path. A tool failure keeps its code, because a device
            // that stayed behind needs a repair 130 would deny.
            if (Interruption.ExitCode is { } interrupted)
            {
                // The same race from the application's side: it ended of the signal before
                // our handler ran, so the launcher reported an ordinary end and the sentence
                // above called the code its own. Measured with the console closed (W11, P5).
                // Said only when the request found the device held - one arriving after the
                // application had finished says nothing about the code it finished with.
                if (launch.Performed && !launch.EndedByInterruption
                    && Interruption.RequestedDuring == RunPhase.HoldingDevice)
                {
                    Console.Error.WriteLine(Messages.Render(RunMessageKeys.ApplicationEndedAroundInterruption));
                }

                launch = launch with
                {
                    Stop = ExitCodePrecedence.WithInterruption(launch.Stop ?? ExitCode.Ok, interrupted),
                };
            }

            if (launch.Stop is { } stop)
            {
                IReadOnlyList<Verdict> stoppedVerdicts = VerdictsFor(hold.Proof);
                WriteMachineReport(
                    OutcomeOf(hold.FaultsInjected, stoppedVerdicts), stop, launch, hold,
                    StepsOf(hold), stoppedVerdicts, scenario.Meta);
                return (int)stop;
            }
        }

        IReadOnlyList<Verdict> verdicts = VerdictsFor(hold.Proof);
        RunOutcome outcome = OutcomeOf(hold.FaultsInjected, verdicts);
        ExitCode code = ExitCodePrecedence.Resolve(outcome);
        IReadOnlyList<FaultStepEvidence> steps = StepsOf(hold);

        // 🔴 HOW MANY OF THE REQUESTED FAULTS TOOK EFFECT, AND WHY EACH OTHER ONE DID NOT -
        // ADR-59, ADR-14. Code 12 now says "some step did not work", and the sentence that goes
        // with it has to say which, or the reader is sent looking through a file that may be
        // fine. Steps the reader refused were named when the scenario was read.
        if (hold.Created && outcome.FaultsRequested > 0)
        {
            ReportStepsThatTookEffect(outcome, steps, hold.MediumBytesWritten);
        }

        // The single sentence names every category of incomplete success, not only the
        // one the exit code carries. A sentence listing just the loudest category is
        // true and still leaves a false impression of how much was examined.
        //
        // 🔴 TWO SENTENCES SINCE 2026-09-01, because the first one stopped being true for
        // every run. "No fault was injected" was a safe thing to say while nothing could
        // inject one - now a run can arm a fault that really bites somebody's application,
        // and telling that run it proved nothing would be the tool understating its own
        // evidence.
        //
        // 🔴 THE FIRST SENTENCE SPEAKS OF THE DEVICE SINCE W14 - B03. It used to say the device
        // did what the scenario asked to "the operations the application performed", while
        // the counters behind it also hold formatting, the system's own writes and any other
        // program. Until the input-output monitor can tell those apart (P7-0) the sentence
        // claims what the evidence carries and no more.
        Console.Error.WriteLine(Messages.Render(outcome.FaultsInjected > 0
            ? Messages.FaultTookEffectOnTheDevice
            : Messages.ScenarioProvedNothing));

        ReportBlockedRules(verdicts);

        WriteMachineReport(outcome, code, launch, hold, steps, verdicts, scenario.Meta);

        return (int)code;
    }

    /// <summary>Says how many requested faults took effect, and one sentence for each step that did not.</summary>
    /// <remarks>
    /// Refused steps get no second sentence here - the reader named each of them, with every
    /// reason, before the device existed. Neither do steps that took effect: the count says
    /// them, and faultSteps in the report carries their numbers.
    /// </remarks>
    private static void ReportStepsThatTookEffect(
        RunOutcome outcome, IReadOnlyList<FaultStepEvidence> steps, long mediumBytesWritten)
    {
        Console.Error.WriteLine(Messages.Render(
            RunMessageKeys.StepsTookEffect, outcome.FaultsInjected, outcome.FaultsRequested));

        foreach (FaultStepEvidence step in steps)
        {
            string fault = step.FaultName ?? "-";
            string threshold = step.ThresholdBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";
            string firedAt = step.FiredAtBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";

            string? sentence = step.Finding switch
            {
                FaultStepFinding.ThresholdNotReached => Messages.Render(
                    RunMessageKeys.StepThresholdNotReached, step.Step, fault, threshold,
                    mediumBytesWritten.ToString(CultureInfo.InvariantCulture)),
                FaultStepFinding.SwitchNotCompleted => Messages.Render(
                    RunMessageKeys.StepSwitchNotCompleted, step.Step, fault, threshold),
                FaultStepFinding.ReplacedBeforeAnyOperation => Messages.Render(
                    RunMessageKeys.StepReplacedBeforeAnyOperation, step.Step, fault, firedAt),
                FaultStepFinding.NoEffect => Messages.Render(
                    RunMessageKeys.StepNoEffect, step.Step, fault, firedAt),
                FaultStepFinding.NotArmed => Messages.Render(
                    RunMessageKeys.StepNotArmed, step.Step, fault),
                _ => null,
            };

            if (sentence is not null)
            {
                Console.Error.WriteLine(sentence);
            }
        }
    }

    /// <summary>
    /// Shows what a device described by a scenario WILL be, creating nothing.
    /// </summary>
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
    internal static int PreviewDevice(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        string path = options.Arguments[0];

        // The same one path every command takes, including the shape guard - a preview
        // that skipped it would read a scenario the run would refuse.
        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return (int)scenario.ExitCode;
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceSectionMissing));
            return (int)ExitCode.Config;
        }

        if (!read.IsAccepted)
        {
            ReportDeviceRefusal(read);
            return (int)read.RefusalExitCode;
        }

        DeviceProperties device = read.Properties!;
        WriteDevicePreview(device);

        // The unspecified ones are listed in the plan above. Naming here, on the
        // diagnostic channel, the ones that CREATING would refuse over is the whole
        // point of a preview: the difference between reading a scenario and acting on
        // it should be discovered before the run, not from its exit code.
        if (device.MissingForCreation.Count > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                AdapterMessageKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
        }

        // 🔴 NO SENTENCE ABOUT REMOVABILITY AND WRITE CACHING, and its absence is
        // deliberate. One stood here until 2026-10-13 and said the system keeps write
        // caching off for a removable device. Measured on the device it was false in both
        // halves - OBS-66 - and a test now reddens if any sentence about write caching
        // comes back on this channel.
        if (device.ReportsFalseCapacity)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceReportsFalseCapacity));
        }

        return (int)ExitCode.Ok;
    }

    /// <summary>
    /// Creates the device a scenario describes, proves it exists, and releases it.
    /// </summary>
    /// <remarks>
    /// The first command in this product that changes anything outside its own
    /// process, so what it does and does NOT do is written out rather than inferred.
    ///
    /// IT WRITES TO THE DEVICE IT CREATES, and that is not optional. Measured: a
    /// device that has never been written to appears to Windows as an MBR disk with a
    /// partition on it, and only a write clears that. Since 2026-08-23 the device is
    /// left with a partition table and, when the scenario names one, a file system -
    /// so it is no longer empty of structure either.
    ///
    /// The initialising write goes through the SAME GUARD as any other write rather
    /// than happening inside the adapter. Our own bytes are on the same path as
    /// everybody else's, so inviolable rule 17 covers the one write that would
    /// otherwise be invisible to it.
    ///
    /// It releases what it created before returning. A command that left a device
    /// attached would leave one behind on every failure, and this version has no
    /// scenario run to hand it to.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static int CreateDevice(CommandOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        DeviceReadOutcome read = ReadDeviceFromScenario(options.Arguments[0]);
        if (read.Properties is null)
        {
            return (int)read.ExitCode;
        }

        DeviceProperties device = read.Properties;

        // Refused before anything is started, and it names every missing property at
        // once rather than one per run.
        if (device.MissingForCreation.Count > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                AdapterMessageKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
            return (int)ExitCode.Data;
        }

        // 🔴 REFUSED ONCE A REQUEST TO END HAS ARRIVED - ADR-57. The handler decided there
        // was nothing to undo and is ending the process, so starting to create something
        // now would race it with a device half made.
        if (!Interruption.TryEnter(RunPhase.CreatingDevice))
        {
            return (int)Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted);
        }

        var runId = new RunId(Guid.NewGuid());
        using var executor = new IscsiDeviceExecutor();

        CreateOutcome created = executor.Create(device);

        ReportLeftovers(created, executor);

        if (!created.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            ReportCreationEvidence(executor);
            return (int)ExitCodePrecedence.WithInterruption(created.ExitCode, Interruption.ExitCode);
        }

        // The claim is minted HERE, from what the system reported, and the guard is
        // built around it. Everything below this line is checked against it.
        var claim = new DeviceClaim(runId, created.Device);
        var guarded = new GuardedDeviceExecutor(executor, runId, [claim]);

        // 🔴 FROM HERE THE DEVICE EXISTS, AND IT IS RELEASED ON EVERY WAY OUT - W11. The
        // ordinary path releases inside ProveAndRelease. An exception releases in the
        // `finally` before Main reports it. A failure on another thread releases through
        // the last resort. All three go through one SingleRelease, so whichever comes
        // second waits for the first and nothing is torn down twice.
        var release = new SingleRelease(() => guarded.Release(created.Device));
        LastResort.Register(() => SentencesAbout(release));

        try
        {
            ExitCode ending = ProveAndRelease(executor, guarded, created, device, read, release);
            return (int)ExitCodePrecedence.WithInterruption(ending, Interruption.ExitCode);
        }
        finally
        {
            ReleaseIfStillHeld(release);
        }
    }

    /// <summary>
    /// Proves a fault reaches the device the create command made, then releases it.
    /// </summary>
    /// <remarks>
    /// The body CreateDevice had until W11, split off so that the lifetime around it - the
    /// single release and the `finally` - reads as one screen rather than wrapping two
    /// hundred lines in a block.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static ExitCode ProveAndRelease(
        IscsiDeviceExecutor executor,
        GuardedDeviceExecutor guarded,
        CreateOutcome created,
        DeviceProperties device,
        DeviceReadOutcome read,
        SingleRelease release)
    {
        // ⚠️ ENTERED EVEN WHEN A REQUEST ARRIVED DURING CREATION, and deliberately. This
        // command has no application to end and holds the device for a few seconds of its
        // own writes, so the proof is allowed to finish and the report shows a whole proof
        // rather than a hole. The request still decides the code and refuses nothing else.
        _ = Interruption.TryEnter(RunPhase.HoldingDevice);

        WriteOutcome cleared = ClearLayout(guarded, created.Device, device);

        // 🔴 THE FAULT GOES IN AFTER THE PROVING WRITE, and the order IS the evidence.
        // The write above had to succeed; the identical write below has to fail. One
        // address, one operation, two results, and the only thing that changed between
        // them is the injection - so a failure here has no other explanation available.
        //
        // Without the first write, "the write failed" would also be consistent with a
        // device that never came up properly. Positive control before negative control.
        FaultProof proof = ProveFaultReachesTheDevice(
            guarded, created.Device, device, read.Document, cleared.Succeeded);

        // 🔴 READ BEFORE THE RELEASE, and the order is the whole point. Releasing tears
        // the backing store down, after which this number reads as -1 - which means
        // "nothing was ever written". The one field in the report whose job is to prove
        // the write LANDED would have said the opposite of the truth on every
        // successful run.
        long highestSectorWritten = executor.HighestSectorWritten;

        // Read before the release for the same reason as the line above: releasing
        // tears the device down, and afterwards there is no volume left to ask.
        string? createdFileSystem = executor.CreatedFileSystem;

        // Read before the release for the same reason as the two above: the release
        // tears the partition down and the letter goes with it, so afterwards this
        // answers "no letter" for a device that had one all run.
        char? assignedLetter = executor.AssignedDriveLetter;

        // Not read from the system here, unlike the three above. The executor measured the
        // layout once, while the device was up, and holds that measurement - so the note it
        // may have attached and the fields below are two views of the same reading rather
        // than two readings that could disagree.
        ObservedLayout observed = executor.ObservedLayout;
        bool? layoutAdopted = PartitionTableBytes.LayoutAdopted(device, observed);

        // Read before the release like the three above, and for the sharpest version of
        // the same reason: a released device is no longer a disk anything can be asked
        // about, so this would answer false for a medium that was protected all run.
        bool mediumProtected = guarded.MediumReportedProtected;

        // Read before the release for the same reason, and it is the counter the field
        // above cannot do without. The glossary entry for mediumReportedProtected names
        // this as the neighbour that separates its two cases, and until now that
        // neighbour existed on the run report only - so on the one report where the
        // protection is proven, the number telling a protected medium apart from an
        // untouched one was missing.
        long servedOperations = guarded.ServedOperations;

        // Read before the release like every counter beside it. A delay armed on a
        // device nobody drove has held nothing back, and that has to stay legible next
        // to a run where it held plenty.
        long delayedOperations = guarded.DelayedOperations;

        // 🔴 READ BEFORE THE RELEASE, LIKE EVERY COUNTER ABOVE IT - AND UNTIL P6c-2 THIS
        // ONE WAS NOT. It was passed inline to the report below, which happens after the
        // release, and the release tears the target down: the executor answers this from
        // a target it has just dropped, so the field could only ever print zero. The
        // comment three lines up said counters are read before the release while the
        // argument list broke that rule on the same screen. OBS-62.
        long mediumBytesWritten = guarded.MediumBytesWritten;

        // The per switch counts travel the same way and would have arrived empty for the
        // same reason. Read here rather than in the call, which is where the mistake fits.
        IReadOnlyList<long> firedAt = guarded.FaultFiredAtBytes;

        // What stopped a switch that owed a system call. This path writes to the medium
        // itself, so a threshold armed switch can fire and fail here just as it can under
        // an application - and a report that carried the failure on only one of the two
        // commands is the shape ADR-43 had to repair once already.
        string? deferredProblem = guarded.DeferredArmingProblem;

        _ = Interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = release.Release();

        WriteCreateReport(
            created, cleared, released, highestSectorWritten, createdFileSystem, assignedLetter,
            observed, layoutAdopted, proof, mediumProtected, servedOperations,
            delayedOperations, mediumBytesWritten, firedAt, read.Meta);

        if (deferredProblem is not null)
        {
            Console.Error.WriteLine(Messages.Render(deferredProblem));
        }

        foreach (string residue in released.ResidueMessageKeys)
        {
            Console.Error.WriteLine(Messages.Render(residue));
        }

        // Evidence after the sentence: a release that threw names itself in the residue
        // above, and this is the part only the exception knows.
        if (release.FailureDetail.Length > 0)
        {
            Console.Error.WriteLine(release.FailureDetail);
        }

        if (!cleared.Succeeded)
        {
            // The specific reason first, because it is the one that can name a guard
            // refusal rather than an input output failure.
            Console.Error.WriteLine(Messages.Render(cleared.MessageKey ?? string.Empty));

            // 🔴 THEN THE NUMBER, WHICH WAS MEASURED AND THROWN AWAY UNTIL 2026-09-06.
            // WriteOutcome has carried the delivered code since it was written and the
            // report printed layoutCleared: false and nothing else, so a run that failed
            // here said THAT it failed and never WHY. Diagnosing OBS-49 cost six failed
            // runs of two minutes each for want of this line.
            Console.Error.WriteLine(Messages.Render(
                Messages.LayoutClearFailed, cleared.DeliveredErrorCode));

            return cleared.ExitCode;
        }

        // A release that did not release ends the run as a failure. Reporting success
        // here would be the tool leaving a device behind and saying it did not.
        if (!released.Succeeded)
        {
            return released.ExitCode;
        }

        Console.Error.WriteLine(Messages.Render(Messages.DeviceCreatedAndReleased));

        // 🔴 A FAULT THAT WAS ARMED AND DID NOTHING ENDS THE RUN AS PROVING NOTHING.
        // The device was created and released correctly, so every other check passes -
        // and reporting success here would be the tool saying it injected a fault on
        // the strength of having asked for one. That is the exact failure the walking
        // skeleton was built to make impossible.
        // The verdict lives in the core, where it can be exercised without a device.
        // It answers "asked and not proven", never "armed and not proven" - a run
        // refused before arming has proved just as little.
        ExitCode faultVerdict = proof.Verdict;
        if (faultVerdict != ExitCode.Ok)
        {
            NarrateTheProof(proof);
            return faultVerdict;
        }

        NarrateTheProof(proof);
        return ExitCode.Ok;
    }

    /// <summary>Says what this proof showed, in the words its shape of evidence earns.</summary>
    /// <remarks>
    /// 🔴 THE CHOICE ITSELF LIVES IN THE CORE, and this only renders it. It used to be
    /// two conditions here, and on 2026-09-07 a run on the measurement machine printed
    /// about a proven latency that "the same write that succeeded before the injection
    /// was refused after it, with error code 0" - nothing was refused. The condition
    /// asked whether the proof rested on reading the medium back, which separated the two
    /// faults that existed and answered the wrong half for the third.
    ///
    /// A sentence reachable only after a real device exists is a sentence nothing guards,
    /// so the decision moved somewhere a test can ask it without one.
    ///
    /// Every argument for every shape is passed, because rendering ignores the ones a
    /// given sentence does not name. The alternative is a switch here, which is the copy
    /// of the decision this method exists to remove.
    /// </remarks>
    private static void NarrateTheProof(FaultProof proof)
    {
        if (ProofNarrationKeys.KeyFor(proof) is not { } key)
        {
            return;
        }

        Console.Error.WriteLine(Messages.Render(
            key,
            proof.FaultName ?? "-",
            proof.DeliveredErrorCode,
            proof.DifferingBytes,
            proof.ProofOffset,
            proof.ProofLength,
            proof.DelayedOperations,
            proof.UnflushedBytes,
            proof.FlushedBytes,
            proof.FlushRequests));
    }

    /// <summary>What the run learned about starting the application under test.</summary>
    /// <remarks>
    /// Four states rather than a boolean and a number, for the reason architecture 14c
    /// gives: "was not asked for", "was refused", "could not start" and "ran and ended
    /// with 3" are four different things a report has to keep apart. A boolean pair would
    /// let a run that never asked look like a run that asked and got nothing.
    ///
    /// 🔴 STOP IS A FIELD OF ITS OWN BECAUSE IT ANSWERS A DIFFERENT QUESTION. It is the
    /// code the run has to end with, and a run can be told to end AFTER the application
    /// has finished - a device that would not go away is only found then. The application
    /// still ran in that run, so what is known about it stays and only the stop is added.
    /// Replacing the whole step reported a program that had done its job as one that never
    /// started, which hands whoever reads the report the opposite cause - OBS-74.
    /// </remarks>
    private readonly record struct LaunchStep(
        bool Requested, bool Performed, int? ApplicationExitCode, ExitCode? Stop, bool EndedByInterruption = false)
    {
        /// <summary>Nobody named a profile, so nothing about launching arises.</summary>
        public static LaunchStep NotRequested => new(false, false, null, null);

        /// <summary>Asked for, never performed, and the run has to end here instead.</summary>
        /// <remarks>
        /// Only for a launch that did not happen. A stop found after the application ran
        /// goes onto the step the run already has, never in place of it.
        /// </remarks>
        public static LaunchStep StoppedAt(ExitCode code) => new(true, false, null, code);

        /// <summary>The application started and ended with its own code.</summary>
        public static LaunchStep Ran(int applicationExitCode) =>
            new(true, true, applicationExitCode, null);

        /// <summary>The run was interrupted, so the application was ended or never started.</summary>
        /// <remarks>
        /// What is known stays: whether it started and the code its ended process left.
        /// The stop is the interruption's, decided in the core - ADR-57.
        /// </remarks>
        public static LaunchStep Interrupted(bool performed, int? applicationExitCode, ExitCode stop) =>
            new(true, performed, applicationExitCode, stop, EndedByInterruption: true);
    }

    /// <summary>What the run did with a device while the application was alive.</summary>
    /// <remarks>
    /// Every number in here is read BEFORE the release, and that ordering is a measured
    /// lesson rather than a preference: releasing tears the target down, after which the
    /// counters answer zero - which is the same answer as "the application never touched
    /// the device". The one thing a report must never confuse with the other.
    /// </remarks>
    private readonly record struct DeviceHold(
        bool Requested,
        string DeviceId,
        bool Created,
        string? FaultName,
        bool FaultArmed,
        bool FaultTookEffect,
        long RefusedOperations,
        long ServedOperations,
        long AlteredBytes,

        /// <summary>Whether the system says the medium this run held is read only.</summary>
        /// <remarks>
        /// 🔴 IT IS THE EVIDENCE FOR write-protect AND NOTHING ELSE CARRIES IT. That
        /// fault refuses nothing at the device and alters nothing, because Windows turns
        /// a write to a read only disk away before any command is sent - so a report
        /// showing faultTookEffect true beside three counters at zero would be asserting
        /// something with nothing behind it, which is the silence inviolable rule 1
        /// forbids.
        /// </remarks>
        bool MediumReportedProtected,

        /// <summary>How many operations an armed delay held back before serving them.</summary>
        /// <remarks>
        /// 🔴 THE EVIDENCE FOR latency, AND THE FOURTH FAULT IN A ROW TO NEED ITS OWN.
        /// That fault refuses nothing, alters nothing and protects nothing, so every
        /// number above it stays where an untouched device leaves it - a report resting
        /// on any of them would show faultTookEffect true beside four zeroes, which is
        /// the shape this record already refused once for write-protect.
        ///
        /// A COUNT, NEVER A DURATION. Elapsed time is what a person wants and it is also
        /// what would make the report depend on the machine that produced it, which D24
        /// forbids. The delay asked for is in the scenario beside this count, and the two
        /// together say what a duration would have said.
        /// </remarks>
        long DelayedOperations,

        /// <summary>How many operations a frequency modifier judged, and how many it struck.</summary>
        /// <remarks>
        /// 🔴 A PAIR, BECAUSE A STRIKE COUNT ALONE CANNOT BE READ. `frequency: { oneIn: 5 }`
        /// claims a rate, and a rate needs a denominator: twelve refusals says a fault
        /// fired, twelve of sixty one says it fired as often as it was asked to. A run
        /// whose strikes are nowhere near a fifth of its candidates ran something other
        /// than what its file describes, and nothing else in this record would show it.
        ///
        /// ⚠️ ZERO AND ZERO WHEN NO STEP CARRIED A MODIFIER - an answer, not a gap. They
        /// are named after the modifier so that zero beside twelve refusals reads as
        /// "nothing was thinned out" instead of as a counter that failed.
        /// </remarks>
        long FrequencyCandidates,
        long FrequencyStrikes,

        /// <summary>
        /// Bytes the device acknowledged that the medium does not hold, and the two
        /// numbers that make that one readable.
        /// </summary>
        /// <remarks>
        /// 🔴 THE EVIDENCE FOR unflushed-write-cache, THE FIFTH FAULT IN A ROW TO NEED
        /// ITS OWN. Every counter above stays where an untouched device leaves it: the
        /// fault refuses nothing, alters nothing, protects nothing and delays nothing.
        /// It acknowledges writes and does not keep them.
        ///
        /// ⚠️ THREE NUMBERS, BECAUSE ONE INVITES THE WRONG READING TWICE OVER. Zero
        /// unflushed bytes beside a proven fault is an application that flushed
        /// everything - the run this fault exists to distinguish - and only
        /// FlushedBytes says so. Zero flush requests beside unflushed bytes says nobody
        /// ever asked the medium to keep anything, which is the sentence the verdict
        /// catalogue wants said; measured 2026-09-22, Windows sends a flush request
        /// only when an application asks, so during a run this count is theirs.
        ///
        /// Read one line before the release, which drops the cache - the port's
        /// definition (held plus dropped) is what makes that the right moment.
        /// </remarks>
        long UnflushedBytes,
        long FlushedBytes,
        long FlushRequests,

        /// <summary>How many bytes the medium accepted over the whole run.</summary>
        /// <remarks>
        /// 🔴 THE NUMBER THAT EXPLAINS A STEP THAT DID NOT FIRE, which is why it is here
        /// rather than only in the executor. A timeline step keyed to bytesWritten either
        /// happened or it did not, and "it did not" is useless on its own - the person
        /// needs to see how far the application actually got, because the answer is
        /// usually that they asked for more bytes than their application writes.
        ///
        /// ⚠️ NOT WHAT THE APPLICATION WROTE - ADR-47. On exFAT the medium takes 17408
        /// bytes more per file than the application asked for, whatever the file's size.
        /// </remarks>
        long MediumBytesWritten,

        /// <summary>How many switches the timeline scheduled, and how many happened.</summary>
        /// <remarks>
        /// 🔴 BOTH NUMBERS, BECAUSE EITHER ALONE INVITES THE WRONG READING. "Two
        /// scheduled" says nothing about the run; "one fired" reads like completeness
        /// until you know three were asked for. The pair is what says a run was cut short
        /// by an application that stopped writing - the most likely thing to happen with
        /// a threshold nobody calibrated.
        /// </remarks>
        int ScheduledSwitches,
        int FiredSwitches,

        /// <summary>The medium byte count at which each scheduled switch happened.</summary>
        /// <remarks>
        /// 🔴 THE PAIR OF COUNTS ABOVE CANNOT SHOW WHAT THIS DOES - ADR-51. "One of three
        /// fired" says how much of the experiment ran; this says WHERE, and the two
        /// numbers a reader wants to compare are the threshold they wrote and the count
        /// they got. They never match: a command is known to have crossed a threshold only
        /// once it has been served, so the switch lands past it by at least that payload -
        /// measured at 11 to 18 KB.
        ///
        /// ⚠️ FOR write-protect UNDER A TRIGGER THE GAP IS MUCH LARGER AND IS THE POINT.
        /// Its second half is a system call that runs while the medium keeps accepting
        /// bytes, so the distance between the threshold and this count is the only visible
        /// price of deferring it. Hiding that would leave ADR-49's own reopening condition
        /// with no number to stand on.
        /// </remarks>
        IReadOnlyList<long> FiredAtBytes,

        /// <summary>What each timeline step did while it held, and why it did or did not take effect.</summary>
        /// <remarks>
        /// 🔴 THE SOURCE OF faultsInjected - ADR-59. One entry per timeline step, refused ones
        /// included, each judged on the counters of its own period. Until W14 the run carried
        /// one boolean about the last step instead, and every timeline with more than one step
        /// ended with code 12 (OBS-79).
        /// </remarks>
        IReadOnlyList<FaultStepEvidence> Steps,

        char? DriveLetter,
        bool Released,

        /// <summary>
        /// What this run can show about the fault, in the shape judging reads.
        /// </summary>
        /// <remarks>
        /// Carried whole rather than unpacked into the fields above, because the
        /// verdict rules ask it questions the report does not - above all HOW the
        /// medium was read, which architecture 5b makes the thing that decides between
        /// a verdict and a refusal to give one.
        /// </remarks>
        FaultProof Proof)
    {
        /// <summary>No device was asked for, so none was created and none is owed.</summary>
        public static DeviceHold None =>
            new(false, string.Empty, false, null, false, false, 0, 0, 0, false, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], [],
                null, false, FaultProof.NothingAsked());

        /// <summary>How many timeline steps took effect on the device.</summary>
        public int FaultsInjected => Steps.Count(step => step.TookEffect);
    }

    /// <summary>A profile that may be started, or the code to end the run with.</summary>
    private readonly record struct LaunchPlan(LaunchProfile? Profile, ExitCode? Stop);

    /// <summary>
    /// Creates the device the scenario describes, holds it while the application runs,
    /// and releases it.
    /// </summary>
    /// <remarks>
    /// 🔴 THE DEVICE LIVES EXACTLY AS LONG AS THE APPLICATION, which is the whole shape
    /// of this command and the reason the two are in one function. A device created and
    /// released around nothing tests nothing, and a device left attached after the
    /// application has gone is the tool breaking its own first rule with an artifact
    /// rather than with a sentence.
    ///
    /// 🔴 EVERY WAY OUT AFTER CREATION RELEASES THE DEVICE, AND SINCE W11 THAT IS A
    /// MECHANISM. Everything that can go wrong AS A VALUE after the device exists - the
    /// layout, the fault, the application - is carried in that value and answered after
    /// the release. Until 2026-10-26 this paragraph said that was "enforced by the shape",
    /// which was true of returns and false of everything else: an exception, Ctrl+C and a
    /// failure on another thread all left without releasing (measured, OBS-40 named the
    /// overstatement and OBS-76 the repair). Now a SingleRelease and a `finally` hold the
    /// lifetime, the last resort covers other threads, and an interruption ends the
    /// application and comes back here to release - ADR-57.
    ///
    /// Consent was settled before this was called. A refused launch therefore costs
    /// nothing: no device is created, no session is opened, and there is nothing to
    /// clean up after a person has said no.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    /// <param name="seed">
    /// The scenario's seed, passed as a number rather than as the meta section it came
    /// from. This method makes no other use of meta, and handing it the whole section
    /// would let a later edit reach for the name or the description from a place whose
    /// job is holding a device.
    /// </param>
    private static (DeviceHold Hold, LaunchStep Launch) HoldADeviceAndRun(
        LaunchProfile profile,
        DeviceProperties device,
        IReadOnlyList<TimelineStep> timeline,
        long seed)
    {
        // Refused before anything is started, and it names every missing property at
        // once rather than one per run.
        if (device.MissingForCreation.Count > 0)
        {
            Console.Error.WriteLine(Messages.Render(
                AdapterMessageKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
            return (DeviceHold.None, LaunchStep.StoppedAt(ExitCode.Data));
        }

        // 🔴 BUILT BEFORE THE DEVICE EXISTS - W10. A pure function of the document, and until
        // 2026-10-26 it ran after creation: a timeline the reader let through out of order made
        // FaultSchedule.Of throw with a device attached and nothing left to release it. The
        // reader no longer lets one through, and this order means a schedule that cannot be
        // built never costs a device either way.
        //
        // 🔴 EVERY CARRIABLE STEP, NOT THE FIRST ONE. Until 2026-09-07 only one fault could be
        // armed and it was armed at once, because `start: true` was the only trigger there was.
        // The timeline travels on beside the schedule so the report can name each step, since a
        // schedule deliberately carries no names (ADR-48) - FaultStepEvidence pairs the two.
        //
        // 🔴 THE SEED GOES IN HERE AND NOWHERE ELSE. Every draw a run makes is a function
        // of it, and this is the one line that turns a scenario's seed into the numbers
        // the device is handed - so nothing below this point can make a random decision
        // that a rerun would not repeat. Meta is mandatory (ADR-52), so the seed is
        // always there to give.
        FaultSchedule schedule = Timeline.ScheduleFor(timeline, seed);

        // 🔴 REFUSED ONCE A REQUEST TO END HAS ARRIVED - ADR-57, the same gate the create
        // command has. The handler is ending the process because nothing exists yet.
        if (!Interruption.TryEnter(RunPhase.CreatingDevice))
        {
            return (DeviceHold.None,
                LaunchStep.StoppedAt(Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted)));
        }

        var runId = new RunId(Guid.NewGuid());
        using var executor = new IscsiDeviceExecutor();

        CreateOutcome created = executor.Create(device);

        ReportLeftovers(created, executor);

        if (!created.Succeeded)
        {
            // 🔴 THE ARGUMENT IS PASSED HERE TOO, and it was missing until 2026-09-03.
            // The sibling call in the create command passes it for the same key. One of
            // the sentences behind these keys names the properties a scenario left out,
            // so the version without an argument printed "The scenario does not say: {0}."
            // Unreachable today - the caller checks for missing properties earlier - and
            // this project has measured enough latent defects of exactly this shape to
            // stop treating unreachable as harmless.
            Console.Error.WriteLine(Messages.Render(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            ReportCreationEvidence(executor);
            return (DeviceHold.None, LaunchStep.StoppedAt(created.ExitCode));
        }

        // The claim is minted HERE, from what the system reported, and the guard is built
        // around it. Everything below this line is checked against it.
        var claim = new DeviceClaim(runId, created.Device);
        var guarded = new GuardedDeviceExecutor(executor, runId, [claim]);

        // 🔴 FROM HERE THE DEVICE EXISTS, AND IT IS RELEASED ON EVERY WAY OUT - W11. The
        // ordinary path releases inside UseTheDevice. An exception releases in the
        // `finally` before Main reports it. A failure on another thread releases through
        // the last resort. All three go through one SingleRelease, so whichever comes
        // second waits for the first and nothing is torn down twice.
        var release = new SingleRelease(() => guarded.Release(created.Device));
        LastResort.Register(() => SentencesAbout(release));

        try
        {
            return UseTheDevice(
                profile, device, timeline, schedule, executor, created, guarded, release);
        }
        finally
        {
            ReleaseIfStillHeld(release);
        }
    }

    /// <summary>
    /// Lays the held device out, arms it, runs the application, reads what happened and
    /// releases the device.
    /// </summary>
    /// <remarks>
    /// The body HoldADeviceAndRun had until W11, split off so that the lifetime around it -
    /// the single release and the `finally` - reads as one screen rather than wrapping three
    /// hundred lines in a block.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static (DeviceHold Hold, LaunchStep Launch) UseTheDevice(
        LaunchProfile profile,
        DeviceProperties device,
        IReadOnlyList<TimelineStep> timeline,
        FaultSchedule schedule,
        IscsiDeviceExecutor executor,
        CreateOutcome created,
        GuardedDeviceExecutor guarded,
        SingleRelease release)
    {
        LaunchStep launch;

        // 🔴 REFUSED WHEN A REQUEST ARRIVED WHILE THE DEVICE WAS BEING CREATED - ADR-57.
        // Creation could not be stopped halfway, so it finished; now nothing is laid out,
        // armed or started, and the run goes straight to the release below with the
        // interruption as its stop.
        if (!Interruption.TryEnter(RunPhase.HoldingDevice))
        {
            launch = LaunchStep.StoppedAt(Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }
        else
        {
            WriteOutcome cleared = ClearLayout(guarded, created.Device, device);

            // 🔴 A SCHEDULE THAT WOULD NOT ARM STOPS THE RUN BEFORE THE APPLICATION - B04. Until
            // W15 the refusal was printed and the application started anyway, to be watched
            // against a device the scenario had not made. The run proved nothing and ended 12,
            // and a schedule refused halfway - write-protect failing at load after the rest
            // was loaded - left its other steps biting an application whose report said
            // nothing was armed. The code is the refusal's own: 12 for a fault that cannot be
            // carried out here, as the create command answers it, 20 for the guard.
            ExitCode? armingRefused = null;

            if (cleared.Succeeded && !schedule.IsEmpty)
            {
                InjectOutcome injected = guarded.ArmSchedule(created.Device, schedule);

                if (!injected.Armed)
                {
                    Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
                    armingRefused = injected.ExitCode;
                }
            }

            if (!cleared.Succeeded)
            {
                Console.Error.WriteLine(Messages.Render(cleared.MessageKey ?? string.Empty));
                launch = LaunchStep.StoppedAt(cleared.ExitCode);
            }
            else if (armingRefused is { } refused)
            {
                Console.Error.WriteLine(Messages.Render(RunMessageKeys.ApplicationNotStartedArmingFailed));
                launch = LaunchStep.StoppedAt(refused);
            }
            else
            {
                // 🔴 THE DEVICE IS NOW ALIVE AND ARMED. From here to the release, nothing returns.
                Console.Error.WriteLine(Messages.Render(
                    Messages.DeviceHeldForApplication, created.Device.Value));

                launch = StartTheApplication(profile);
            }
        }

        // 🔴 THE EVIDENCE CLOSES HERE, IN ONE CALL - ADR-59, R09. The application has ended, so
        // from now on the device serves only the system: lazy writes, encryption, the dismount.
        // The call stops the schedule, so none of that can switch a step, and copies every
        // number the report needs in the same moment. Until W14 they were read one by one and
        // the switch positions came from a live array, so a switch landing between the line
        // that counted them and the line that printed them made the report disagree with
        // itself.
        //
        // ⚠️ STILL BEFORE THE RELEASE, for the reason this line has always given: afterwards
        // there is no target left to ask and every number answers zero, which reads as an
        // application that never came near the device. The release drops the write back
        // cache, and the port counts held plus dropped so that this read is the truth about
        // the whole run (OBS-62 was the same mistake made in a call argument).
        ClosedEvidence closed = guarded.CloseEvidence();
        FaultCounters counters = closed.Counters;

        // 🔴 EVERY STEP JUDGED ON ITS OWN PERIOD - ADR-59. faultsInjected counts the steps that
        // took effect, so a timeline whose every step worked is no longer reported as a fault
        // that was not injected (R08, OBS-79).
        IReadOnlyList<FaultStepEvidence> steps = FaultStepEvidence.Judge(timeline, closed);

        // 🔴 ARMED MEANS A SWITCH ACTUALLY HAPPENED, NOT THAT ONE WAS ACCEPTED. Reporting
        // acceptance under this name would say the device was made faulty whenever the
        // scenario asked, including on every run whose thresholds the application never
        // reached - and inviolable rule 1 puts that squarely on the wrong side.
        int fired = closed.FiredAtBytes.Count(at => at >= 0);
        bool armed = fired > 0;

        // The step that was last in force, so the report names the fault the device was
        // actually behaving as. Null when nothing fired, which is not the same as no fault
        // having been asked for - ScheduledSwitches says which of those it was.
        FaultStepEvidence? lastFired = steps.LastOrDefault(step => step.FiredAtBytes is not null);

        // 🔴 WHAT STOPPED A SWITCH THAT OWED A SYSTEM CALL. Arming answered long before this,
        // so a switch that failed at its threshold has no return value left to travel on, and
        // silence here would leave a step that never fired with no reason anywhere.
        string? deferredProblem = closed.DeferredArmingProblem;

        // The letter goes with the partition when the device is released, so this is the
        // last moment it can be asked for. It is the field the application was pointed
        // at, which makes it the one a report may least afford to guess.
        char? driveLetter = executor.AssignedDriveLetter;

        _ = Interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = release.Release();

        foreach (string residue in released.ResidueMessageKeys)
        {
            Console.Error.WriteLine(Messages.Render(residue));
        }

        // Evidence after the sentence: a release that threw names itself in the residue
        // above, and this is the part only the exception knows.
        if (release.FailureDetail.Length > 0)
        {
            Console.Error.WriteLine(release.FailureDetail);
        }

        if (deferredProblem is not null)
        {
            Console.Error.WriteLine(Messages.Render(deferredProblem));
        }

        // 🔴 WHICH EVIDENCE COUNTS DEPENDS ON THE FAULT, and the core answered it per step:
        // silent-corruption refuses nothing by definition, so a run watching refusals would
        // report the most thorough corruption imaginable as a fault that never fired.
        //
        // ⚠️ THE LAST STEP'S OWN PERIOD, NOT THE WHOLE RUN. Until W14 this asked the last step
        // about the run's counters, so a step of the same kind as an earlier one inherited its
        // refusals (ADR-59). The report's device wide counters below stay what they always
        // were - the whole run - and faultSteps carries each step's own.
        bool tookEffect = lastFired?.TookEffect ?? false;
        FaultCounters lastPeriod = lastFired?.Counters ?? default;

        var hold = new DeviceHold(
            Requested: true,
            created.Device.Value,
            Created: true,
            lastFired?.FaultName,
            armed,
            tookEffect,
            counters.RefusedOperations,
            counters.ServedOperations,
            counters.AlteredBytes,
            closed.MediumReportedProtected,
            counters.DelayedOperations,
            counters.FrequencyCandidates,
            counters.FrequencyStrikes,
            counters.UnflushedBytes,
            counters.FlushedBytes,
            counters.FlushRequests,
            closed.MediumBytesWritten,
            ScheduledSwitches: schedule.Entries.Count,
            FiredSwitches: fired,
            FiredAtBytes: closed.FiredAtBytes,
            steps,
            driveLetter,
            released.Succeeded,

            // 🔴 THE ROUTE IS Missing, AND THAT IS THE HONEST ANSWER RATHER THAN A
            // PLACEHOLDER. This command arms a fault, hands the device to somebody
            // else's application and reads counters afterwards - it never reads the
            // medium back. data-integrity therefore reports blocked with "no verifying
            // read", which is exactly what happened. Writing NotNeeded here would claim
            // no read was owed, and for a rule that judges whatever the medium holds
            // one always is.
            new FaultProof(
                lastFired?.FaultName,

                // ⚠️ ASKED, NOT FIRED. A scenario naming a fault the device never reached
                // still ASKED for one, and a verdict engine told otherwise would judge the
                // run as though the file had been empty.
                AnyFaultRequested: timeline.Any(step => step.IsCarriable),
                armed,
                tookEffect,
                lastPeriod.RefusedOperations,
                DeliveredErrorCode: 0,
                ReadPath.Missing,
                DifferingBytes: 0,
                ProofOffset: 0,
                ProofLength: 0,

                // 🔴 THE ONE PLACE THAT HAS TO ASK, because this path never chose an
                // instrument. It arms a fault, hands the device to somebody else's
                // application and reads counters afterwards - so the shape of the
                // evidence follows from the fault rather than from what we did.
                lastFired is { } shape ? FaultProof.EvidenceFor(shape.Kind) : ProofEvidence.None,
                lastPeriod.DelayedOperations,
                lastPeriod.UnflushedBytes,
                lastPeriod.FlushedBytes,
                lastPeriod.FlushRequests));

        if (!released.Succeeded)
        {
            // A release that did not release ends the run as a failure, and its code wins
            // over whatever the application did. Reporting a successful run here would be
            // the tool leaving a device on somebody's machine and saying it did not.
            //
            // ⚠️ THE CODE WINS, THE FACTS STAY. Only the stop is replaced: whether the
            // application ran and how it ended are still true after a failed release.
            // Until 2026-10-15 this line threw both away, so a report said "not launched"
            // about a program that had done its whole job (OBS-74).
            //
            // 🔴 NOTHING TESTS THIS LINE, named rather than left as a gap. Reaching it
            // takes a real device (ADR-33) and a release that fails, and the second
            // cannot be provoked on demand. The guard arrives when the run moves out of
            // this file into the layer architecture 1a reserves for it, where a fake
            // executor can be handed in.
            return (hold, launch with { Stop = released.ExitCode });
        }

        Console.Error.WriteLine(Messages.Render(Messages.DeviceCreatedAndReleased));

        // Said only when the device really was served nothing. It is the difference
        // between "the fault did not bite" and "the application never opened this
        // device", and those two send a person to opposite repairs.
        if (counters.ServedOperations == 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceNeverUsedByApplication));
        }

        return (hold, launch);
    }

    /// <summary>
    /// Reads the launch profile the user named, shows it, and asks whether it may run.
    /// </summary>
    /// <remarks>
    /// 🔴 THREE STEPS IN ONE FUNCTION AND THE ORDER IS THE POINT: show the command in
    /// three forms, settle consent, only then start. ADR-30 fixed that ordering for the
    /// same reason K7 puts masking before the generator it protects, and keeping the
    /// three in one place is what stops a fourth way of starting something appearing
    /// beside them later.
    ///
    /// ⚠️ THE PROFILE IS ONLY EVER READ BECAUSE THE USER NAMED IT (ADR-31). Nothing here
    /// looks beside the scenario, and nothing reads consent out of the profile: an
    /// artifact that could carry its own permission would be consenting on behalf of the
    /// person it was downloaded by.
    ///
    /// The profile goes through the same intake as a scenario. It is a local file and the
    /// trust model is one person's own machine, but ADR-30 settled that local is not
    /// trusted: this tool runs elevated, and any unprivileged process can write a file.
    ///
    /// 🔴 IT STOPS AT CONSENT AND STARTS NOTHING, and the split is the reason a refusal
    /// costs nothing. Everything expensive and everything that touches the machine -
    /// creating a device, opening an iSCSI session, arming a fault - happens after this
    /// returns, so a person who says no leaves a machine in the state they found it.
    /// </remarks>
    private static LaunchPlan PrepareLaunch(string path, bool consentGivenInAdvance)
    {
        ScenarioLoadResult loaded = LaunchProfileFile.Load(path);

        if (loaded.Document is not { } document)
        {
            // One sentence naming the file, rather than the scenario wording. A message
            // saying "scenario file not found" about a launch profile sends the reader
            // to the wrong file, and they would go.
            Console.Error.WriteLine(Messages.Render(Messages.LaunchProfileNotUsable, path));
            return new LaunchPlan(null, loaded.Failure == ScenarioLoadFailure.Refused
                ? ExitCode.InputRefused
                : ExitCode.Config);
        }

        // 🔴 ASKED BEFORE THE PROFILE IS READ - ADR-60. Read, a field of the wrong node kind is
        // simply absent, and the command shown for consent would be one the file does not
        // describe: no working directory, no arguments, an argument missing from the middle.
        // The field name comes from this tool's own list, so it is safe to print as it is.
        if (LaunchProfileReading.FieldOfTheWrongNodeKind(document) is { } wrongKind)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.LaunchProfileFieldOfTheWrongNodeKind, path, wrongKind));
            return new LaunchPlan(null, ExitCode.Config);
        }

        LaunchProfile profile = LaunchProfileReading.From(document);

        if (!profile.CanStartAnything)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchProfileIncomplete, path));
            return new LaunchPlan(null, ExitCode.Config);
        }

        // 🔴 ADR-61, AND BEFORE THE COMMAND IS SHOWN. A screen showing "app.exe" asks a person
        // to approve a file that Windows has not chosen yet, so there is nothing true to show.
        if (profile.NotWrittenInFull.Count > 0)
        {
            ReportNotWrittenInFull(path, profile);
            return new LaunchPlan(null, ExitCode.Config);
        }

        ShowTheCommand(profile);

        return Agreed(consentGivenInAdvance)
            ? new LaunchPlan(profile, null)
            : new LaunchPlan(null, ExitCode.LaunchRefused);
    }

    /// <summary>Starts the application and waits for it, reporting how it ended.</summary>
    /// <remarks>
    /// Called only once the command has been shown and consent settled, and only once
    /// the device it is meant to exercise exists. Nothing here asks permission - a second
    /// copy of that decision, in the one place no test can reach without starting a
    /// program, is exactly how a gate stops being one.
    /// </remarks>
    private static LaunchStep StartTheApplication(LaunchProfile profile)
    {
        Console.Error.WriteLine(Messages.Render(Messages.LaunchStarting));

        // The launcher writes the application's own output to the DIAGNOSTIC channel.
        // Letting it inherit ours would put a child process's words in the middle of the
        // machine report, and the report is what somebody's pipeline parses.
        IApplicationLauncher launcher = new ProcessLauncher(Console.Error);

        // 🔴 THE INTERRUPTION'S TOKEN, SO THAT Ctrl+C ENDS THE APPLICATION - ADR-57. A
        // console application gets the same Ctrl+C from the console it shares with us, a
        // program with a window gets nothing, and the run cannot release a device the
        // application is still writing to.
        LaunchOutcome outcome = launcher.StartAndWait(profile, Interruption.StopRequested);

        if (outcome.WasInterrupted)
        {
            // The code goes into the sentence, because the report that also carries it is
            // on the other channel and a person reading this one would otherwise be told
            // about a number they never see.
            Console.Error.WriteLine(outcome.ApplicationExitCode is { } endedWith
                ? Messages.Render(outcome.MessageKey ?? string.Empty, endedWith)
                : Messages.Render(outcome.MessageKey ?? string.Empty));
            ReportOutputNotRelayed(outcome);
            return LaunchStep.Interrupted(
                outcome.Started,
                outcome.ApplicationExitCode,
                Interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }

        if (!outcome.Started || outcome.ApplicationExitCode is not { } applicationCode)
        {
            Console.Error.WriteLine(Messages.Render(outcome.MessageKey ?? string.Empty));

            // Evidence after the sentence, never instead of it. "Cannot find the file"
            // and "access is denied" send a person to two different repairs, and only
            // the system knows which one happened.
            if (outcome.Detail.Length > 0)
            {
                Console.Error.WriteLine(outcome.Detail);
            }

            return LaunchStep.StoppedAt(outcome.FailureExitCode);
        }

        Console.Error.WriteLine(Messages.Render(Messages.LaunchApplicationEnded, applicationCode));
        ReportOutputNotRelayed(outcome);
        return LaunchStep.Ran(applicationCode);
    }

    /// <summary>Says that some of the application's output never reached the person.</summary>
    /// <remarks>
    /// R05. The launcher stopped relaying rather than let a failing write end the process
    /// from a reader thread, and the evidence it could not pass on is named here once.
    /// Written through the guarded path, because the channel that failed may be this one.
    /// </remarks>
    private static void ReportOutputNotRelayed(LaunchOutcome outcome)
    {
        if (outcome.OutputNotRelayed.Length > 0)
        {
            TryWriteLine(Messages.Render(LaunchMessageKeys.OutputNotRelayed, outcome.OutputNotRelayed));
        }
    }

    /// <summary>Names every profile field that ADR-61 refuses, with the value it holds.</summary>
    /// <remarks>
    /// The value is quoted from a file, so it goes out in its safe form, and a value carrying
    /// hidden characters is spelled out on a line of its own - the S03 treatment.
    ///
    /// The switch throws rather than falling through: a field added to the check and given
    /// no sentence here would otherwise be refused without saying why.
    /// </remarks>
    private static void ReportNotWrittenInFull(string path, LaunchProfile profile)
    {
        foreach (string field in profile.NotWrittenInFull)
        {
            (string key, string? value) = field switch
            {
                ProfileFields.Executable => (Messages.LaunchProfileProgramNotInFull, profile.Executable),
                ProfileFields.WorkingDirectory =>
                    (Messages.LaunchProfileWorkingDirectoryNotInFull, profile.WorkingDirectory),
                _ => throw new InvalidOperationException(
                    "A launch profile field was refused with no sentence to explain it: " + field),
            };

            Console.Error.WriteLine(Messages.Render(key, path, VerbatimDisplay.Of(value).Source));

            if (VerbatimDisplay.LooksHostile(value))
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.ScenarioValueLooksHostile, field, VerbatimDisplay.Of(value).Revealed));
            }
        }
    }

    /// <summary>Shows every part of the command on its own, in three forms, before anything runs.</summary>
    /// <remarks>
    /// 🔴 S02 - ONE PART AT A TIME, NEVER ONE LINE. A line joined with spaces showed the
    /// profile ["a b"] and the profile ["a", "b"] identically, and no form of a joined line,
    /// the byte form included, can bring back a boundary lost before it. So the program,
    /// each argument by number and the working directory are each a value of their own, and
    /// what the screen says is exactly what LaunchRequest hands to the system: the same
    /// values, in the same order, with nothing in between (D19 point 3, ADR-30).
    ///
    /// A working directory the profile does not name is said out loud, because then the
    /// application starts in whatever directory this tool was started from - measured, and
    /// that is a choice the person should see rather than infer.
    /// </remarks>
    private static void ShowTheCommand(LaunchProfile profile)
    {
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandHeading));

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandProgram));
        ShowInThreeForms(profile.Executable);

        int count = profile.Arguments.Count;

        if (count == 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandNoArguments));
        }

        for (int index = 0; index < count; index++)
        {
            string argument = profile.Arguments[index];

            // An empty argument is a real one - the program receives it - and three empty
            // forms under a plain heading would read like a fault in this screen.
            Console.Error.WriteLine(Messages.Render(
                argument.Length == 0 ? Messages.LaunchCommandArgumentEmpty : Messages.LaunchCommandArgument,
                index + 1,
                count));
            ShowInThreeForms(argument);
        }

        if (profile.NamesAWorkingDirectory)
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandWorkingDirectory));
            ShowInThreeForms(profile.WorkingDirectory);
        }
        else
        {
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandNoWorkingDirectory));
        }

        // The working directory counts only when it is shown. A blank one made of tabs is
        // not named, and a warning about a value nobody can see would send the reader
        // looking for it.
        string?[] parts =
        [
            profile.Executable,
            .. profile.Arguments,
            profile.NamesAWorkingDirectory ? profile.WorkingDirectory : null,
        ];

        if (parts.Any(VerbatimDisplay.LooksHostile))
        {
            // Said out loud rather than left for the reader to notice by comparing three
            // lines. Somebody scanning output is exactly who this is aimed at.
            Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandLooksHostile));
        }
    }

    /// <summary>The three forms of one part of the command, under its heading.</summary>
    private static void ShowInThreeForms(string? value)
    {
        VerbatimDisplay.ThreeForms forms = VerbatimDisplay.Of(value);

        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandSource, forms.Source));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandRevealed, forms.Revealed));
        Console.Error.WriteLine(Messages.Render(Messages.LaunchCommandBytes, forms.Bytes));
    }

    /// <summary>Whether this run may start the program it has just shown.</summary>
    /// <remarks>
    /// The DECISION is in the core and tested there. What is here is the only part that
    /// belongs to a surface: putting the question to somebody and reading what they typed.
    ///
    /// 🔴 THE SWITCH THROWS RATHER THAN FALLING THROUGH. A decision added later and given
    /// no branch would otherwise take the quietest possible route - the default - and the
    /// default here would be either starting a program nobody agreed to or refusing one
    /// somebody did. Both are worse than a crash.
    /// </remarks>
    private static bool Agreed(bool consentGivenInAdvance)
    {
        LaunchConsent.Decision decision = LaunchConsent.For(
            profileGiven: true,
            canAskAPerson: SomebodyCanBeAsked(),
            consentGivenInAdvance);

        switch (decision)
        {
            case LaunchConsent.Decision.AlreadyConsented:
                return true;

            case LaunchConsent.Decision.AskThePerson:
                // Write rather than WriteLine: the answer is typed on the same line as
                // the question, which is what a person expects of a prompt.
                Console.Error.Write(Messages.Render(Messages.LaunchConsentQuestion));

                if (LaunchAnswer.MeansYes(Console.ReadLine()))
                {
                    return true;
                }

                Console.Error.WriteLine(Messages.Render(Messages.LaunchDeclined));
                return false;

            case LaunchConsent.Decision.Refused:
                Console.Error.WriteLine(Messages.Render(Messages.LaunchRefusedNobodyToAsk));
                return false;

            case LaunchConsent.Decision.NothingToLaunch:
            default:
                throw new InvalidOperationException(
                    $"No branch for launch decision {decision} at the point where a "
                    + "profile has already been read.");
        }
    }

    /// <summary>Whether there is a person here who could answer a question.</summary>
    /// <remarks>
    /// 🔴 MEASURED FROM THE CHANNELS, NEVER FROM Environment.UserInteractive. That
    /// property is true in a redirected pipeline as well, so anything relying on it would
    /// print a question nobody can see and then read end of input - which LaunchAnswer
    /// correctly treats as no, but only after having hung a build waiting for it.
    ///
    /// Both channels, and the diagnostic one is not a courtesy: a session where the
    /// question cannot be SEEN is a session where consent cannot be given, even if
    /// something could still be typed into it.
    /// </remarks>
    private static bool SomebodyCanBeAsked() =>
        !Console.IsInputRedirected && !Console.IsErrorRedirected;

    /// <summary>Prints what creating left behind or could not do.</summary>
    /// <remarks>
    /// One copy for the two commands that create a device - the loop stood written out in
    /// both. On a success the removal status follows the notes, because the note about a
    /// letter that would not come off a none device is the one note a number explains (W18).
    /// On a failure <see cref="ReportCreationEvidence"/> prints it with the rest.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ReportLeftovers(CreateOutcome created, IscsiDeviceExecutor executor)
    {
        foreach (string leftover in created.LeftoverMessageKeys)
        {
            Console.Error.WriteLine(Messages.Render(leftover));
        }

        if (created.Succeeded)
        {
            ReportDriveLetterRemovalStatus(executor);
        }
    }

    /// <summary>The status of taking a drive letter away, when it was not a success.</summary>
    /// <remarks>
    /// Zero is a letter that came off as asked, and printing it would be noise beside a run
    /// that did what it said.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ReportDriveLetterRemovalStatus(IscsiDeviceExecutor executor)
    {
        if (executor.LastDriveLetterRemovalStatus is { } removal and not 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DriveLetterRemovalStatusWas, removal));
        }
    }

    /// <summary>Prints what the system itself said about a creation that failed.</summary>
    /// <remarks>
    /// 🔴 EVIDENCE AFTER THE SENTENCE, NEVER INSTEAD OF IT. A failure that says only "it
    /// did not work" cannot be acted on by the person it happened to, and the system's
    /// own words are measured to be misleading on their own - so both are printed, in
    /// that order.
    ///
    /// The drive letter status is a number from the storage provider's documented table.
    /// It is here because of a measurement: a run reported "the storage layer did not
    /// say why" for a status the storage layer HAD given, and the sentence was really
    /// about our own switch not naming it. A number that can be looked up beats a
    /// sentence that quietly blames the wrong party.
    /// </remarks>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ReportCreationEvidence(IscsiDeviceExecutor executor)
    {
        if (!string.IsNullOrWhiteSpace(executor.InitiatorTranscript))
        {
            Console.Error.WriteLine(executor.InitiatorTranscript);
        }

        if (executor.LastDriveLetterStatus is { } status)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DriveLetterStatusWas, status));
        }

        ReportDriveLetterRemovalStatus(executor);

        // The whole exception, stack included, as Main printed it before the executor
        // learned to catch it (W12). Only the stack says which call threw, and a failure
        // nobody expected is the one where that matters most.
        if (executor.CreationFailure is { } failure)
        {
            Console.Error.WriteLine(failure.ToString());
        }
    }

    /// <summary>Says why a device block was refused, in the words that refusal earns.</summary>
    /// <remarks>
    /// 🔴 ONE COPY, AND IT USED TO BE THREE. The same four lines stood in the run, the
    /// preview and the create path, which is exactly the shape this project has already
    /// been bitten by: a message improved in one place and left stale in the other two.
    ///
    /// A refusal can mean two different things and the key decides which sentence tells
    /// the truth. "I do not understand this value" sends a person to what they wrote.
    /// "This field is in the contract and this version does not deliver it" tells them
    /// their file is fine and the tool is behind - and answering the second with the
    /// first sends them hunting for a typo in a correct line.
    /// </remarks>
    private static void ReportDeviceRefusal(DeviceReadResult read)
    {
        // 🔴 BOTH VALUES COME OUT OF SOMEBODY ELSE'S FILE AND BOTH GO TO A TERMINAL.
        // VerbatimDisplay exists for exactly this and was used for exactly one thing -
        // the launch command - while scenarios, which arrive from strangers by design,
        // went through raw. Its own documentation names the risk: a control sequence
        // passed through from somebody else's file can render a refusal as an approval.
        //
        // The safe-to-print form is used rather than the revealed one, because this is a
        // sentence a person reads, not evidence being compared. When the value carries
        // something that could rewrite the line, the reader is told so out loud instead
        // of being left to notice.
        VerbatimDisplay.ThreeForms field = VerbatimDisplay.Of(read.OffendingField);
        VerbatimDisplay.ThreeForms value = VerbatimDisplay.Of(read.OffendingValue);

        Console.Error.WriteLine(Messages.Render(
            read.RefusalMessageKey ?? Messages.DeviceFieldNotUnderstood,
            field.Source,
            value.Source));

        if (VerbatimDisplay.LooksHostile(read.OffendingField)
            || VerbatimDisplay.LooksHostile(read.OffendingValue))
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.ScenarioValueLooksHostile, field.Revealed, value.Revealed));
        }
    }

    /// <summary>Names, step by step, why nothing on the timeline could run.</summary>
    /// <remarks>
    /// Diagnostic channel, never the data channel. The machine report carries counts
    /// a pipeline can act on; this is the sentence a person needs, and mixing them
    /// would put prose where a parser is reading (rule 09 section 7).
    ///
    /// Every reason for every step, rather than the first problem found. A person
    /// fixing one blocker per run learns the next one only after rerunning, and the
    /// signature scenario carries a step that trips three at once.
    /// </remarks>
    /// <summary>
    /// Names every rule the scenario tried to raise that this catalogue does not have, and
    /// every entry that is no rule name at all.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE NEAREST VALID NAME, NOT THE LIST OF NINE. A typo is the commonest cause,
    /// and handing somebody the whole vocabulary makes them do the comparing. Where no
    /// name is close enough the tool says so rather than offering a guess - a wrong hint
    /// sends a person looking for a slip they never made.
    ///
    /// 🔴 THE TYPED NAME GOES THROUGH VerbatimDisplay - S03. It is text from somebody else's
    /// file on its way to a terminal, and until W15 it went raw: a name carrying an escape
    /// sequence could recolour or rewrite the refusal it was quoted in. The safe form is
    /// what is quoted, and a name that carried something hostile is spelled out on a line
    /// of its own, the way ReportDeviceRefusal does it. The nearest name comes from the
    /// catalogue and needs neither.
    /// </remarks>
    private static void ReportRefusedAssertions(AssertionsReading assertions)
    {
        foreach (int position in assertions.EntriesThatAreNotNames)
        {
            Console.Error.WriteLine(Messages.Render(Messages.AssertionEntryIsNotARuleName, position));
        }

        foreach (UnknownRuleName unknown in assertions.Unknown)
        {
            VerbatimDisplay.ThreeForms typed = VerbatimDisplay.Of(unknown.Typed);

            Console.Error.WriteLine(unknown.Nearest is { } nearest
                ? Messages.Render(Messages.UnknownRuleWithSuggestion, typed.Source, nearest)
                : Messages.Render(Messages.UnknownRule, typed.Source));

            if (VerbatimDisplay.LooksHostile(unknown.Typed))
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.ScenarioValueLooksHostile, ScenarioSections.AssertionsField, typed.Revealed));
            }
        }
    }

    /// <summary>
    /// Says which rules could not be judged, one line each, with the reason.
    /// </summary>
    /// <remarks>
    /// 🔴 ON THE DIAGNOSTIC CHANNEL AND BY NAME. The exit code carries one category and
    /// ADR-14 requires the summary to name the rest, or a run with one broken assertion
    /// and six unjudgeable rules reads as fully examined. The machine report carries the
    /// same finding in a form a pipeline can filter.
    ///
    /// Rules with nothing to judge are NOT listed. They are the ordinary case on every
    /// run - most of the catalogue has nothing to say about one injected fault - and
    /// printing them would bury the ones that matter.
    /// </remarks>
    private static void ReportBlockedRules(IReadOnlyList<Verdict> verdicts)
    {
        foreach (Verdict verdict in verdicts)
        {
            if (verdict.Status == VerdictStatus.Blocked)
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.RuleCouldNotBeJudged,
                    verdict.RuleName,
                    Messages.Render(verdict.ReasonKey)));
            }
        }
    }

    private static void ReportTimelineRefusals(IReadOnlyList<TimelineStep> timeline)
    {
        if (timeline.Count == 0)
        {
            return;
        }

        int refused = timeline.Count(step => !step.IsCarriable);
        if (refused == 0)
        {
            return;
        }

        Console.Error.WriteLine(Messages.Render(
            Messages.TimelineStepsRefused, refused, timeline.Count));

        for (int i = 0; i < timeline.Count; i++)
        {
            TimelineStep step = timeline[i];

            // 🔴 THE NAME AS THE SCENARIO SPELLED IT, IN ITS SAFE FORM - S03. Until W15 it went
            // to the terminal raw, and a refused step is exactly where a name nobody checked
            // ends up: one carrying an escape sequence could rewrite the line refusing it.
            VerbatimDisplay.ThreeForms fault = VerbatimDisplay.Of(step.FaultName ?? "-");

            foreach (string reason in step.RefusalKeys)
            {
                // The step's own number, counted from one, because that is how a person
                // reads a list in a file. The fault name is quoted as the SCENARIO
                // spelled it - quoting anything else would send them hunting for a line
                // they never wrote.
                //
                // The two bounds ride along for the one message that names them. Passing
                // them to every refusal is cheaper than a second copy of FaultLimits in a
                // sentence, and string formatting ignores an argument nobody uses.
                Console.Error.WriteLine(Messages.Render(
                    reason,
                    i + 1,
                    fault.Source,
                    FaultLimits.SmallestLatencyDelayMs,
                    FaultLimits.LargestMeasuredLatencyDelayMs));
            }

            // Once per step rather than once per reason - the name is the same on each line.
            if (step.RefusalKeys.Count > 0 && VerbatimDisplay.LooksHostile(step.FaultName))
            {
                Console.Error.WriteLine(Messages.Render(
                    Messages.ScenarioValueLooksHostile, Timeline.ApplyField, fault.Revealed));
            }
        }
    }

    /// <summary>
    /// Arms the fault a scenario asks for and proves it reaches the device.
    /// </summary>
    /// <remarks>
    /// 🔴 TWO FAULTS, TWO INSTRUMENTS, AND THE SECOND ONE IS NOT THE FIRST ONE WITH A
    /// DIFFERENT NAME. write-error is proven by an operation that FAILS: the same write
    /// succeeds before the injection and is refused after it. silent-corruption never
    /// fails at anything - the write is accepted, the read completes, no error is
    /// delivered - so the only thing left to compare is the content, and comparing it
    /// takes a read that reaches the device rather than the system cache (ADR-2).
    ///
    /// What both share is the shape of the evidence: ONE ADDRESS, the same operation
    /// twice, and the injection as the only difference between the two results. A
    /// different address could differ for reasons of its own - past the end, inside a
    /// mounted volume - and then the finding would be about geography.
    /// </remarks>
    internal static FaultProof ProveFaultReachesTheDevice(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        DocumentNode? document,
        bool provingWriteSucceeded)
    {
        if (document is null)
        {
            return FaultProof.NothingAsked();
        }

        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        ReportTimelineRefusals(timeline);

        // A scenario that named steps ASKED for something, even when none of them can
        // run here. Treating that as "no fault requested" is what let a refused run
        // exit 0.
        bool anyAsked = timeline.Count > 0;

        TimelineStep? carriable = timeline.FirstOrDefault(step => step.IsCarriable);
        if (carriable is null)
        {
            return anyAsked
                ? FaultProof.AskedAndFailed(timeline[0].FaultName)
                : FaultProof.NothingAsked();
        }

        // 🔴 THIS COMMAND CAN ONLY PROVE A FAULT ARMED FROM THE START, AND SAYS SO RATHER
        // THAN PROVING NOTHING QUIETLY. Its evidence comes from writes IT performs - a few
        // kilobytes, enough to make a device refuse, delay or lie - and a step keyed to a
        // threshold measured in megabytes will never be reached by them. Nothing is broken
        // in either the fault or the scenario: this instrument cannot see that step, and
        // `vpl run` with a real application is where it fires.
        //
        // ⚠️ THE ALTERNATIVE WAS ARMING IT ANYWAY AND IT IS THE WORSE ONE. The device
        // would become faulty at a moment the scenario did not choose, the proof would
        // succeed, and the report would carry a fault name beside evidence from an
        // experiment nobody described.
        if (carriable.Trigger is { IsAtStart: false })
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultWaitsForAThresholdThisCommandCannotReach,
                carriable.FaultName ?? "-"));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 THE SAME SHAPE AS THE TURN AWAY ABOVE, AND FOR A REASON OF THE SAME KIND.
        // This command proves a fault with a HANDFUL of its own writes - four kilobytes
        // for a delay, one refused operation for a refusal. A fault asked to strike one
        // operation in five may legitimately spare every one of them, and the report
        // would then say the fault was asked for and not proven: a sentence that sends
        // the reader to look for a broken mechanism instead of at their own file.
        //
        // ⚠️ IT IS NOT FLAKINESS, WHICH IS WHY REFUSING IS RIGHT RATHER THAN RETRYING.
        // The draw is a function of the seed and the operation index, so the same
        // scenario misses in exactly the same way every time. A run that always reports a
        // working fault as unproven is worse than one that sometimes does, because
        // nobody ever sees it work.
        //
        // The condition for this refusal to go: a proof that performs enough operations
        // for a strike to be certain, or one that reads the candidate and struck counts
        // the device already keeps. `vpl run` with a real application needs neither,
        // because the application supplies the operations.
        if (!carriable.Frequency.IsAlways)
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultStrikesTooRarelyForThisCommand,
                carriable.FaultName ?? "-"));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // Nothing to write into means nothing to prove with. A formatted device has no
        // cleared range - the volume covers it and Windows refuses raw writes there -
        // so the honest answer is that this device cannot carry the proof, not that the
        // fault failed.
        var ranges = DeviceLayout.RangesToClearAfterPartitioning(
            properties.SizeBytes!.Value, properties.WillCarryAFileSystem);

        // 🔴 TWO CAUSES, TWO SENTENCES, SPLIT 2026-09-06 BY OBS-49. Until then both arms
        // printed one message that explained the second cause only. A run that stopped
        // because the clearing write had failed was told its device has a file system -
        // and the scenario written to prove faults deliberately has none, so the reader
        // was sent to look at the one thing that was certainly not the problem. The
        // sentence was true and it was about the wrong run.
        if (!provingWriteSucceeded)
        {
            Console.Error.WriteLine(Messages.Render(Messages.FaultNeedsAProvenWritableRange));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        if (ranges.Count == 0)
        {
            Console.Error.WriteLine(Messages.Render(Messages.FaultCannotBeProvenHere));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 FOUR SHAPES OF EVIDENCE NOW, AND THE SWITCH NAMES THE FAULT RATHER THAN
        // ASKING A PREDICATE. It is a decision about which INSTRUMENT to reach for, not
        // about what the device does, and the core has no business owning that - the
        // asymmetry is deliberate and the opposite of FaultBehaviour, where naming the
        // fault at the call site is what this project keeps paying for.
        //
        // ⚠️ THE DEFAULT ARM IS THE REFUSING ONE, so a fault added to the enum without a
        // line here is proven by a write that has to fail. That fails SAFE: a fault whose
        // write succeeds reports "not injected" and earns code 12, which under claims.
        // The other default would claim a proof nobody produced.
        return carriable.Kind switch
        {
            FaultKind.SilentCorruption => ProveByContent(guarded, target, properties, carriable),
            FaultKind.Latency => ProveByDelay(guarded, target, ranges[0], carriable),
            FaultKind.UnflushedWriteCache => ProveByWithholding(guarded, target, ranges[0], carriable),
            _ => ProveByRefusedWrite(guarded, target, ranges[0], carriable),
        };
    }

    /// <summary>
    /// How much this run writes to prove a fault whose evidence is the WAIT.
    /// </summary>
    /// <remarks>
    /// 🔴 SMALL ON PURPOSE, AND THE FULL RANGE WOULD BE A DEFECT RATHER THAN A WASTE.
    /// The refusing fault is proven by writing the whole cleared range, which costs
    /// nothing because the first operation comes back refused. Here every operation is
    /// SERVED, and served late: at the top of the allowed delay a megabyte would be
    /// minutes of the tool waiting on itself, for evidence that one held back operation
    /// already carries in full.
    ///
    /// Four kilobytes is a whole number of logical sectors on every sector size this
    /// product offers - 512, 512e and 4Kn resolve to 512 or 4096 - so the write stays
    /// aligned without asking which one the device has.
    /// </remarks>
    private const int BytesWrittenToProveADelay = 4096;

    /// <summary>Proves a fault whose evidence is an operation the device holds back.</summary>
    /// <remarks>
    /// ⚠️ THE WRITE HAS TO SUCCEED HERE, which is the reverse of ProveByRefusedWrite and
    /// the reason this is a separate method rather than a flag on that one. latency
    /// refuses nothing, so a failed write means something else went wrong and the run
    /// has learned nothing about the fault.
    /// </remarks>
    private static FaultProof ProveByDelay(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 A DIFFERENCE, NOT A TOTAL. Everything before this point already drove the
        // device - clearing the layout, creating a file system, assigning a letter - and
        // the fault was armed only just now, so the counter cannot have moved yet. It
        // reads as a total today and would stop reading as one the moment a fault is
        // armed earlier, which is exactly what the timeline this version refuses will do.
        long before = guarded.DelayedOperations;

        WriteOutcome afterInjection =
            guarded.Write(target, range.Offset, new byte[BytesWrittenToProveADelay]);

        if (!afterInjection.Succeeded)
        {
            // A write this fault should have served came back failed, so whatever
            // happened, it was not this fault taking effect. Reported as asked and not
            // proven rather than as proven, which is the under claiming direction.
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        return FaultProof.FromDelayedOperations(
            carriable.FaultName, guarded.DelayedOperations - before);
    }

    /// <summary>Arms one fault, before anything is written, as a schedule of one entry.</summary>
    /// <remarks>
    /// 🔴 THE SIMPLEST SCHEDULE THERE IS, AND THE ONLY ONE THIS COMMAND BUILDS. Everything
    /// this command proves it proves with its own writes, so a step waiting for a
    /// threshold is turned away above rather than reaching here - which is why a threshold
    /// of zero is the only value that can appear.
    /// </remarks>
    private static InjectOutcome ArmAtStart(
        IDeviceExecutor guarded, DeviceId target, TimelineStep carriable) =>
        guarded.ArmSchedule(
            target,
            FaultSchedule.Of([new FaultScheduleEntry(0, carriable.Kind, carriable.Parameters)]));

    /// <summary>Proves a fault whose evidence is an operation the device refuses.</summary>
    private static FaultProof ProveByRefusedWrite(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // The count is read on both sides of the one write, so the proof can ask whether THIS
        // write raised it - B06. A failure without our fault's trace proves nothing.
        long refusedBefore = guarded.RefusedOperations;
        WriteOutcome afterInjection = guarded.Write(target, range.Offset, new byte[range.Length]);

        return FaultProof.FromRefusedWrite(
            carriable.FaultName,
            carriable.Kind,
            afterInjection.Succeeded,
            afterInjection.DeliveredErrorCode,
            refusedBefore,
            guarded.RefusedOperations,
            guarded.MediumReportedProtected,
            range.Offset,
            range.Length);
    }

    /// <summary>
    /// The bytes written before the injection, so that a difference afterwards is
    /// visible rather than inferred.
    /// </summary>
    /// <remarks>
    /// A fixed value, because the run has to be repeatable. Not zero: the range is
    /// zeroed on creation anyway, so writing zeroes would leave "the write landed" and
    /// "the write did nothing" looking identical.
    /// </remarks>
    private const byte ProvingByte = 0x5A;

    /// <summary>Proves a fault whose evidence is the content the device returns.</summary>
    /// <remarks>
    /// 🔴 FOUR STEPS AND NONE OF THEM IS OPTIONAL. Write a known pattern; read it back
    /// BEFORE arming anything and require it to match; arm; read the same address again
    /// and require it to differ.
    ///
    /// The third step is the one a reader will want to drop as redundant. It is the
    /// positive control: without it, "the bytes came back different" is equally
    /// consistent with the write never having landed and with the read being broken -
    /// and both of those would be reported as a working fault injection.
    /// </remarks>
    private static FaultProof ProveByContent(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        TimelineStep carriable)
    {
        // From the core, and the same call the executor makes when it arms the fault.
        // Two derivations of one decision rather than two decisions - if this drifted
        // from that one, the proof would read an address the fault never touches and
        // report a working injection as dead.
        if (DeviceLayout.SilentCorruptionRange(
                properties.SizeBytes!.Value,
                properties.SectorSize!.Value.LogicalBytes()) is not { } where)
        {
            // 🔴 A THIRD CAUSE, AND IT WAS WEARING THE SAME SENTENCE AS THE OTHER TWO
            // until 2026-09-06. This arm is reached by a device too small to hold one
            // whole sector, which has nothing to do with a file system covering the
            // medium - and that was the only cause the shared sentence named.
            Console.Error.WriteLine(Messages.Render(Messages.FaultHasNoWholeSectorToAlter));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        var pattern = new byte[where.Length];
        Array.Fill(pattern, ProvingByte);

        WriteOutcome placed = guarded.Write(target, where.Offset, pattern);
        if (!placed.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(placed.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 POSITIVE CONTROL, BEFORE ANYTHING IS ARMED. A disagreement here is our
        // instrument failing, not the device, and the two must not end in the same
        // report - so this earns not evaluable rather than "the fault did not bite".
        ReadOutcome control = guarded.Read(target, where.Offset, pattern.Length);
        if (!control.Succeeded || !control.Bytes.Span.SequenceEqual(pattern))
        {
            Console.Error.WriteLine(Messages.Render(
                Messages.FaultControlReadDisagrees, carriable.FaultName ?? "-"));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: false,
                Provoked: false,
                RefusedOperations: 0,
                control.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length,
                ProofEvidence.Content);
        }

        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        ReadOutcome after = guarded.Read(target, where.Offset, pattern.Length);
        if (!after.Succeeded)
        {
            // Armed, and then the verifying read did not happen. Not evaluable: the
            // device was never asked the question this proof rests on.
            Console.Error.WriteLine(Messages.Render(after.MessageKey ?? string.Empty));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: true,
                Provoked: false,
                RefusedOperations: 0,
                after.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length,
                ProofEvidence.Content);
        }

        return FaultProof.FromContentComparison(
            carriable.FaultName, pattern, after.Bytes, after.Path, where.Offset);
    }

    /// <summary>
    /// How much this run writes to prove a fault whose evidence is what the medium lacks.
    /// </summary>
    /// <remarks>
    /// One sector's worth on every sector size this product offers, for the reason the
    /// delay proof gives: aligned without asking which size the device has, and enough
    /// - a withheld write is withheld whole, so one sector proves what a megabyte would.
    /// </remarks>
    private const int BytesWrittenToProveWithholding = 4096;

    /// <summary>Proves a fault whose evidence is bytes the medium lacks, in two halves.</summary>
    /// <remarks>
    /// 🔴 FIVE STEPS AND THE ORDER IS THE PROOF. Arm; write a known pattern; read the
    /// same address around the system cache and require the medium NOT to have it -
    /// the write was withheld; send a flush request; read again and require the medium
    /// to have it now - the flush committed. The two halves are two claims and a device
    /// that passes only the first swallows data whatever the application does, which is
    /// the probe of 2026-08-17 and not the catalogue's fault.
    ///
    /// ⚠️ THE RANGE WAS ZEROED BY THIS RUN, AND THAT IS THE POSITIVE CONTROL. ClearLayout
    /// wrote zeroes here and the caller proved that write landed; a first read coming
    /// back as the pattern therefore means the write went straight to the medium, and a
    /// first read coming back as anything but zeroes or the pattern means the instrument
    /// is reading somewhere else. Both are reported as what they are rather than as a
    /// fault that did or did not bite.
    ///
    /// The counters are read AFTER the second read and before the caller releases, for
    /// the reason every counter in this file is: after the release they answer zero.
    /// </remarks>
    private static FaultProof ProveByWithholding(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            Console.Error.WriteLine(Messages.Render(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        int length = (int)Math.Min(BytesWrittenToProveWithholding, range.Length);
        var pattern = new byte[length];
        Array.Fill(pattern, ProvingByte);

        WriteOutcome placed = guarded.Write(target, range.Offset, pattern);
        if (!placed.Succeeded)
        {
            // This fault refuses nothing, so a failed write is something else going
            // wrong and the run has learned nothing about the fault. Under claiming.
            Console.Error.WriteLine(Messages.Render(placed.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        ReadOutcome held = guarded.Read(target, range.Offset, length);
        if (!held.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(held.MessageKey ?? string.Empty));
            return NotEvaluableLossProof(carriable.FaultName, held.DeliveredErrorCode, range.Offset, length);
        }

        FlushOutcome flushed = guarded.Flush(target);
        if (!flushed.Succeeded)
        {
            // The first half stands - the read above already said whether the bytes
            // were withheld - and the second could not be taken. Reported as the
            // proof it is: withheld with no flush delivered earns the sentence about a
            // flush that did not commit, and never the one about a working fault.
            Console.Error.WriteLine(Messages.Render(flushed.MessageKey ?? string.Empty));
        }

        ReadOutcome committed = guarded.Read(target, range.Offset, length);
        if (!committed.Succeeded)
        {
            Console.Error.WriteLine(Messages.Render(committed.MessageKey ?? string.Empty));
            return NotEvaluableLossProof(carriable.FaultName, committed.DeliveredErrorCode, range.Offset, length);
        }

        return FaultProof.FromWithheldWrite(
            carriable.FaultName,
            pattern,
            held.Bytes,
            committed.Bytes,
            committed.Path,
            range.Offset,
            guarded.UnflushedBytes,
            guarded.FlushedBytes,
            guarded.FlushRequests);
    }

    /// <summary>A loss proof whose verifying read never happened: armed, not evaluable.</summary>
    private static FaultProof NotEvaluableLossProof(string? faultName, int errorCode, long offset, long length) =>
        new(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: false,
            RefusedOperations: 0,
            errorCode,
            ReadPath.Missing,
            DifferingBytes: 0,
            offset,
            length,
            ProofEvidence.Loss);

    /// <summary>Writes zeroes over the ranges a fresh device has to have cleared.</summary>
    private static WriteOutcome ClearLayout(
        IDeviceExecutor executor, DeviceId device, DeviceProperties properties)
    {
        WriteOutcome outcome = WriteOutcome.Success();

        foreach ((long offset, long length) in DeviceLayout.RangesToClearAfterPartitioning(properties.SizeBytes!.Value, properties.WillCarryAFileSystem))
        {
            outcome = executor.Write(device, offset, new byte[length]);

            if (!outcome.Succeeded)
            {
                return outcome;
            }
        }

        return outcome;
    }

    private static void WriteCreateReport(
        CreateOutcome created,
        WriteOutcome cleared,
        ReleaseOutcome released,
        long highestSectorWritten,
        string? createdFileSystem,
        char? assignedDriveLetter,
        ObservedLayout observed,
        bool? layoutAdopted,
        FaultProof proof,

        // Passed rather than folded into the proof above, and the choice is deliberate.
        // FaultProof is read by the verdict engine, and widening a type the rules consume
        // in order to print one line would hand them a field nothing asks them to judge.
        // This is evidence the REPORT carries, so the report is what receives it.
        bool mediumReportedProtected,

        // Passed for the same reason as the line above, and it travels WITH it on
        // purpose: the two are only readable together. Protection with no operations
        // served says the medium was never asked, and protection with operations served
        // says it was asked and held.
        long servedOperations,

        // The evidence for the one fault that leaves every other counter alone. Same
        // argument as the two above for why it is a report argument rather than a field
        // on the proof: no verdict rule judges it, and this report is where it is read.
        long delayedOperations,

        // What a bytesWritten trigger counts (ADR-47). Here for the same reason as the
        // three above, and added to BOTH reports in one breath - ADR-43 had to repair the
        // last field that reached only one of them.
        long mediumBytesWritten,

        // Added to both reports in one breath for the same reason as the line above, and
        // the reason has teeth here: this is the field ADR-51 requires so that a deferred
        // switch cannot hide how far the writing had got by the time it took hold.
        IReadOnlyList<long> firedAtBytes,

        // The seed, for the third time in one breath and for the same reason - ADR-52.
        // A report that cannot say which seed produced it describes a run nobody can
        // repeat from the report alone.
        ScenarioMeta? meta)
    {
        // Hand written for the same reason the other two reports are: the output
        // format is a public contract with its own schema version and it does not
        // exist yet.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"deviceId\": {Quoted(created.Device.Value)},");
        Console.Out.WriteLine($"  \"created\": {Lower(created.Succeeded)},");
        Console.Out.WriteLine($"  \"layoutCleared\": {Lower(cleared.Succeeded)},");

        // 🔴 THE FIELD THAT TURNS THE LINE ABOVE FROM A VERDICT INTO A FINDING, added
        // 2026-09-06 by OBS-49. The clearing write is what every proof on this path
        // rests on, and until now its failure was reported as a bare false. The code was
        // computed by the executor, carried on WriteOutcome, and dropped here.
        //
        // ⚠️ ZERO IS NOT "NO ERROR" ON A FAILED CLEAR, and the two cases are worth
        // telling apart. A cleared layout reports zero because nothing was delivered. A
        // clear that failed reports zero only when this tool's own guard refused the
        // write before it reached the system, so the reason belongs to us rather than to
        // Windows. Read it next to layoutCleared, never on its own.
        //
        // 🔴 NOT THE SAME FIELD AS faultDeliveredErrorCode five lines down, and the
        // difference is the whole point of carrying both. That one is EVIDENCE: a
        // non-zero there means the injected fault reached the device and the experiment
        // worked. This one is the opposite polarity: a non-zero here means the
        // experiment was never set up and the run proves nothing.
        Console.Out.WriteLine($"  \"layoutClearErrorCode\": {cleared.DeliveredErrorCode},");

        // 🔴 THE LAYOUT AS THE SYSTEM SEES IT, never as it was planned. The plan already
        // has a home in the preview report, where nothing has been built yet and stating
        // the intention is the whole job. Here the device exists, so repeating the
        // intention would be the report agreeing with itself.
        //
        // These four fields exist because their absence was measured. For a fortnight the
        // boot signature sat at the end of sector zero, which is offset 510 on a 512 byte
        // device and 4094 on a 4Kn one, and Windows reads 510. No 4Kn device carried the
        // layout that was written, and every report of one looked perfect: created,
        // cleared, lettered, exit code zero. An invalid table is loud on a fixed disk,
        // which shows as raw, and silent on a removable one, which is handed back as a
        // single volume spanning the medium. Removable is what this product is about.
        //
        // layoutAdopted has THREE values. Null is not decoration: it means the system
        // could not be asked, which is a statement about this tool rather than about the
        // device, and reporting that as false would blame the wrong thing.
        Console.Out.WriteLine($"  \"observedPartitionStyle\": {Quoted(observed.Style)},");
        Console.Out.WriteLine($"  \"observedPartitionOffset\": {Number(observed.PartitionOffset)},");
        Console.Out.WriteLine($"  \"observedPartitionSize\": {Number(observed.PartitionSize)},");
        Console.Out.WriteLine($"  \"layoutAdopted\": {Flag(layoutAdopted)},");

        // 🔴 READ FROM THE VOLUME, never echoed from the request. FAT12 and FAT16 share
        // one name in the format API and the width is chosen by volume size, so a
        // report repeating what was asked for would state the wrong thing on exactly
        // the runs where it matters.
        Console.Out.WriteLine($"  \"fileSystem\": {Quoted(createdFileSystem)},");

        // 🔴 READ FROM THE PARTITION, never echoed from the request - the same rule as
        // the line above and for a sharper reason. With "auto" nobody knows the answer
        // in advance, and with a named letter the assignment can have failed. This is
        // the field an application is pointed at, so a value repeated from the request
        // would be wrong on exactly the runs that matter.
        Console.Out.WriteLine($"  \"driveLetter\": {Quoted(assignedDriveLetter?.ToString())},");

        // Proof the write LANDED rather than proof the call returned. Those are two
        // different claims and this project has already paid for confusing them.
        Console.Out.WriteLine($"  \"highestSectorWritten\": {highestSectorWritten},");
        Console.Out.WriteLine($"  \"leftoversFound\": {created.LeftoverMessageKeys.Count},");

        // 🔴 Taken from the outcome, never written as a constant. This line said "true"
        // unconditionally in the first version, and the first live run printed it while
        // the device was still attached. A field that is always true reports nothing
        // and reads like proof.
        Console.Out.WriteLine($"  \"released\": {Lower(released.Succeeded)},");
        Console.Out.WriteLine($"  \"residue\": {released.ResidueMessageKeys.Count},");

        // 🔴 THREE SEPARATE FIELDS BECAUSE THEY ARE THREE SEPARATE CLAIMS, and one
        // boolean covering all of them would be the report this project keeps warning
        // about: asked is not armed, and armed is not proven. A run can arm a fault the
        // device then ignores, and that run has to look different from one where the
        // fault bit.
        Console.Out.WriteLine($"  \"faultRequested\": {Quoted(proof.FaultName)},");
        Console.Out.WriteLine($"  \"faultArmed\": {Lower(proof.Armed)},");
        Console.Out.WriteLine($"  \"faultRefusedOperations\": {proof.RefusedOperations},");

        // 🔴 THE FIELD THAT KEEPS THE ONE ABOVE FROM READING AS A CONTRADICTION. A
        // write-protect run that was PROVEN prints zero refusals, and it is not a
        // mistake: Windows turns the write away before any command reaches the device,
        // so the target has nothing to count. Measured on the test machine 2026-09-06 -
        // faultArmed true, faultRefusedOperations 0, faultDeliveredErrorCode 19. Without
        // this line a reader has the zero and nothing to read it against.
        Console.Out.WriteLine(
            $"  \"mediumReportedProtected\": {Lower(mediumReportedProtected)},");

        // 🔴 THE NEIGHBOUR THE LINE ABOVE CANNOT BE READ WITHOUT, and it was missing from
        // THIS report while standing on the run report all along. The glossary entry for
        // mediumReportedProtected names this field as the one separating its two cases -
        // a medium held read only that nothing ever wrote to, and one that was written to
        // and held - and the repairs for those two point in opposite directions. Placed
        // beside it here in the same order as on the run path, so that one habit of
        // reading serves both reports.
        Console.Out.WriteLine($"  \"deviceServedOperations\": {servedOperations},");

        // 🔴 THE EVIDENCE FOR latency, ADDED HERE IN THE SAME BREATH AS ON THE RUN
        // REPORT, because a field living on one of the two is how deviceServedOperations
        // came to be missing from this one for weeks. It counts operations the medium
        // held back: zero beside a fault named latency says the arming did not take, and
        // it is the only counter that moves for this fault.
        Console.Out.WriteLine($"  \"faultDelayedOperations\": {delayedOperations},");

        // 🔴 THE EVIDENCE FOR unflushed-write-cache, ON BOTH REPORTS IN THE SAME EDIT,
        // for the reason the line above gives. Here they come from the proof, which read
        // the counters before the release: what the device withheld from the proving
        // write, what the flush request this command sent brought to the medium, and that
        // it sent one.
        Console.Out.WriteLine($"  \"faultUnflushedBytes\": {proof.UnflushedBytes},");
        Console.Out.WriteLine($"  \"faultFlushedBytes\": {proof.FlushedBytes},");
        Console.Out.WriteLine($"  \"faultFlushRequests\": {proof.FlushRequests},");

        // 🔴 NO faultFrequencyCandidates HERE, AND THE ABSENCE IS THE DECISION RATHER
        // THAN AN OVERSIGHT - which has to be written down, because this project already
        // paid for a field that lived on one report and not the other. The run report
        // carries that pair; this command does not, because it REFUSES a step carrying a
        // frequency before arming anything. The counters could therefore only ever print
        // zero here, and a field that can only print zero is OBS-62 in a new place: a
        // number that looks like a measurement and is a structural constant.
        //
        // ⚠️ WHAT WOULD PUT THEM HERE: this command learning to prove a thinned out fault,
        // which needs it to perform enough operations for a strike to be certain. The
        // refusal above names the same condition from the other end.

        // 🔴 THE ONLY NUMBER THAT EXPLAINS A STEP WHICH DID NOT FIRE. "The threshold was
        // not reached" says nothing without how far the writing actually got - and on exFAT
        // the medium takes 17408 bytes more per file than the application asked for.
        Console.Out.WriteLine($"  \"deviceBytesWritten\": {mediumBytesWritten},");

        // 🔴 WHERE EACH SWITCH LANDED - ADR-51, and on both reports in the same edit. The
        // number beside it says how far the writing got in total; this says how far it had
        // got when each step took hold, which is the only place the cost of a switch armed
        // off the serving path can be seen.
        Console.Out.WriteLine($"  \"faultFiredAtBytes\": {FiredAt(firedAtBytes)},");

        // 🔴 THE SEED, ON BOTH REPORTS IN THE SAME EDIT - ADR-52. The format makes it
        // mandatory even where nothing is random, and this is the only place a reader
        // holding a report rather than the file can find it.
        Console.Out.WriteLine($"  \"scenarioSeed\": {meta?.Seed.ToString(null as IFormatProvider) ?? "null"},");

        // The code the system ACTUALLY delivered. Asking for a specific one was removed
        // from the scenario format because the storage stack collapses sense data, but
        // removing the ability to order a code never removed the duty to report the one
        // that arrived.
        Console.Out.WriteLine($"  \"faultDeliveredErrorCode\": {proof.DeliveredErrorCode},");

        // 🔴 WHERE, ALWAYS. ADR-29 chose a default range for silent-corruption because
        // the format has no sectorRange yet, and a stand in that the report does not
        // name would read as a scope somebody chose. The verdict rule that will judge
        // this fault is required to carry the offset and length of the corruption.
        Console.Out.WriteLine($"  \"faultRangeOffset\": {proof.ProofOffset},");
        Console.Out.WriteLine($"  \"faultRangeLength\": {proof.ProofLength},");
        Console.Out.WriteLine($"  \"faultDifferingBytes\": {proof.DifferingBytes},");

        // 🔴 THE ROUTE TRAVELS WITH THE FINDING (architecture 5b). The same content read
        // two ways gave 0 differing bytes and 8, so a report stating the count without
        // stating how it was taken hands the reader a number it cannot weigh.
        Console.Out.WriteLine($"  \"faultReadPath\": {Quoted(WireName(proof.ProofReadPath))}");
        Console.Out.WriteLine("}");
    }

    /// <summary>The name a read path goes by in the machine report.</summary>
    /// <remarks>
    /// Written out rather than taken from the enum. These are keys of a public contract
    /// and renaming a C# member is not supposed to be able to break somebody's pipeline.
    /// </remarks>
    private static string WireName(ReadPath path) => path switch
    {
        ReadPath.NotNeeded => "not-needed",
        ReadPath.Missing => "missing",
        ReadPath.SystemBuffered => "system-buffered",
        ReadPath.DeviceDirect => "device-direct",
        _ => "unknown",
    };

    /// <summary>The device block, plus the document it came out of.</summary>
    /// <remarks>
    /// The whole document travels alongside the properties because the timeline lives
    /// OUTSIDE the device block, and a create that only received the device block
    /// would have no way to learn which fault the scenario asked for.
    /// </remarks>
    private readonly record struct DeviceReadOutcome(
        DeviceProperties? Properties,
        DocumentNode? Document,
        ExitCode ExitCode,

        // Carried for the seed alone, and for the same reason it travels on the run
        // path: a report that cannot name the seed describes a run nobody can repeat.
        ScenarioMeta? Meta);

    /// <summary>
    /// Reads a scenario file down to its device properties, or says why it could not.
    /// </summary>
    /// <remarks>
    /// Shared by the preview and by creation on purpose. Two copies of this sequence
    /// would let one of them skip the shape guard, and the shape guard is the thing
    /// that keeps a scenario from carrying a command.
    /// </remarks>
    /// <summary>A document, or the code to exit with instead.</summary>
    private readonly record struct ScenarioReadOutcome(
        DocumentNode? Document,
        ExitCode ExitCode,
        ScenarioMeta? Meta);

    /// <summary>
    /// Loads a scenario and turns whatever stopped it into a sentence.
    /// </summary>
    /// <remarks>
    /// The SEQUENCE lives in the storage adapter and the exit codes live in the core.
    /// What is left here is the only part that belongs to this surface: choosing the
    /// words. A screen looking at the same result says different words about it, which
    /// is exactly why the two were separated on 2026-08-23.
    ///
    /// The switch below is exhaustive by throwing rather than by a default sentence. A
    /// refusal added later and given no words would otherwise reach a person as a blank
    /// line, which is the quietest way for this tool to break its first rule.
    /// </remarks>
    private static ScenarioReadOutcome ReadScenario(string path)
    {
        ScenarioLoadResult result = ScenarioFile.Load(path);

        if (result.Document is { } document)
        {
            return new ScenarioReadOutcome(document, ExitCode.Ok, result.Meta);
        }

        // 🔴 THE ONE REFUSAL THAT IS A LIST RATHER THAN A SENTENCE, and it is handled
        // ahead of the switch because of that shape rather than for convenience. Format
        // section 12 asks for every validation error at once: the three meta fields are
        // independent, so reporting them one run at a time would make somebody run the
        // tool three times to learn three things it already knew.
        if (result.Failure == ScenarioLoadFailure.MetaRefused)
        {
            foreach (string refusal in result.MetaRefusals)
            {
                Console.Error.WriteLine(Messages.Render(refusal));
            }

            return new ScenarioReadOutcome(null, result.ExitCode, null);
        }

        // The same shape for the same reason - ADR-60 names every section of the wrong node
        // kind at once, and each one is a line of its own.
        if (result.Failure == ScenarioLoadFailure.SectionsRefused)
        {
            foreach (string refusal in result.SectionRefusals)
            {
                Console.Error.WriteLine(Messages.Render(refusal));
            }

            return new ScenarioReadOutcome(null, result.ExitCode, null);
        }

        string? sentence = result.Failure switch
        {
            ScenarioLoadFailure.NotFound =>
                Messages.Render(Messages.ScenarioFileNotFound, path),

            // Reading failed on the file itself. The operating system already said why
            // on its own channel, and repeating a guess here would be inventing detail.
            ScenarioLoadFailure.Unreadable => null,

            ScenarioLoadFailure.Refused => result.Intake switch
            {
                IntakeVerdict.TooLarge => Messages.Render(
                    Messages.ScenarioTooLarge, path, result.SizeBytes, ScenarioIntake.MaxSizeBytes),
                IntakeVerdict.TooDeep => Messages.Render(
                    Messages.ScenarioTooDeep, path, ScenarioIntake.MaxDepth),
                IntakeVerdict.UsesAnchor => Messages.Render(Messages.ScenarioUsesAnchor, path),
                IntakeVerdict.UsesAlias => Messages.Render(Messages.ScenarioUsesAlias, path),
                IntakeVerdict.UsesTypeTag => Messages.Render(Messages.ScenarioUsesTypeTag, path),
                _ => throw new InvalidOperationException(
                    $"No message for intake verdict {result.Intake}."),
            },

            ScenarioLoadFailure.NotParseable => Messages.Render(
                result.Problem!.Kind switch
                {
                    ScenarioReadProblemKind.UnsupportedKey => Messages.ScenarioKeyNotSupported,
                    ScenarioReadProblemKind.MultipleDocuments => Messages.ScenarioHasSeveralDocuments,
                    ScenarioReadProblemKind.Malformed => Messages.ScenarioNotParseable,
                    _ => throw new InvalidOperationException(
                        $"No message for read problem {result.Problem.Kind}."),
                },
                path,
                result.Problem.Line,
                result.Problem.Column),

            // Through the safe form for the same reason as the device refusal above:
            // the field name is text from a stranger's file on its way to a terminal.
            ScenarioLoadFailure.ForbiddenField => Messages.Render(
                Messages.CommandFieldNotAllowed,
                VerbatimDisplay.Of(result.OffendingField).Source),

            // 🔴 FIVE SENTENCES FOR FIVE FINDINGS, AND ONE OF THEM IS NOT A COMPLAINT
            // ABOUT THE FILE. A version newer than this tool means the file is right and
            // the tool is old, which is the opposite repair - ADR-52.
            //
            // The declared text goes through the safe form for the same reason the field
            // name above does: it is characters from a stranger's file on their way to a
            // terminal.
            ScenarioLoadFailure.SchemaRefused => Messages.Render(
                result.Schema!.Verdict switch
                {
                    SchemaVersionVerdict.Missing => result.Schema.FormerSpellingPresent
                        ? Messages.SchemaMissingButFormerSpellingPresent
                        : Messages.SchemaMissing,
                    SchemaVersionVerdict.NotAWholeNumber => Messages.SchemaNotAWholeNumber,
                    SchemaVersionVerdict.NotPositive => Messages.SchemaNotPositive,
                    SchemaVersionVerdict.TooNew => Messages.SchemaTooNew,
                    _ => throw new InvalidOperationException(
                        $"No message for schema verdict {result.Schema.Verdict}."),
                },
                path,
                SchemaVersion.Field,
                SchemaVersion.Understood,
                result.Schema.Verdict == SchemaVersionVerdict.TooNew
                    ? result.Schema.Version.ToString(null as IFormatProvider)
                    : VerbatimDisplay.Of(result.Schema.DeclaredText ?? SchemaVersion.FormerField).Source),

            _ => throw new InvalidOperationException($"No message for failure {result.Failure}."),
        };

        if (sentence is not null)
        {
            Console.Error.WriteLine(sentence);
        }

        return new ScenarioReadOutcome(null, result.ExitCode, null);
    }

    private static DeviceReadOutcome ReadDeviceFromScenario(string path)
    {
        ScenarioReadOutcome scenario = ReadScenario(path);
        if (scenario.Document is not { } document)
        {
            return new DeviceReadOutcome(null, null, scenario.ExitCode, null);
        }

        DeviceReadResult read = DeviceSection.Read(document);
        if (read.IsMissing)
        {
            Console.Error.WriteLine(Messages.Render(Messages.DeviceSectionMissing));
            return new DeviceReadOutcome(null, null, ExitCode.Config, null);
        }

        if (!read.IsAccepted)
        {
            ReportDeviceRefusal(read);
            return new DeviceReadOutcome(null, null, read.RefusalExitCode, null);
        }

        return new DeviceReadOutcome(read.Properties!, document, ExitCode.Ok, scenario.Meta);
    }

    private static void WriteDevicePreview(DeviceProperties device)
    {
        // Hand written for the same reason the run report is: the output format is a
        // public contract with its own schema version and it does not exist yet.
        //
        // A property the scenario did not state is printed as null and listed under
        // unspecified. It is NOT filled in with a default - the format contract does
        // not say which of these fields are mandatory, so any default here would be
        // this tool quietly writing a contract nobody agreed to.
        //
        // 🔴 THE FIELDS COME FROM THE CORE'S DEVICE PLAN, the same list the screen shows,
        // and this method only writes them down. Until 2026-10-15 each field had a line of
        // its own here and the screen kept a second copy, which fell behind by a field and
        // nobody saw - OBS-69. Why each field is there, and what the kept or derived ones
        // mean, is written beside it in DevicePlan, once.
        Console.Out.WriteLine("{");

        foreach (DevicePlanField field in DevicePlan.Of(device))
        {
            Console.Out.WriteLine($"  \"{field.Name}\": {PlanValue(field)},");
        }

        Console.Out.WriteLine($"  \"unspecified\": [{string.Join(", ", device.UnspecifiedProperties.Select(Quoted))}]");
        Console.Out.WriteLine("}");
    }

    /// <summary>One plan value as JSON: a word quoted and escaped, a number or a flag bare.</summary>
    /// <remarks>
    /// 🔴 THE KIND DECIDES THE ESCAPING, NOT THE FIELD. Every word goes through Quoted, so
    /// a field added to the plan cannot skip the escaper the way vendor, product and
    /// revision once did by hand - OBS-50. A scenario carrying a hostile volumeLabel once
    /// produced a report that parsed cleanly and carried eighteen fields instead of
    /// sixteen, two of them written by the input file. ReportEscapingTests runs exactly
    /// that through the built tool.
    ///
    /// Numbers and flags are written bare because the core makes them from typed values -
    /// digits, true, false - and never from scenario text.
    ///
    /// The switch throws rather than falling through. A fourth kind given no branch would
    /// otherwise take the quietest route, which here is a value written without escaping.
    /// </remarks>
    private static string PlanValue(DevicePlanField field) => field.Kind switch
    {
        DevicePlanValueKind.Text => Quoted(field.Value),
        DevicePlanValueKind.Number or DevicePlanValueKind.Flag => field.Value ?? "null",
        _ => throw new InvalidOperationException($"No JSON form for plan value kind {field.Kind}."),
    };

    private static string Number(long? value) => value?.ToString(null as IFormatProvider) ?? "null";

    private static string Flag(bool? value) => value is null ? "null" : Lower(value.Value);

    private static string Lower(bool value) => value ? "true" : "false";

    /// <summary>The count each switch fired at, as a JSON array, in schedule order.</summary>
    /// <remarks>
    /// 🔴 null FOR A SWITCH THAT DID NOT FIRE, NEVER THE SENTINEL. Minus one is how an
    /// array allocated before anything has happened says "not yet", and it is an
    /// implementation detail of the executor. A reader given it in the report would have
    /// to be told that one particular negative number means never - and a reader who was
    /// not told would take it for a byte count and average it in.
    ///
    /// Order is the timeline's, so the n-th entry here is the n-th step the run could
    /// carry out. That is what makes a null readable: it says WHICH step did not happen.
    /// </remarks>
    private static string FiredAt(IReadOnlyList<long> firedAt) =>
        $"[{string.Join(", ", firedAt.Select(at => at < 0 ? "null" : $"{at}"))}]";

    /// <summary>One value in the machine readable report, quoted and escaped.</summary>
    /// <remarks>
    /// 🔴 THE ESCAPING IS THE POINT AND ITS ABSENCE WAS MEASURED. Until 2026-09-03 this
    /// wrapped the value in quotation marks and nothing else, while two of the values
    /// reaching it come straight out of somebody else's scenario file: the volume label
    /// and the name of a fault that failed validation.
    ///
    /// A scenario carrying volumeLabel: a", "created": true, "x": "b produced a report
    /// that PARSED CLEANLY and carried eighteen fields instead of sixteen. Two of them
    /// were written by the input file rather than by any code here, and one was called
    /// "created" - a field name from this tool's own vocabulary, holding a value nobody
    /// measured. That is worse than a broken document, because a broken document gets
    /// rejected: this one is accepted and believed.
    ///
    /// The report is written by hand rather than through a serialiser, and that decision
    /// is untouched here - the schema contract does not exist yet. Writing it by hand
    /// has never meant writing it wrongly.
    /// </remarks>
    private static string Quoted(string? value) =>
        value is null ? "null" : $"\"{Escaped(value)}\"";

    /// <summary>Makes a string safe to sit inside a JSON string literal.</summary>
    /// <remarks>
    /// Handles exactly what the format requires: the two characters that would end or
    /// continue the literal, the five with short forms, and every other control
    /// character as a numeric escape. Anything above the control range is left alone -
    /// it is already legal, and rewriting it would change labels people chose on
    /// purpose.
    ///
    /// ⚠️ WHAT THIS DOES NOT DO, said plainly so nobody reads more into it: it makes the
    /// value safe as DATA, not safe to look at. A right to left override survives here
    /// intact, because it is legal JSON and the report is read by machines. Making
    /// values safe to display is a different job on a different channel, and it belongs
    /// to VerbatimDisplay.
    /// </remarks>
    private static string Escaped(string value)
    {
        // The common case allocates nothing: almost every value written here is a serial
        // number, an enumeration name or a drive letter.
        if (!value.Any(NeedsEscaping))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 8);

        foreach (char character in value)
        {
            switch (character)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (char.IsControl(character))
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", null));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    private static bool NeedsEscaping(char character) =>
        character is '"' or '\\' || char.IsControl(character);

    /// <summary>
    /// The three ways a person asks for help: either flag, or the tool with nothing
    /// after it. All three are the documented set, and none of them is an error.
    /// </summary>
    private static bool IsHelpRequest(string[] args) =>
        args.Length == 0
        || string.Equals(args[0], "-h", StringComparison.Ordinal)
        || string.Equals(args[0], "--help", StringComparison.Ordinal);

    /// <summary>
    /// Rules in the verdict catalogue. Every one of them is unjudgeable while nothing
    /// collects evidence, and reporting them as blocked is what stops an empty run
    /// from looking like a clean one.
    /// </summary>
    private const int VerdictRuleCount = 9;

    private static void WriteMachineReport(
        RunOutcome outcome,
        ExitCode code,
        LaunchStep launch,
        DeviceHold hold,
        IReadOnlyList<FaultStepEvidence> steps,
        IReadOnlyList<Verdict> verdicts,

        // What the scenario said about itself. Only the seed reaches the report - the
        // name and the description stay in the file the reader already has, while the
        // seed is the one input a run cannot be repeated without.
        ScenarioMeta? meta)
    {
        // Hand written rather than serialized. The report format is a public contract
        // with its own schema version, and it does not exist yet - inventing one here
        // as a side effect of the skeleton would freeze a shape nobody designed.
        Console.Out.WriteLine("{");
        Console.Out.WriteLine($"  \"exitCode\": {(int)code},");
        Console.Out.WriteLine($"  \"faultsRequested\": {outcome.FaultsRequested},");
        Console.Out.WriteLine($"  \"faultsInjected\": {outcome.FaultsInjected},");
        Console.Out.WriteLine($"  \"rulesPassed\": {outcome.RulesPassed},");
        // Every rule that broke, and then the subset somebody raised. A pipeline
        // reading only the second one sees a green run with warnings in it, which is
        // what D5 intends - but the first number has to be there to be seen at all.
        Console.Out.WriteLine($"  \"rulesFailed\": {outcome.RulesFailed},");
        Console.Out.WriteLine($"  \"assertionsFailed\": {outcome.AssertionsFailed},");
        Console.Out.WriteLine($"  \"rulesBlocked\": {outcome.RulesBlocked},");

        // The fourth counter, so the four together account for every rule in the
        // catalogue. Without it a reader adding them up finds a gap with no name,
        // which is worse than a number they can act on - OBS-10.
        Console.Out.WriteLine($"  \"rulesNotApplicable\": {outcome.RulesNotApplicable},");

        // 🔴 ASKED FOR AND PERFORMED ARE TWO FIELDS BECAUSE THEY ARE TWO CLAIMS, exactly
        // as with a fault. A run that never asked to start anything and a run whose
        // launch was refused are the same picture through one boolean, and they call for
        // opposite responses from whoever reads the report.
        Console.Out.WriteLine($"  \"launchRequested\": {Lower(launch.Requested)},");
        Console.Out.WriteLine($"  \"launchPerformed\": {Lower(launch.Performed)},");

        // 🔴 THE APPLICATION'S CODE, NOT OURS, and null when nothing ran. Zero here for
        // a launch that never happened would read as an application that finished
        // cleanly, which is the one wrong answer a pipeline acts on without hesitating.
        Console.Out.WriteLine($"  \"applicationExitCode\": {Number(launch.ApplicationExitCode)},");

        Console.Out.WriteLine($"  \"deviceHeld\": {Lower(hold.Created)},");
        Console.Out.WriteLine($"  \"deviceId\": {Quoted(hold.Created ? hold.DeviceId : null)},");

        // Read from the partition rather than from the scenario. A scenario asking for
        // "auto" has no letter to repeat, and one naming a letter can have been refused.
        Console.Out.WriteLine($"  \"driveLetter\": {Quoted(hold.DriveLetter?.ToString())},");

        // 🔴 FOUR SEPARATE CLAIMS AND NOT ONE, exactly as on the create path: asked for
        // is not armed, armed is not proven, and neither of them says whether the
        // application ever went near the device.
        Console.Out.WriteLine($"  \"faultRequested\": {Quoted(hold.FaultName)},");
        Console.Out.WriteLine($"  \"faultArmed\": {Lower(hold.FaultArmed)},");
        Console.Out.WriteLine($"  \"faultTookEffect\": {Lower(hold.FaultTookEffect)},");
        Console.Out.WriteLine($"  \"faultRefusedOperations\": {hold.RefusedOperations},");
        Console.Out.WriteLine($"  \"faultAlteredBytes\": {hold.AlteredBytes},");

        // 🔴 THE EVIDENCE FOR latency, WHICH MOVES NEITHER COUNTER ABOVE EITHER. It
        // serves every operation correctly and late, so refusals and altered bytes both
        // stay at zero however slow the medium was. Counted rather than timed on purpose:
        // an elapsed figure here would differ between two machines running the same
        // scenario, and D24 promises they do not.
        Console.Out.WriteLine($"  \"faultDelayedOperations\": {hold.DelayedOperations},");

        // 🔴 THE EVIDENCE A FREQUENCY MODIFIER LEAVES, AND IT IS A PAIR BECAUSE NEITHER
        // HALF CAN BE READ ALONE. "Twelve refused" says a fault fired; "twelve of the
        // sixty one writes it judged" says it fired as often as the scenario asked, which
        // is the entire claim `oneIn` makes. A run whose strikes are far off a fifth of
        // its candidates did something other than what its file says.
        //
        // ⚠️ BOTH ARE ZERO WHEN NO STEP CARRIED A MODIFIER, and that is an answer rather
        // than a gap: nothing judged anything. They are named after the modifier for
        // exactly that reason - a field called "candidate operations" sitting at zero
        // beside twelve refusals would read as a contradiction instead of an absence.
        Console.Out.WriteLine($"  \"faultFrequencyCandidates\": {hold.FrequencyCandidates},");
        Console.Out.WriteLine($"  \"faultFrequencyStrikes\": {hold.FrequencyStrikes},");

        // 🔴 THE EVIDENCE FOR unflushed-write-cache, WHICH MOVES NO COUNTER ABOVE. Three
        // fields rather than one, because each zero means something different: no
        // unflushed bytes beside flushed ones is an application that flushed everything,
        // no flush requests beside unflushed bytes is an application that never asked -
        // and measured 2026-09-22, during a run only the application asks. Read one line
        // before the release, which drops the cache; the port's definition is what makes
        // that the right line.
        Console.Out.WriteLine($"  \"faultUnflushedBytes\": {hold.UnflushedBytes},");
        Console.Out.WriteLine($"  \"faultFlushedBytes\": {hold.FlushedBytes},");
        Console.Out.WriteLine($"  \"faultFlushRequests\": {hold.FlushRequests},");

        // 🔴 THREE FIELDS A SCHEDULED TIMELINE NEEDS, AND NONE OF THEM WORKS ALONE. The
        // byte count says how far the application got; the pair of switch counts says how
        // much of the scenario that was enough for. A run reporting one switch fired out of
        // three did a third of the experiment, which is a finding - and without these
        // numbers it is indistinguishable from a run that did all of it.
        Console.Out.WriteLine($"  \"deviceBytesWritten\": {hold.MediumBytesWritten},");
        Console.Out.WriteLine($"  \"faultScheduledSwitches\": {hold.ScheduledSwitches},");
        Console.Out.WriteLine($"  \"faultFiredSwitches\": {hold.FiredSwitches},");

        // 🔴 WHERE EACH SWITCH LANDED, WHICH THE PAIR ABOVE CANNOT SAY - ADR-51. The
        // counts say how much of the scenario ran; this says how far the writing had got
        // when each step took hold, and the gap to the threshold in the file is the
        // reader's only measure of it. For write-protect under a trigger that gap also
        // carries the cost of a system call made off the serving path.
        Console.Out.WriteLine($"  \"faultFiredAtBytes\": {FiredAt(hold.FiredAtBytes)},");

        WriteFaultSteps(steps);

        // 🔴 THE ONE INPUT A RUN CANNOT BE REPEATED WITHOUT - ADR-52. The format makes a
        // seed mandatory even in a scenario with nothing random in it, and a report that
        // did not say which one produced it would describe a run nobody can reproduce
        // from the report alone. Null only where no scenario was read at all.
        Console.Out.WriteLine($"  \"scenarioSeed\": {meta?.Seed.ToString(null as IFormatProvider) ?? "null"},");

        // 🔴 THE EVIDENCE FOR THE FAULT THAT MOVES NEITHER COUNTER ABOVE. write-protect
        // is turned away by Windows before a command is sent, so a report without this
        // line would show faultTookEffect true with three zeroes under it and nothing to
        // read it against. False here beside a fault named write-protect says the arming
        // did not take, which is a different finding from an application that never
        // wrote - and read BACK from the system rather than remembered from the request.
        Console.Out.WriteLine(
            $"  \"mediumReportedProtected\": {Lower(hold.MediumReportedProtected)},");

        // 🔴 THE NUMBER THAT SEPARATES TWO FINDINGS NOTHING ELSE CAN. Zero refusals on a
        // device the application never opened is not the same as zero refusals on a
        // device it wrote to all run, and the repairs point in opposite directions.
        Console.Out.WriteLine($"  \"deviceServedOperations\": {hold.ServedOperations},");

        // Taken from the outcome, never written as a constant. On the create path this
        // line once said true unconditionally while the device was still attached.
        Console.Out.WriteLine($"  \"released\": {Lower(hold.Released)},");

        Console.Out.WriteLine($"  \"anythingUnexamined\": {Lower(outcome.AnythingUnexamined)},");

        WriteVerdicts(verdicts);

        Console.Out.WriteLine("}");
    }

    /// <summary>
    /// Every rule of the catalogue, with what it concluded and why.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY RULE, INCLUDING THE ONES WITH NOTHING TO SAY. A report listing only the
    /// interesting rules lets the reader assume the rest passed, and ADR-14 requires the
    /// summary to name every category of incomplete success even when the exit code
    /// carries one. The counters above are the same information collapsed; this is where
    /// it can be acted on.
    ///
    /// The reason travels as a KEY as well as a sentence. A pipeline filtering on
    /// "blocked because no threshold was measured" must not have to match on prose that
    /// changes whenever somebody improves the wording.
    /// </remarks>
    private static void WriteVerdicts(IReadOnlyList<Verdict> verdicts)
    {
        Console.Out.WriteLine("  \"verdicts\": [");

        for (int index = 0; index < verdicts.Count; index++)
        {
            Verdict verdict = verdicts[index];
            string comma = index == verdicts.Count - 1 ? string.Empty : ",";

            Console.Out.WriteLine("    {");
            Console.Out.WriteLine($"      \"rule\": {Quoted(verdict.RuleName)},");
            Console.Out.WriteLine($"      \"status\": {Quoted(StatusName(verdict.Status))},");
            Console.Out.WriteLine($"      \"assertion\": {Lower(verdict.RaisedToAssertion)},");
            Console.Out.WriteLine($"      \"reason\": {Quoted(verdict.ReasonKey)},");
            Console.Out.WriteLine($"      \"evidence\": {{{Evidence(verdict)}}}");
            Console.Out.WriteLine($"    }}{comma}");
        }

        Console.Out.WriteLine("  ]");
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
    private static void WriteFaultSteps(IReadOnlyList<FaultStepEvidence> steps)
    {
        Console.Out.WriteLine("  \"faultSteps\": [");

        for (int index = 0; index < steps.Count; index++)
        {
            FaultStepEvidence step = steps[index];
            FaultCounters counters = step.Counters;
            string comma = index == steps.Count - 1 ? string.Empty : ",";

            Console.Out.WriteLine("    {");
            Console.Out.WriteLine($"      \"step\": {step.Step},");
            Console.Out.WriteLine($"      \"fault\": {Quoted(step.FaultName)},");
            Console.Out.WriteLine($"      \"thresholdBytes\": {Number(step.ThresholdBytes)},");
            Console.Out.WriteLine($"      \"firedAtBytes\": {Number(step.FiredAtBytes)},");
            Console.Out.WriteLine($"      \"tookEffect\": {Lower(step.TookEffect)},");
            Console.Out.WriteLine($"      \"reason\": {Quoted(FindingName(step.Finding))},");
            Console.Out.WriteLine($"      \"servedOperations\": {counters.ServedOperations},");
            Console.Out.WriteLine($"      \"refusedOperations\": {counters.RefusedOperations},");
            Console.Out.WriteLine($"      \"alteredBytes\": {counters.AlteredBytes},");
            Console.Out.WriteLine($"      \"delayedOperations\": {counters.DelayedOperations},");
            Console.Out.WriteLine($"      \"unflushedBytes\": {counters.UnflushedBytes},");
            Console.Out.WriteLine($"      \"flushedBytes\": {counters.FlushedBytes},");
            Console.Out.WriteLine($"      \"flushRequests\": {counters.FlushRequests},");
            Console.Out.WriteLine($"      \"frequencyCandidates\": {counters.FrequencyCandidates},");
            Console.Out.WriteLine($"      \"frequencyStrikes\": {counters.FrequencyStrikes}");
            Console.Out.WriteLine($"    }}{comma}");
        }

        Console.Out.WriteLine("  ],");
    }

    /// <summary>A step's finding as the report spells it, never as the enum happens to.</summary>
    /// <remarks>
    /// Written out for the reason StatusName is: these words travel in other people's pipelines,
    /// and a rename of the enum must not change the contract without anybody deciding to.
    /// </remarks>
    private static string FindingName(FaultStepFinding finding) => finding switch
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
    /// </remarks>
    private static string StatusName(VerdictStatus status) => status switch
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
