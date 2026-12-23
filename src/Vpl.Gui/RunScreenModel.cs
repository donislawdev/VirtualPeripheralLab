using System.Globalization;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Storage;
using Vpl.Application.Runs;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Gui;

/// <summary>What the run screen got back from reading a scenario.</summary>
/// <param name="StatusKey">Translation key for the line under the scenario row. Never a sentence.</param>
/// <param name="Path">The path that was read, so the screen can tell when the field names another file.</param>
/// <param name="Document">The scenario to run, or null when there is nothing to run.</param>
/// <param name="Meta">What the scenario said about itself - the seed goes into the run, the name and description onto the screen.</param>
/// <param name="Device">
/// The device the scenario describes, or null when its section is missing or refused - which the run
/// says in its log. Read only so the screen can say whether a program saving files will find it.
/// </param>
public sealed record RunScenarioOutcome(
    string StatusKey, string? Path, DocumentNode? Document, ScenarioMeta? Meta, DeviceProperties? Device = null)
{
    /// <summary>True when there is a scenario to run.</summary>
    public bool CanRun => this.Document is not null;
}

/// <summary>What the run screen's activity badge says about the run under way.</summary>
public enum RunActivity
{
    /// <summary>No run is under way. The badge is not shown.</summary>
    None,

    /// <summary>The run is getting ready or creating the device. Nothing works on it yet.</summary>
    Starting,

    /// <summary>The application works on the device, or a run without one reads the scenario.</summary>
    Working,

    /// <summary>Somebody asked the run to stop, and the application and device are being put down.</summary>
    Stopping,

    /// <summary>The application ended by itself and the device is being released.</summary>
    Finishing,
}

/// <summary>One fact about a finished run: what it is, and its value, both ready to show.</summary>
/// <remarks>
/// A record of its own rather than the device plan's row, although both have a field and a
/// value and one template draws both. The plan's row is a glossary term, and borrowing it for
/// facts that are not part of any device plan would teach the type a second meaning.
/// </remarks>
public sealed record RunFactRow(string Field, string Value);

/// <summary>One rule's verdict as the run screen lists it.</summary>
/// <param name="Status">What the rule came out as.</param>
/// <param name="RuleName">The rule's catalogue name, never translated.</param>
/// <param name="Reason">Why, already in the screen's language. Empty when there is nothing to add.</param>
public sealed record VerdictRow(VerdictStatus Status, string RuleName, string Reason);

/// <summary>Everything the result card shows, already in the screen's language.</summary>
/// <param name="Tone">Which verdict colour and mark the headline wears - see <see cref="RunScreenModel.ToneOf"/>.</param>
/// <param name="CanSave">
/// Whether there is a report to save. A run stopped before it accepted the scenario writes none,
/// on the command line too, so the card offers nothing to save rather than an empty file.
/// </param>
public sealed record RunResultModel(
    VerdictStatus Tone,
    string Headline,
    string Explanation,
    IReadOnlyList<RunFactRow> Facts,
    IReadOnlyList<VerdictRow> Verdicts,
    bool CanSave);

/// <summary>
/// What the run screen shows, worked out without a window - the interface rule that a screen
/// holds state and hands the thinking to a type that can be called without the toolkit.
/// </summary>
public static class RunScreenModel
{
    /// <summary>
    /// The verdict colour and mark the whole run's headline wears.
    /// </summary>
    /// <remarks>
    /// 🔴 RED ONLY FOR A FAILURE THAT WAS PROVEN, and that is the point of the mapping. Exit code
    /// 10 is the one that says the application under test broke a rule raised to an assertion -
    /// the one a person must go and fix in their own program. Every other code that is not 0
    /// says "draw no conclusion from this run": the tool failed, the file was wrong, a fault did
    /// not take, the run was stopped. Painting those red would tell somebody their application
    /// failed when nobody found out whether it did, so they wear the blocked amber and its "!".
    /// Green is 0 alone. Grey never appears here: a run always says something.
    ///
    /// The order of precedence between codes (verdict catalogue section 8) is decided where the
    /// code is chosen. This only reads the code that won.
    /// </remarks>
    public static VerdictStatus ToneOf(ExitCode code) => code switch
    {
        ExitCode.Ok => VerdictStatus.Passed,
        ExitCode.AssertionFailed => VerdictStatus.Failed,
        _ => VerdictStatus.Blocked,
    };

