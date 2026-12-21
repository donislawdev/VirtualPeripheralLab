using System.Globalization;
using Vpl.Application.Consent;
using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Application.Runs;

/// <summary>
/// Runs a scenario and says what the run proved - the glossary's scenarioRun, the use case
/// behind `vpl run`.
/// </summary>
/// <remarks>
/// 🔴 THE DEVICE IS CREATED ONLY BECAUSE SOMETHING WILL USE IT - ADR-33. Its life is the
/// application's life, so with no launch requested there is no lifetime to hold one for, and
/// the run stays the reading it has always been: what this scenario would prove, creating
/// nothing.
///
/// In the application layer since A4a (architecture 1d). Every way it touches the world is a
/// port handed in - the narrator, the consent prompt, the executor factory, the launcher and
/// the interruption - so the same run serves the command line and, next, a screen, and a test
/// can drive the path with a device without creating one.
/// </remarks>
public sealed class ScenarioRun
{
    private readonly INarrator narrator;
    private readonly RunInterruption interruption;
    private readonly Func<ExecutorHandle> executors;
    private readonly LaunchPreparation preparation;
    private readonly ApplicationStart applicationStart;
    private readonly IRunClock clock;
    private readonly IRunLock runLock;
    private readonly IIoMonitor monitor;

    public ScenarioRun(
        INarrator narrator,
        RunInterruption interruption,
        Func<ExecutorHandle> executors,
        IApplicationLauncher launcher,
        IConsentPrompt consent,
        IRunClock clock,
        IRunLock runLock,
        IIoMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(interruption);
        ArgumentNullException.ThrowIfNull(executors);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(consent);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(runLock);
        ArgumentNullException.ThrowIfNull(monitor);

        this.narrator = narrator;
        this.interruption = interruption;
        this.executors = executors;
        this.clock = clock;
        this.runLock = runLock;
        this.monitor = monitor;
        this.preparation = new LaunchPreparation(narrator, consent);
        this.applicationStart = new ApplicationStart(narrator, launcher, interruption);
    }

