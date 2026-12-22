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
    private readonly DeviceLifetime lifetime;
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
        this.clock = clock;
        this.runLock = runLock;
        this.monitor = monitor;
        this.lifetime = new DeviceLifetime(narrator, interruption, executors, runLock);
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

        IReadOnlyList<TimelineStep> timeline = ReadTheTimeline(document);

        // 🔴 THE RULES THE SCENARIO RAISED, READ BEFORE ANY DEVICE EXISTS. A name that is not in the
        // catalogue ends the run here rather than being skipped: rule names are a closed vocabulary,
        // so a scenario asking to assert "data-integrety" would otherwise run with no assertion at all
        // and report success for a check nobody made. An entry that is no name at all - a list, a
        // block, an empty entry - is the same silent green by another route and ends it too (ADR-60).
        AssertionsReading assertions = RequestedAssertions.Read(document);

        if (assertions.AnythingWrong)
        {
            RefusalNarration.RefusedAssertions(narrator, assertions);
            return new RunResult(ExitCode.Config, null);
        }

        // ⚠️ SAID, NOT REFUSED. Raising a soft rule is the user's call - D5 puts the consequence axis
        // in their hands - but soft rules treated as hard are the source of the avalanche acceptance
        // criterion 7 exists to prevent, so the tool says so rather than letting it happen quietly.
        foreach (string soft in assertions.SoftRulesRaised)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.SoftRuleRaisedToAssertion, soft));
        }

        var judgement = new RunJudgement(document, meta, timeline, assertions.Raised);

        return launch is { } request
            ? LaunchOnADevice(request, document, timeline, meta?.Seed ?? 0, judgement)
            : Conclude(judgement, DeviceHold.None, LaunchStep.NotRequested, startedAt: null);
    }

    /// <summary>Reads the timeline and says what of it this run cannot carry out.</summary>
    /// <remarks>
    /// 🔴 SAYING WHY, not only that nothing happened: a named reason per step, instead of leaving the
    /// reader to guess whether the faults were unknown, the triggers unsupported or the tool broken.
    /// Before anything is started, so a person watching sees what this run can and cannot do before
    /// their own application takes over the screen.
    /// </remarks>
    private IReadOnlyList<TimelineStep> ReadTheTimeline(DocumentNode document)
    {
        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        RefusalNarration.TimelineRefusals(narrator, timeline);

        // An "apply" outside the timeline is a field the format does not have, so it arms nothing, and
        // it still counts as asked for (ADR-59). A run that then claimed it injected everything the
        // file asked for would be keeping quiet about it.
        int appliesOutsideTimeline = RequestedFaults.OutsideTimeline(document);

        if (appliesOutsideTimeline > 0)
        {
            narrator.Say(NarratorLine.Of(RunMessageKeys.ApplyOutsideTimeline, appliesOutsideTimeline));
        }

        return timeline;
    }

    /// <summary>Settles the launch a person asked for, and runs their application on the device.</summary>
    /// <remarks>
    /// 🔴 THE FILES, THEN THE MACHINE, THEN THE PERSON - OBS-118. The profile and the device section
    /// first, because they are wrong every time and a machine that is busy for now must not hide them.
    /// Then whether another run holds a device, so nobody approves a command that nothing would start.
    /// Then consent.
    ///
    /// ⚠️ THE PROPERTIES A DEVICE NEEDS STAY AFTER CONSENT, deliberately. That refusal is the one stop
    /// past the gate that touches nothing, and the command line tests stand on it: they show the
    /// consent screen and prove the gate opened with a scenario no device can be made from, on
    /// whatever machine runs them (LaunchProfileSurfaceTests).
    /// </remarks>
    private RunResult LaunchOnADevice(
        RequestedLaunch request,
        DocumentNode document,
        IReadOnlyList<TimelineStep> timeline,
        long seed,
        RunJudgement judgement)
    {
        // 🔴 THE PROFILE IS READ ONLY BECAUSE THE USER NAMED IT, never found. Searching beside the
        // scenario would let an archive carry one along, and then unpacking somebody's download would
        // be enough to hand them execution (ADR-31).
        LaunchPlan read = preparation.Read(request.Profile);

        if (read.Stop is { } unusable)
        {
            return StoppedBeforeAnyDevice(judgement, unusable);
        }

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

        // 🔴 THE FOLDER COMES FROM THE PROFILE, NEVER FROM THE SCENARIO - ADR-64. The device section
        // refuses a field of that name, so this line is the only way one arrives.
        LaunchProfile profile = read.Profile!;
        DeviceProperties device = profile.NamesAMountPath
            ? section.Properties! with { MountPath = profile.MountPath }
            : section.Properties!;

        // The answer binds nothing: the lock is taken for real just before the device is created, and a
        // run that gets in between is refused there with the same sentence.
        RunLockTaking asked = runLock.Ask();

        if (!asked.MayGoOn)
        {
            RunLockRefusal.Say(narrator, asked);
            return StoppedBeforeAnyDevice(judgement, ExitCode.Runtime);
        }

        if (preparation.Settle(profile, request.ConsentGivenInAdvance).Stop is { } refused)
        {
            return StoppedBeforeAnyDevice(judgement, refused);
        }

        (DeviceHold hold, LaunchStep launch, RunClockAnchor? startedAt) =
            HoldADeviceAndRun(profile, device, timeline, seed);

        return Conclude(judgement, hold, AnInterruptionWins(launch), startedAt);
    }

    /// <summary>
    /// Creates the device the scenario describes, holds it while the application runs,
    /// and releases it.
    /// </summary>
    /// <remarks>
    /// 🔴 THE DEVICE LIVES EXACTLY AS LONG AS THE APPLICATION. A device created and released around
    /// nothing tests nothing, and a device left attached after the application has gone is the tool
    /// breaking its own first rule with an artifact rather than with a sentence. How it is put down on
    /// every way out is <see cref="DeviceLifetime"/>'s.
    ///
    /// Consent and the question whether another run holds a device were settled before this was called.
    /// A refused launch therefore costs nothing: no device is created, no session is opened, and there
    /// is nothing to clean up after a person has said no.
    /// </remarks>
    /// <param name="seed">
    /// The scenario's seed, passed as a number rather than as the meta section it came from: this
    /// method makes no other use of meta, and handing it the whole section would let a later edit reach
    /// for the name or the description from a place whose job is holding a device.
    /// </param>
    private (DeviceHold Hold, LaunchStep Launch, RunClockAnchor? StartedAt) HoldADeviceAndRun(
        LaunchProfile profile, DeviceProperties device, IReadOnlyList<TimelineStep> timeline, long seed)
    {
        if (CreationNarration.PropertiesMissing(device, narrator))
        {
            return (DeviceHold.None, LaunchStep.StoppedAt(ExitCode.Data), null);
        }

        // After the properties a device needs, so a device that cannot be built is never warned about.
        HeldDeviceNarration.DeviceNoProgramWillFind(narrator, device);

        // 🔴 BUILT BEFORE THE DEVICE EXISTS - W10. A pure function of the document, so a schedule that
        // cannot be built never costs a device.
        //
        // 🔴 EVERY CARRIABLE STEP, NOT THE FIRST ONE. The timeline travels on beside the schedule so
        // the report can name each step, since a schedule deliberately carries no names (ADR-48) -
        // FaultStepEvidence pairs the two.
        //
        // 🔴 THE SEED GOES IN HERE AND NOWHERE ELSE. Every draw a run makes is a function of it, and
        // this is the one line that turns a scenario's seed into the numbers the device is handed - so
        // nothing below this point can make a random decision that a rerun would not repeat.
        FaultSchedule schedule = Timeline.ScheduleFor(timeline, seed);

        return lifetime.Hold<HeldDeviceRun, (DeviceHold, LaunchStep, RunClockAnchor?)>(
            device,
            openBeside: () => new HeldDeviceRun(narrator, interruption, applicationStart, clock, monitor),
            use: (held, run) =>
            {
                (DeviceHold hold, LaunchStep launch) = run.Use(held, device, profile, timeline, schedule);
                return (hold, launch, run.StartedAt);
            },
            stopped: stop => (DeviceHold.None, LaunchStep.StoppedAt(stop), null));
    }

    /// <summary>The launch with the code of an interruption, when the run was asked to end.</summary>
    /// <remarks>
    /// 🔴 ASKED AFTER THE RELEASE, NOT ONLY WHEN THE SIGNAL CAME - ADR-57. The application shares our
    /// console and can end from the same Ctrl+C before our handler runs (measured on the test machine),
    /// in which case the run went down the ordinary path. A tool failure keeps its code, because a
    /// device that stayed behind needs a repair 130 would deny.
    /// </remarks>
    private LaunchStep AnInterruptionWins(LaunchStep launch)
    {
        if (interruption.ExitCode is not { } interrupted)
        {
            return launch;
        }

        // The same race from the application's side: the launcher reported an ordinary end and the
        // sentence about it called the code the application's own. Measured with the console closed
        // (W11, P5). Said only when the request found the device held - one arriving after the
        // application had finished says nothing about the code it finished with.
        if (launch.Performed && !launch.EndedByInterruption
            && interruption.RequestedDuring == RunPhase.HoldingDevice)
        {
            narrator.Say(NarratorLine.Of(RunMessageKeys.ApplicationEndedAroundInterruption));
        }

        return launch with
        {
            Stop = ExitCodePrecedence.WithInterruption(launch.Stop ?? ExitCode.Ok, interrupted),
        };
    }

    /// <summary>The report a run owes when it declined to go on before a device existed.</summary>
    /// <remarks>
    /// 🔴 THE REPORT IS OWED ON EVERY SUCH WAY OUT. The scenario was read and the timeline was reported,
    /// and then the run stopped. Leaving the data channel empty would mean the only artifact a pipeline
    /// keeps says nothing about a run that did happen.
    /// </remarks>
    private RunResult StoppedBeforeAnyDevice(RunJudgement judgement, ExitCode stop) =>
        Conclude(judgement, DeviceHold.None, LaunchStep.StoppedAt(stop), startedAt: null);

    /// <summary>Judges the run, says what it came to unless it was stopped, and hands the report over.</summary>
    private RunResult Conclude(RunJudgement judgement, DeviceHold hold, LaunchStep launch, RunClockAnchor? startedAt)
    {
        RunReport report = judgement.Report(hold, launch, startedAt);

        // A run that was stopped has said why. What its faults came to would read as a finding.
        if (launch.Stop is null)
        {
            OutcomeNarration.Say(narrator, report);
        }

        return new RunResult(report.Code, report);
    }
}