    /// <summary>
    /// The headline and the sentence under it for a finished run.
    /// </summary>
    /// <remarks>
    /// A run with no application is its own case whatever code it ended with, because that run
    /// was never going to inject anything: it read the scenario and said what it could prove.
    /// Telling such a person that "a fault was not injected" would be true and would read as a
    /// failure of something they never asked for. Only a code that says the reading itself went
    /// wrong (the file, the tool, a refusal) keeps its own headline.
    /// </remarks>
    public static (string Headline, string Explanation) HeadlineKeysOf(ExitCode code, bool launchRequested) => code switch
    {
        ExitCode.Ok when !launchRequested => (UiStrings.RunReadOnlyHeadline, UiStrings.RunReadOnlyExplanation),
        ExitCode.NotEvaluable or ExitCode.FaultNotInjected when !launchRequested
            => (UiStrings.RunReadOnlyHeadline, UiStrings.RunReadOnlyExplanation),
        ExitCode.Ok => (UiStrings.RunOkHeadline, UiStrings.RunOkExplanation),
        ExitCode.AssertionFailed => (UiStrings.RunAssertionFailedHeadline, UiStrings.RunAssertionFailedExplanation),
        ExitCode.NotEvaluable => (UiStrings.RunNotEvaluableHeadline, UiStrings.RunNotEvaluableExplanation),
        ExitCode.FaultNotInjected => (UiStrings.RunFaultNotInjectedHeadline, UiStrings.RunFaultNotInjectedExplanation),
        ExitCode.Interrupted => (UiStrings.RunInterruptedHeadline, UiStrings.RunInterruptedExplanation),
        ExitCode.Terminated => (UiStrings.RunTerminatedHeadline, UiStrings.RunTerminatedExplanation),
        // Its own pair, not the safety refusal's: on this screen 21 means the person answered no in
        // the consent window, and telling them the tool refused "for safety" would describe a
        // decision they made as one the tool made about them.
        ExitCode.LaunchRefused => (UiStrings.RunDeclinedHeadline, UiStrings.RunDeclinedExplanation),
        ExitCode.UnsafeTarget or ExitCode.InputRefused
            => (UiStrings.RunRefusedHeadline, UiStrings.RunRefusedExplanation),
        ExitCode.Config or ExitCode.SchemaTooNew => (UiStrings.RunScenarioWrongHeadline, UiStrings.RunScenarioWrongExplanation),
        ExitCode.Data => (UiStrings.RunNotPossibleHeadline, UiStrings.RunNotPossibleExplanation),
        _ => (UiStrings.RunToolFailedHeadline, UiStrings.RunToolFailedExplanation),
    };

    /// <summary>What the activity badge says about a run, from what the screen knows of it.</summary>
    /// <param name="running">Whether a run is under way at all.</param>
    /// <param name="withApplication">Whether the person named an application, which is what makes a device.</param>
    /// <param name="stopRequested">Whether Stop was confirmed, by the button or by a close.</param>
    /// <param name="phase">Where the run is in the life of its device.</param>
    /// <remarks>
    /// 🔴 GREEN ONLY WHILE SOMETHING WORKS. The owner asked for a mark that says at a glance that
    /// the program is running (2026-12-01). A mark that turned green the moment Run was pressed
    /// would say so during the minute the device is being created, while the application has not
    /// started - so getting there and getting out wear the amber, and only the stretch in which
    /// the application really works on the device wears the green.
    ///
    /// A stop wins over the phase. Once somebody asked, "stopping" is what they need to read,
    /// whether the device is still being created or already being released.
    /// </remarks>
    public static RunActivity ActivityOf(bool running, bool withApplication, bool stopRequested, RunPhase phase)
    {
        if (!running)
        {
            return RunActivity.None;
        }

        if (stopRequested)
        {
            return RunActivity.Stopping;
        }

        if (!withApplication)
        {
            return RunActivity.Working;
        }

        return phase switch
        {
            RunPhase.HoldingDevice => RunActivity.Working,
            RunPhase.ReleasingDevice => RunActivity.Finishing,
            _ => RunActivity.Starting,
        };
    }

    /// <summary>Whether Stop can be pressed for a run in this state.</summary>
    /// <remarks>
    /// 🔴 NOT WHILE THE DEVICE IS BEING RELEASED. The owner found Stop still offered under
    /// "releasing the virtual device" after the application had ended (2026-12-01). There is
    /// nothing left to stop then: the application is gone, and the release is never cut short,
    /// because a release cut short is a device left on the machine (RunInterruption answers a
    /// request in that phase with "the release goes on"). A button that can only be answered
    /// with "no" should not be there to press.
    ///
    /// Not without an application either: such a run creates nothing and ends in a moment.
    /// </remarks>
    public static bool OffersStop(bool running, bool withApplication, bool stopRequested, RunPhase phase) =>
        running && withApplication && !stopRequested && phase != RunPhase.ReleasingDevice;