    /// <summary>Runs an accepted scenario. The caller has read the file and refused what it could not.</summary>
    /// <param name="meta">
    /// What the scenario said about itself. Only the seed is used - to draw every random
    /// decision of the run, and for the report.
    /// </param>
    /// <param name="launch">The launch the person asked for, or null when they named no profile.</param>
    public RunResult Execute(DocumentNode document, ScenarioMeta? meta, RequestedLaunch? launch)
    {
        ArgumentNullException.ThrowIfNull(document);

        narrator.Say(NarratorLine.Of(ApplicationMessageKeys.ScenarioAccepted));

        // 🔴 SAYING WHY, not only that nothing happened. Until now this command
        // reported "3 requested, 0 injected" and left the reader to guess whether the
        // faults were unknown, the triggers unsupported, or the tool simply broken.
        // Reading the timeline turns that silence into a named reason per step.
        //
        // Read BEFORE anything is started, so that a person watching sees what this run
        // can and cannot do before their own application takes over the screen.
        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        RefusalNarration.TimelineRefusals(narrator, timeline);

        // 🔴 SAID HERE, BEFORE ANYTHING STARTS, FOR THE SAME REASON - ADR-59. An "apply" outside
        // the timeline is a field the format does not have, so it arms nothing, and it still
        // counts as asked for: a run that then claimed it injected everything the file asked
        // for would be keeping quiet about it.
        int appliesOutsideTimeline = RequestedFaults.OutsideTimeline(document);

        if (appliesOutsideTimeline > 0)
        {
            narrator.Say(NarratorLine.Of(RunMessageKeys.ApplyOutsideTimeline, appliesOutsideTimeline));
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
            RefusalNarration.RefusedAssertions(narrator, assertions);
            return new RunResult(ExitCode.Config, null);
        }

        // ⚠️ SAID, NOT REFUSED. Raising a soft rule is the user's call - D5 puts the
        // consequence axis in their hands - but soft rules treated as hard are the
        // source of the avalanche acceptance criterion 7 exists to prevent, so the tool
        // says so rather than letting it happen quietly.
        foreach (string soft in assertions.SoftRulesRaised)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.SoftRuleRaisedToAssertion, soft));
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
        LaunchStep launchStep = LaunchStep.NotRequested;
        DeviceHold hold = DeviceHold.None;
        RunClockAnchor? runClock = null;

        if (launch is { } request)
        {
            // 🔴 THE REPORT IS OWED ON EVERY WAY OF STOPPING BEFORE A DEVICE EXISTS. The scenario
            // was read and the timeline was reported, and then the run declined to go on. Leaving
            // the data channel empty would mean the only artifact a pipeline keeps says nothing
            // about a run that did happen, which is inviolable rule 1 read one artifact too
            // shallowly.
            RunResult StoppedBeforeAnyDevice(ExitCode stop)
            {
                IReadOnlyList<Verdict> stoppedVerdicts = VerdictsFor(FaultProof.NothingAsked());
                return new RunResult(stop, new RunReport(
                    stop, OutcomeOf(0, stoppedVerdicts), LaunchStep.StoppedAt(stop), hold,
                    StepsOf(hold), stoppedVerdicts, meta));
            }

            // 🔴 THE FILES, THEN THE MACHINE, THEN THE PERSON - OBS-118. The profile and the device
            // section first, because they are wrong every time and a machine that is busy for now
            // must not hide them. Then whether another run holds a device, so nobody approves a
            // command that nothing would start. Then consent.
            //
            // ⚠️ THE PROPERTIES A DEVICE NEEDS STAY AFTER CONSENT, deliberately. That refusal is
            // the one stop past the gate that touches nothing, and the command line tests stand on
            // it: they show the consent screen and prove the gate opened with a scenario no device
            // can be made from, on whatever machine runs them (LaunchProfileSurfaceTests).
            LaunchPlan read = preparation.Read(request.Profile);

            if (read.Stop is { } unusable)
            {
                return StoppedBeforeAnyDevice(unusable);
            }

            // 🔴 THE DEVICE IS CREATED ONLY BECAUSE SOMETHING WILL USE IT - ADR-33. Its
            // life is the application's life, so with no application there is no lifetime
            // to hold one for, and a run without a profile stays the reading it has always
            // been: what this scenario would prove, creating nothing.
            DeviceReadResult section = DeviceSection.Read(document);

            if (section.IsMissing)
            {
                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceSectionMissing));
                return new RunResult(ExitCode.Config, null);
            }

            if (!section.IsAccepted)
            {
                RefusalNarration.DeviceRefusal(narrator, section);
                return new RunResult(section.RefusalExitCode, null);
            }

            // 🔴 THE FOLDER COMES FROM THE PROFILE, NEVER FROM THE SCENARIO - ADR-64. The device
            // section refuses a field of that name, so this line is the only way one arrives.
            LaunchProfile profile = read.Profile!;
            DeviceProperties properties = profile.NamesAMountPath
                ? section.Properties! with { MountPath = profile.MountPath }
                : section.Properties!;

            // 🔴 ANOTHER RUN HOLDING A DEVICE, ASKED BEFORE THE COMMAND IS SHOWN - OBS-118. The
            // answer binds nothing: the lock is taken for real just before the device is created,
            // and a run that gets in between is refused there with the same sentence.
            RunLockTaking asked = runLock.Ask();

            if (!asked.MayGoOn)
            {
                RunLockRefusal.Say(narrator, asked);
                return StoppedBeforeAnyDevice(ExitCode.Runtime);
            }

            LaunchPlan settled = preparation.Settle(profile, request.ConsentGivenInAdvance);

            if (settled.Stop is { } refused)
            {
                return StoppedBeforeAnyDevice(refused);
            }

            (hold, launchStep, runClock) = HoldADeviceAndRun(
                profile, properties, timeline, meta?.Seed ?? 0);

            // 🔴 ASKED AFTER THE RELEASE, NOT ONLY WHEN THE SIGNAL CAME - ADR-57. The
            // application shares our console and can end from the same Ctrl+C before our
            // handler runs (measured on the test machine), in which case everything above
            // went down the ordinary path. A tool failure keeps its code, because a device
            // that stayed behind needs a repair 130 would deny.
            if (interruption.ExitCode is { } interrupted)
            {
                // The same race from the application's side: it ended of the signal before
                // our handler ran, so the launcher reported an ordinary end and the sentence
                // above called the code its own. Measured with the console closed (W11, P5).
                // Said only when the request found the device held - one arriving after the
                // application had finished says nothing about the code it finished with.
                if (launchStep.Performed && !launchStep.EndedByInterruption
                    && interruption.RequestedDuring == RunPhase.HoldingDevice)
                {
                    narrator.Say(NarratorLine.Of(RunMessageKeys.ApplicationEndedAroundInterruption));
                }

                launchStep = launchStep with
                {
                    Stop = ExitCodePrecedence.WithInterruption(launchStep.Stop ?? ExitCode.Ok, interrupted),
                };
            }

            if (launchStep.Stop is { } stop)
            {
                IReadOnlyList<Verdict> stoppedVerdicts = VerdictsFor(hold.Proof);
                return new RunResult(stop, new RunReport(
                    stop, OutcomeOf(hold.FaultsInjected, stoppedVerdicts), launchStep, hold,
                    StepsOf(hold), stoppedVerdicts, meta) { Clock = runClock });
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
            StepsThatTookEffect(outcome, steps, hold);
        }

        // The single sentence names every category of incomplete success, not only the
        // one the exit code carries. A sentence listing just the loudest category is
        // true and still leaves a false impression of how much was examined.
        //
        // 🔴 THREE SENTENCES, ONE PER ANSWER (ClosingSentence). A run whose fault bit somebody's
        // application must not be told it proved nothing - the tool would be understating its
        // own evidence - and neither must a scenario that asks for no fault, where nothing was
        // meant to be proved.
        //
        // 🔴 THE SENTENCE ABOUT A FAULT SPEAKS OF THE DEVICE - B03, W14. The counters behind it
        // hold formatting, the system's own writes and any other program as well as the
        // application, and until the input-output monitor can tell those apart (P7-0) the
        // sentence claims what the evidence carries and no more.
        narrator.Say(NarratorLine.Of(ClosingSentence(outcome)));

        BlockedRules(verdicts);

        return new RunResult(code, new RunReport(code, outcome, launchStep, hold, steps, verdicts, meta) { Clock = runClock });
    }

    /// <summary>The one sentence that says what the scenario's faults came to.</summary>
    /// <remarks>
    /// A step the reader refused still counts as asked for (RequestedFaults), so a scenario whose
    /// every step was refused gets "proved nothing", never the sentence for a scenario that asked
    /// for no fault at all.
    /// </remarks>
    private static string ClosingSentence(RunOutcome outcome) =>
        outcome.FaultsInjected > 0 ? ApplicationMessageKeys.FaultTookEffectOnTheDevice
        : outcome.FaultsRequested == 0 ? ApplicationMessageKeys.ScenarioAsksForNoFault
        : ApplicationMessageKeys.ScenarioProvedNothing;

    /// <summary>Says how many requested faults took effect, and one sentence for every step the device carried.</summary>
    /// <remarks>
    /// Refused steps get no second sentence here - the reader named each of them, with every
    /// reason, before the device existed. A step that took effect is said with what it did, in
    /// the line the result card shows beside it (FaultStepEffect), because a count alone does not
    /// tell a delay of one operation from a delay of a thousand.
    /// </remarks>
    private void StepsThatTookEffect(
        RunOutcome outcome, IReadOnlyList<FaultStepEvidence> steps, DeviceHold hold)
    {
        long mediumBytesWritten = hold.MediumBytesWritten;

        narrator.Say(NarratorLine.Of(
            RunMessageKeys.StepsTookEffect, outcome.FaultsInjected, outcome.FaultsRequested));

        foreach (FaultStepEvidence step in steps)
        {
            string fault = step.FaultName ?? "-";
            string threshold = step.ThresholdBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";
            string firedAt = step.FiredAtBytes?.ToString(CultureInfo.InvariantCulture) ?? "-";

            NarratorLine? line = step.Finding switch
            {
                FaultStepFinding.TookEffect when FaultStepEffect.Of(step, hold) is { } effect => NarratorLine.Of(
                    RunMessageKeys.StepTookEffect, step.Step, fault, effect),
                FaultStepFinding.ThresholdNotReached => NarratorLine.Of(
                    RunMessageKeys.StepThresholdNotReached, step.Step, fault, threshold,
                    mediumBytesWritten.ToString(CultureInfo.InvariantCulture)),
                FaultStepFinding.SwitchNotCompleted => NarratorLine.Of(
                    RunMessageKeys.StepSwitchNotCompleted, step.Step, fault, threshold),
                FaultStepFinding.ReplacedBeforeAnyOperation => NarratorLine.Of(
                    RunMessageKeys.StepReplacedBeforeAnyOperation, step.Step, fault, firedAt),
                FaultStepFinding.NoEffect => NarratorLine.Of(
                    RunMessageKeys.StepNoEffect, step.Step, fault, firedAt),
                FaultStepFinding.NotArmed => NarratorLine.Of(
                    RunMessageKeys.StepNotArmed, step.Step, fault),
                _ => null,
            };

            if (line is { } said)
            {
                narrator.Say(said);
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
    /// saying them would bury the ones that matter.
    /// </remarks>
    private void BlockedRules(IReadOnlyList<Verdict> verdicts)
    {
        foreach (Verdict verdict in verdicts)
        {
            if (verdict.Status == VerdictStatus.Blocked)
            {
                narrator.Say(NarratorLine.Of(
                    ApplicationMessageKeys.RuleCouldNotBeJudged,
                    verdict.RuleName,
                    NarratorLine.Of(verdict.ReasonKey)));
            }
        }
    }

    /// <summary>
    /// Creates the device the scenario describes, holds it while the application runs,
    /// and releases it.
    /// </summary>
    /// <remarks>
    /// 🔴 THE DEVICE LIVES EXACTLY AS LONG AS THE APPLICATION, which is the whole shape
    /// of this use case and the reason the two are in one method. A device created and
    /// released around nothing tests nothing, and a device left attached after the
    /// application has gone is the tool breaking its own first rule with an artifact
    /// rather than with a sentence.
    ///
    /// 🔴 EVERY WAY OUT AFTER CREATION RELEASES THE DEVICE, AND SINCE W11 THAT IS A
    /// MECHANISM. Everything that can go wrong AS A VALUE after the device exists - the
    /// layout, the fault, the application - is carried in that value and answered after
    /// the release. A SingleRelease and a `finally` hold the lifetime, the last resort
    /// covers other threads, and an interruption ends the application and comes back here
    /// to release - ADR-57.
    ///
    /// Consent and the question whether another run holds a device were settled before this
    /// was called. A refused launch therefore costs
    /// nothing: no device is created, no session is opened, and there is nothing to
    /// clean up after a person has said no.
    /// </remarks>
    /// <param name="seed">
    /// The scenario's seed, passed as a number rather than as the meta section it came
    /// from. This method makes no other use of meta, and handing it the whole section
    /// would let a later edit reach for the name or the description from a place whose
    /// job is holding a device.
    /// </param>
    private (DeviceHold Hold, LaunchStep Launch, RunClockAnchor? Clock) HoldADeviceAndRun(
        LaunchProfile profile,
        DeviceProperties device,
        IReadOnlyList<TimelineStep> timeline,
        long seed)
    {
        // Refused before anything is started, and it names every missing property at
        // once rather than one per run.
        if (device.MissingForCreation.Count > 0)
        {
            narrator.Say(NarratorLine.Of(
                DeviceRefusalKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
            return (DeviceHold.None, LaunchStep.StoppedAt(ExitCode.Data), null);
        }

        // 🔴 SAID, NOT REFUSED, AND SAID BEFORE THE DEVICE EXISTS. A device a program saving files
        // cannot find leaves such a program working somewhere else, and the run then reads as an
        // application that coped with every fault. A program writing to the disk directly is a
        // real target, so the run goes on. Said after the properties a device needs, so a device
        // that cannot be built is never warned about.
        string? unreachable = device.VolumeReach switch
        {
            VolumeReach.NoVolume => ApplicationMessageKeys.DeviceWithoutVolume,
            VolumeReach.NoPath => ApplicationMessageKeys.DeviceWithoutPath,
            _ => null,
        };

        if (unreachable is not null)
        {
            narrator.Say(NarratorLine.Of(unreachable));
        }

        // 🔴 BUILT BEFORE THE DEVICE EXISTS - W10. A pure function of the document, and until
        // 2026-10-26 it ran after creation: a timeline the reader let through out of order made
        // FaultSchedule.Of throw with a device attached and nothing left to release it. The
        // reader no longer lets one through, and this order means a schedule that cannot be
        // built never costs a device either way.
        //
        // 🔴 EVERY CARRIABLE STEP, NOT THE FIRST ONE. The timeline travels on beside the
        // schedule so the report can name each step, since a schedule deliberately carries no
        // names (ADR-48) - FaultStepEvidence pairs the two.
        //
        // 🔴 THE SEED GOES IN HERE AND NOWHERE ELSE. Every draw a run makes is a function
        // of it, and this is the one line that turns a scenario's seed into the numbers
        // the device is handed - so nothing below this point can make a random decision
        // that a rerun would not repeat. Meta is mandatory (ADR-52), so the seed is
        // always there to give.
        FaultSchedule schedule = Timeline.ScheduleFor(timeline, seed);

        // 🔴 REFUSED ONCE A REQUEST TO END HAS ARRIVED - ADR-57, the same gate the create
        // command has. The surface is ending the process because nothing exists yet.
        if (!interruption.TryEnter(RunPhase.CreatingDevice))
        {
            return (DeviceHold.None,
                LaunchStep.StoppedAt(interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted)), null);
        }

        // 🔴 THE RUN LOCK, BEFORE ANYTHING IS BUILT - ADR-67 point 4. A second run on this machine is
        // refused here, with a sentence, instead of colliding on the port halfway through creation.
        // Declared before the executor's lifetime, so it is let go of last - after the release.
        RunLockTaking taking = runLock.TryTake();

        if (taking.Hold is not { } lockHeld)
        {
            RunLockRefusal.Say(narrator, taking);
            return (DeviceHold.None, LaunchStep.StoppedAt(ExitCode.Runtime), null);
        }

        using IDisposable runLockHeld = lockHeld;

        // The run's one clock starts here, with the lock held and nothing built yet (ADR-67 point 3).
        RunClockAnchor runClock = clock.Start();

        var runId = new RunId(Guid.NewGuid());
        ExecutorHandle handle = executors();
        using IDisposable lifetime = handle.Lifetime;

        // Declared before the device exists, so the last resort registered with the release can close
        // it too, and disposed before the executor's lifetime and the run lock: the lock covers the
        // monitor's session as well as the device (ADR-67 point 4).
        using var monitoring = new RunMonitoring(monitor);

        // 🔴 THE RELEASE IS REGISTERED INSIDE THE CREATION, the moment the executor answers -
        // OBS-108. A process ending while the device is being created waits for this scope,
        // takes the release registered in it and asks the run to go no further than that, so
        // the run itself goes straight to its own release below.
        CreateOutcome created;
        GuardedDeviceExecutor? guarded = null;
        SingleRelease? release = null;

        using (LastResort.CreationUnderWay(() => interruption.Request(InterruptionSource.System)))
        {
            created = handle.Executor.Create(device);

            if (created.Succeeded)
            {
                // The claim is minted HERE, from what the system reported, and the guard is built
                // around it. Everything below this line is checked against it.
                var claim = new DeviceClaim(runId, created.Device);
                guarded = new GuardedDeviceExecutor(handle.Executor, runId, [claim]);

                // 🔴 FROM HERE THE DEVICE EXISTS, AND IT IS RELEASED ON EVERY WAY OUT - W11. The
                // ordinary path releases inside UseTheDevice. An exception releases in the
                // `finally` before the entry point reports it. A failure on another thread, or the
                // process ending, releases through the last resort. All three go through one
                // SingleRelease, so whichever comes second waits for the first and nothing is torn
                // down twice.
                GuardedDeviceExecutor holding = guarded;
                release = new SingleRelease(() => holding.Release(created.Device));
                SingleRelease single = release;

                // The device goes first: it is the one thing a person cannot put right by hand. The
                // monitor's session after it, which does nothing while the monitor has not started.
                LastResort.Register(() =>
                {
                    IReadOnlyList<string> said = DeviceRelease.SentencesAbout(single, narrator);
                    monitoring.Dispose();
                    return said;
                });
            }
        }

        CreationNarration.Leftovers(created, handle.Readings, narrator);

        if (guarded is null || release is null)
        {
            // 🔴 THE ARGUMENT IS PASSED HERE TOO, and it was missing until 2026-09-03.
            // One of the sentences behind these keys names the properties a scenario left
            // out, so the version without an argument printed "The scenario does not say: {0}."
            // Unreachable today - missing properties are refused above - and this project
            // has measured enough latent defects of exactly this shape to stop treating
            // unreachable as harmless.
            narrator.Say(NarratorLine.Of(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            CreationNarration.EvidenceOfAFailedCreation(handle.Readings, narrator);
            return (DeviceHold.None, LaunchStep.StoppedAt(created.ExitCode), null);
        }

        try
        {
            (DeviceHold held, LaunchStep launched) = UseTheDevice(
                profile, device, timeline, schedule, handle.Readings, created, guarded, release, monitoring);
            return (held, launched, runClock);
        }
        finally
        {
            DeviceRelease.ReleaseIfStillHeld(release, interruption, narrator);
        }
    }

    /// <summary>Where the held device stands, as the sentence a person points their application by.</summary>
    /// <remarks>
    /// 🔴 READ FROM THE PARTITION, NEVER ECHOED FROM THE REQUEST. With "auto" nobody knows the letter
    /// before creation, and a named one or a folder can have failed - and this is the one sentence a
    /// person acts on while the run goes on. It costs a system query each, once per run, before the
    /// application starts.
    ///
    /// Nothing when nothing was asked: a device without a volume, or a volume without a letter or a
    /// folder, was named a moment ago, before the device existed. A letter or a folder that was asked
    /// for and is not there is said, because it is a surprise.
    ///
    /// The folder came from a file, so it travels in the form that cannot rewrite a terminal.
    /// </remarks>
    private static NarratorLine? WhereTheDeviceStands(DeviceProperties device, IDeviceReadings readings)
    {
        char? letter = readings.AssignedDriveLetter;
        string? folder = readings.MountPath;

        return (letter, folder) switch
        {
            ({ } drive, { } path) => NarratorLine.Of(
                ApplicationMessageKeys.DeviceFoundAtLetterAndInFolder, drive, VerbatimDisplay.Of(path).Source),
            ({ } drive, null) => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundAtLetter, drive),
            (null, { } path) => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundInFolder, VerbatimDisplay.Of(path).Source),
            _ when device.VolumeReach == VolumeReach.ByPath => NarratorLine.Of(ApplicationMessageKeys.DeviceFoundNowhere),
            _ => null,
        };
    }

    /// <summary>
    /// Lays the held device out, arms it, runs the application, reads what happened and
    /// releases the device.
    /// </summary>
    /// <remarks>
    /// Split off so that the lifetime around it - the single release and the `finally` -
    /// reads as one screen rather than wrapping three hundred lines in a block.
    /// </remarks>
    private (DeviceHold Hold, LaunchStep Launch) UseTheDevice(
        LaunchProfile profile,
        DeviceProperties device,
        IReadOnlyList<TimelineStep> timeline,
        FaultSchedule schedule,
        IDeviceReadings readings,
        CreateOutcome created,
        GuardedDeviceExecutor guarded,
        SingleRelease release,
        RunMonitoring monitoring)
    {
        LaunchStep launch;

        // Where the application period opens - ADR-66. Null until the application is started.
        FaultCounters? countersAtStart = null;
        long bytesAtStart = 0;

        // 🔴 REFUSED WHEN A REQUEST ARRIVED WHILE THE DEVICE WAS BEING CREATED - ADR-57.
        // Creation could not be stopped halfway, so it finished. Now nothing is laid out,
        // armed or started, and the run goes straight to the release below with the
        // interruption as its stop.
        if (!interruption.TryEnter(RunPhase.HoldingDevice))
        {
            launch = LaunchStep.StoppedAt(interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted));
        }
        else
        {
            WriteOutcome cleared = LayoutClearing.ClearLayout(guarded, created.Device, device);

            // 🔴 THE MONITOR STARTS ONCE THE VOLUME EXISTS AND BEFORE ANY FAULT IS ARMED - architecture
            // 5e. It recognises our files by the volume's kernel name, which the layout creates, and an
            // operation the application makes after the first switch must not be missed. The start
            // waits for the session's first delivery, about a second (probe a4b2, 2026-12-09).
            if (cleared.Succeeded)
            {
                monitoring.Start(new IoMonitorTarget(readings.VolumeDeviceName, Environment.ProcessId));
            }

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
                    narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
                    armingRefused = injected.ExitCode;
                }
            }

            if (!cleared.Succeeded)
            {
                narrator.Say(NarratorLine.Of(cleared.MessageKey ?? string.Empty));
                launch = LaunchStep.StoppedAt(cleared.ExitCode);
            }
            else if (armingRefused is { } refused)
            {
                narrator.Say(NarratorLine.Of(RunMessageKeys.ApplicationNotStartedArmingFailed));
                launch = LaunchStep.StoppedAt(refused);
            }
            else
            {
                // 🔴 THE DEVICE IS NOW ALIVE AND ARMED. From here to the release, nothing returns.
                narrator.Say(NarratorLine.Of(
                    ApplicationMessageKeys.DeviceHeldForApplication, created.Device.Value));

                if (WhereTheDeviceStands(device, readings) is { } where)
                {
                    narrator.Say(where);
                }

                // 🔴 THE LAST THING BEFORE THE APPLICATION - ADR-66. Formatting, the mount, arming
                // and the readings above all happened already, so the period holds the application
                // and whatever the system does beside it, and nothing this run did itself.
                countersAtStart = FaultCounters.ReadFrom(guarded);
                bytesAtStart = guarded.MediumBytesWritten;

                launch = applicationStart.Start(profile);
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
        RunInstant evidenceClosedAt = clock.Now();
        FaultCounters counters = closed.Counters;

        // Only for an application that really ran. One refused, stopped before it or unable to
        // start has no period, and a zero here would say it ran and left the device alone.
        ApplicationPeriod? period = launch.Performed && countersAtStart is { } atStart
            ? ApplicationPeriod.Between(atStart, bytesAtStart, closed)
            : null;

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
        char? driveLetter = readings.AssignedDriveLetter;

        // The folder goes the same way and for the same reason (ADR-64).
        string? mountPath = readings.MountPath;

        _ = interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = release.Release();
        RunInstant releasedAt = clock.Now();

        // 🔴 THE MONITOR LISTENS UNTIL THE DEVICE IS GONE - ADR-62. The system writes an application's
        // cached data seconds after the application ended (M2c), and only the release says nothing
        // more can reach the device. The stop waits for the session's last delivery, about a second
        // and a half (probe a4b2).
        MonitorEvidence? watched = monitoring.Stop(new MonitorConclusion(launch.Process, evidenceClosedAt, releasedAt));

        foreach (string residue in released.ResidueMessageKeys)
        {
            narrator.Say(NarratorLine.Of(residue));
        }

        // Evidence after the sentence: a release that threw names itself in the residue
        // above, and this is the part only the exception knows.
        if (release.FailureDetail.Length > 0)
        {
            narrator.Say(NarratorLine.Verbatim(release.FailureDetail));
        }

        if (deferredProblem is not null)
        {
            narrator.Say(NarratorLine.Of(deferredProblem));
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
            // PLACEHOLDER. This use case arms a fault, hands the device to somebody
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
                lastPeriod.FlushRequests))
        {
            MountPath = mountPath,
            FaultFreeBytes = closed.FaultFreeBytes,
            ApplicationPeriod = period,
            EvidenceClosedAt = evidenceClosedAt,
            ReleasedAt = releasedAt,
            Monitor = watched,
        };

        // 🔴 THE VOLUME WAS FULLER THAN THE SCENARIO ASKED, SAID RATHER THAN LEFT IN A NUMBER -
        // ADR-65 point 5. The fault is armed with no ballast at all, which is the state the
        // scenario wanted, and a reader comparing freeBytes with faultFreeBytes would otherwise
        // have to guess whether the tool filled too much or found it that way. A ballast leaves
        // the requested amount rounded UP to a cluster, so a read back below the request can
        // only mean the volume was already past it.
        if (closed.FaultFreeBytes is { } free
            && timeline.LastOrDefault(step => step.IsCarriable && step.Kind == FaultKind.NoSpace) is { } noSpace
            && free < noSpace.Parameters.FreeBytes)
        {
            narrator.Say(NarratorLine.Of(
                RunMessageKeys.VolumeWasAlreadyFuller,
                free.ToString(CultureInfo.InvariantCulture),
                noSpace.Parameters.FreeBytes.ToString(CultureInfo.InvariantCulture)));
        }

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
            WhatTheDeviceDidWhileTheApplicationRan(period);
            WhatTheMonitorSaw(watched, launch, period);
            return (hold, launch with { Stop = released.ExitCode });
        }

        // 🔴 WHETHER THE APPLICATION RAN DECIDES THE SENTENCE - OBS-124. Every way here that started
        // nothing (a stop during creation, a layout or arming that failed, a program that would not
        // start) releases the device the ordinary way, and "after the application ended" told each
        // of them a program had run.
        narrator.Say(NarratorLine.Of(launch.Performed
            ? ApplicationMessageKeys.DeviceReleasedAfterApplication
            : ApplicationMessageKeys.DeviceReleasedWithoutApplication));
        WhatTheDeviceDidWhileTheApplicationRan(period);
        WhatTheMonitorSaw(watched, launch, period);

        return (hold, launch);
    }

    /// <summary>Says what the application's own processes did on the device, or why the monitor cannot say - ADR-62.</summary>
    /// <remarks>
    /// 🔴 THE ANSWER THE DEVICE'S COUNTERS COULD NOT GIVE (OBS-117). Those count every program, Windows
    /// included, and these count the application's tree alone. So "the application's processes did
    /// nothing here" is said even while the device was busy, and is not repeated when the device itself
    /// saw nothing, which the sentence before already said.
    ///
    /// A monitor that saw less than everything says so first, with the reasons as the report spells
    /// them and the system's own words, and the numbers after it are then the least that happened.
    /// Nothing is said about an application the monitor never saw start: nothing is its.
    /// </remarks>
    private void WhatTheMonitorSaw(MonitorEvidence? watched, LaunchStep launch, ApplicationPeriod? period)
    {
        if (watched is null)
        {
            return;
        }

        string reasons = string.Join(", ", watched.CoverageReasons.Select(MonitorWords.Of));

        if (watched.Coverage != MonitorCoverage.Complete)
        {
            narrator.Say(NarratorLine.Of(
                watched.Coverage == MonitorCoverage.NotStarted
                    ? ApplicationMessageKeys.MonitorNotStarted
                    : ApplicationMessageKeys.MonitorIncomplete,
                reasons));

            if (watched.Problem.Length > 0)
            {
                narrator.Say(NarratorLine.Verbatim(watched.Problem));
            }

            if (watched.Coverage == MonitorCoverage.NotStarted)
            {
                return;
            }
        }

        if (!launch.Performed || watched.CoverageReasons.Contains(MonitorCoverageReason.RootNotSeen))
        {
            return;
        }

        ApplicationOnDevice onDevice = watched.OnDevice;

        if (onDevice.DeviceLeftAlone)
        {
            if (period is not { DeviceUntouched: true })
            {
                narrator.Say(NarratorLine.Of(ApplicationMessageKeys.MonitorApplicationNothingOnDevice));
            }

            return;
        }

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.MonitorApplicationOnDevice,
            onDevice.BytesWritten.ToString(CultureInfo.InvariantCulture),
            onDevice.FilesWritten.ToString(CultureInfo.InvariantCulture),
            onDevice.BytesRead.ToString(CultureInfo.InvariantCulture),
            onDevice.FailedOperations.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Says what the device did while the application ran, or that nothing reached it - ADR-66.</summary>
    /// <remarks>
    /// 🔴 THE NUMBERS ARE SAID WITH WHAT THEY CANNOT SHOW. The device counts every program, and
    /// Windows reads and writes on it by itself (OBS-117), so a person reading "7 operations" next
    /// to an application that saved elsewhere must not take them for the application's. No
    /// threshold decides between the two sentences: zero is the one number that needs none.
    ///
    /// Nothing at all is the finding that tells "the fault did not bite" apart from "the
    /// application was saving somewhere else", and the two send a person to opposite repairs.
    /// It is asked of the application's period, not of the whole run: the whole run holds the
    /// formatting and the mount, so on a device with a file system it never comes down to zero.
    /// </remarks>
    private void WhatTheDeviceDidWhileTheApplicationRan(ApplicationPeriod? period)
    {
        if (period is not { } measured)
        {
            return;
        }

        if (measured.DeviceUntouched)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceNeverUsedByApplication));
            return;
        }

        narrator.Say(NarratorLine.Of(
            ApplicationMessageKeys.DeviceUsedWhileApplicationRan,
            measured.Counters.ServedOperations.ToString(CultureInfo.InvariantCulture),
            measured.Counters.RefusedOperations.ToString(CultureInfo.InvariantCulture),
            measured.MediumBytesWritten.ToString(CultureInfo.InvariantCulture)));
    }
}