    /// <summary>Whether the screen offers to start the window again as administrator.</summary>
    /// <remarks>
    /// Exactly when the run as filled in would be refused for want of rights: with an application
    /// the run creates a device, and the device executor refuses that without them (the same
    /// question, IscsiDeviceExecutor.HasCreationRights). Without an application nothing is created and
    /// nothing is offered. While the offer stands the screen keeps Run disabled, because pressing it
    /// could only end in that refusal.
    /// </remarks>
    public static bool OffersElevation(bool isAdministrator, string? applicationPath) =>
        !isAdministrator && ApplicationChoice.NamesAnApplication(applicationPath);

    /// <summary>What the offer says once Windows answered, or null when the new window started.</summary>
    /// <remarks>A declined prompt is the person's answer and reads as one, never as a failure.</remarks>
    public static string? ElevationAnswerText(ElevatedRestartAnswer answer, string culture)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return answer.Outcome switch
        {
            ElevatedRestartOutcome.Started => null,
            ElevatedRestartOutcome.Declined => UiStrings.Render(UiStrings.ElevationDeclined, culture),
            _ => UiStrings.Render(UiStrings.ElevationNotStarted, culture, answer.SystemWords).TrimEnd(),
        };
    }

    /// <summary>
    /// What a window started with another window's form says about it, or null when the form
    /// arrived whole or none was carried.
    /// </summary>
    public static string? HandoverNotice(bool refused, IReadOnlyList<FormField> leftBehind, string culture)
    {
        ArgumentNullException.ThrowIfNull(leftBehind);

        if (refused)
        {
            return UiStrings.Render(UiStrings.HandoverRefused, culture);
        }

        if (leftBehind.Count == 0)
        {
            return null;
        }

        IEnumerable<string> names = leftBehind.Select(field => UiStrings.Render(
            field switch
            {
                FormField.Scenario => UiStrings.ScenarioFileLabel,
                FormField.Application => UiStrings.ApplicationFileLabel,
                _ => UiStrings.MountFolderLabel,
            },
            culture));

        return UiStrings.Render(UiStrings.HandoverLeftBehind, culture, string.Join(", ", names));
    }

    /// <summary>Reads the scenario a run would use, or says why there is none.</summary>
    /// <remarks>
    /// The same file reading the command line does before `vpl run` (ScenarioFile.Load), so a file
    /// one surface runs the other runs too, and the same refusal sentences the device screens use.
    ///
    /// The device section is read but never REFUSED here: a run without an application never
    /// needs one, and a run with one says what is wrong with it in its log, in the order the
    /// command line says it. What a section that reads cleanly gives is kept for one question the
    /// screen answers before anything runs - whether a program saving files will find the device.
    /// The reading is a function of the document, so it costs nothing a file read had not already.
    /// </remarks>
    public static RunScenarioOutcome ReadScenario(string? path)
    {
        // An empty box is not a failure - the person has not chosen anything yet.
        if (string.IsNullOrWhiteSpace(path))
        {
            return new RunScenarioOutcome(UiStrings.NothingLoadedYet, path, null, null);
        }

        ScenarioLoadResult loaded = ScenarioFile.Load(path);

        if (loaded.Document is not { } document)
        {
            return new RunScenarioOutcome(DeviceScreenModel.RefusalKey(loaded), path, null, null);
        }

        DeviceReadResult device = DeviceSection.Read(document);

        return new RunScenarioOutcome(
            UiStrings.RunScenarioReady, path, document, loaded.Meta, device.IsAccepted ? device.Properties : null);
    }

    /// <summary>Everything the result card shows about a finished run, in the screen's language.</summary>
    /// <param name="result">What the run returned. A run stopped before it accepted the scenario carries no report.</param>
    /// <param name="launchRequested">Whether the person named an application - see <see cref="HeadlineKeysOf"/>.</param>
    /// <param name="culture">The language the screen was opened in.</param>
    /// <remarks>
    /// The facts are the ones a person checks first after a run: the code a pipeline would get,
    /// how many faults took effect of those asked for, what became of the application and of the
    /// device. Every value comes from the report the command line writes, so the two surfaces
    /// cannot tell one run two ways.
    /// </remarks>
    public static RunResultModel From(RunResult result, bool launchRequested, string culture)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(culture);

        (string headline, string explanation) = BrokeARule(result)
            ? (UiStrings.RunRuleBrokenHeadline, UiStrings.RunRuleBrokenExplanation)
            : HeadlineKeysOf(result.Code, launchRequested);

        var facts = new List<RunFactRow>
        {
            new(Text(UiStrings.FactExitCode), ((int)result.Code).ToString(CultureInfo.InvariantCulture)),
        };

        IReadOnlyList<VerdictRow> verdicts = [];

        if (result.Report is { } report)
        {
            facts.AddRange(RunFacts.Of(report, culture));
            verdicts = VerdictRows(report.Verdicts, culture);
        }

        return new RunResultModel(
            ToneOf(result.Code), Text(headline), Text(explanation), facts, verdicts, CanSave: result.Report is not null);

        string Text(string key) => UiStrings.Render(key, culture);
    }

    /// <summary>Whether the run found a broken rule and still ended as one that could not judge everything.</summary>
    /// <remarks>
    /// Code 11 wins over a warning, and its own headline says that nothing is known about the application.
    /// Beside a broken rule that is untrue, so the finding gets the headline and the code keeps its amber:
    /// a rule nobody raised to an assertion warns, and does not fail the run (D5).
    /// </remarks>
    private static bool BrokeARule(RunResult result) =>
        result is { Code: ExitCode.NotEvaluable, Report: { } report }
        && report.Verdicts.Any(verdict => verdict.Status == VerdictStatus.Failed);

    /// <summary>One row per rule, with its reason filled from what was measured, in the order the evidence lists it.</summary>
    private static VerdictRow[] VerdictRows(IReadOnlyList<Verdict> verdicts, string culture)
    {
        return [.. Sorted(verdicts).Select(verdict => new VerdictRow(verdict.Status, verdict.RuleName, ReasonOf(verdict)))];

        string ReasonOf(Verdict verdict) => ShowsAReason(verdict)
            ? StandingAlone(UiStrings.Render(verdict.ReasonKey, culture, [.. verdict.Evidence.Select(fact => fact.Value)]))
            : string.Empty;
    }

    /// <summary>The verdicts in the order a person should read them: failed, blocked, passed, not applicable.</summary>
    /// <remarks>
    /// 🔴 WHAT NEEDS DOING COMES FIRST. A failed rule is a finding about the application, a blocked
    /// one is a question the run could not answer, and both are buried if they sit under a list of
    /// rules that had nothing to say. Within one status the catalogue's own order stays, so the
    /// same run always lists the same way.
    /// </remarks>
    public static IReadOnlyList<Verdict> Sorted(IReadOnlyList<Verdict> verdicts)
    {
        ArgumentNullException.ThrowIfNull(verdicts);

        // OrderBy is stable, which is what keeps the catalogue's order inside one status.
        return [.. verdicts.OrderBy(verdict => ReadingOrder(verdict.Status))];
    }

    /// <summary>Whether a rule's line on the card carries its reason.</summary>
    /// <remarks>
    /// 🔴 NOT FOR A RULE NO INJECTED FAULT FEEDS. Measured on the test guest 2026-11-25: a run
    /// without an application listed eight such rules, each under the same sentence ("no fault
    /// feeding this rule was injected"), and the one line that mattered - the blocked rule - was
    /// lost among them. The status word says it already, and the run log leaves these rules out for
    /// the same reason (OutcomeNarration.Rules). The report keeps every reason. A rule that was fed
    /// and still had nothing to judge does carry its reason, because it says what to change.
    /// </remarks>
    private static bool ShowsAReason(Verdict verdict) =>
        verdict.ReasonKey != VerdictReasons.NoFeedingFault && !string.IsNullOrEmpty(verdict.ReasonKey);

    /// <summary>A reason written to follow "could not be judged:", raised to stand as a sentence of its own.</summary>
    /// <remarks>
    /// The catalogue writes each reason once, in lower case, because the log puts it inside a
    /// sentence. The card shows it under the rule name instead, where it starts a line. Raising
    /// the first letter is invariant on purpose: the solution formats nothing by the machine's
    /// culture (D24), and the invariant mapping handles every letter of both languages.
    /// </remarks>
    internal static string StandingAlone(string reason) =>
        reason.Length == 0 ? reason : char.ToUpperInvariant(reason[0]) + reason[1..];

    private static int ReadingOrder(VerdictStatus status) => status switch
    {
        VerdictStatus.Failed => 0,
        VerdictStatus.Blocked => 1,
        VerdictStatus.Passed => 2,
        _ => 3,
    };
}
