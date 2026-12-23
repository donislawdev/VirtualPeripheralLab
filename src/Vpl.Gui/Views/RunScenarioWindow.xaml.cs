using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Observation;
using Vpl.Adapters.Storage;
using Vpl.Adapters.Storage.Reports;
using Vpl.Application.Runs;
using Vpl.Core;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Gui.Views;

/// <summary>
/// The screen half of <c>vpl run</c>: a scenario, an optional application, a run, a verdict.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on screen is
/// a translation key. What the screen shows is worked out by <see cref="RunScreenModel"/>,
/// which runs without a window. The run itself is <see cref="ScenarioRun"/>, the same use case
/// the command line composes.
///
/// 🔴 THE RUN GOES ON A WORKER THREAD AND THIS THREAD NEVER WAITS FOR IT. Execute blocks until
/// the run ends - for as long as the application under test works - and the consent prompt has
/// to come back to this thread to show its window. A screen that waited for the run while the
/// run waited for the screen would freeze for good, so the run is awaited, never waited on, and
/// every line it says is queued onto this thread rather than handed over in step.
///
/// 🔴 EVERY RUN GETS ITS OWN INTERRUPTION. The request to end a run is sticky by design
/// (RunInterruption says why), so one shared between runs would end every run after the first
/// one stopped. Stop and a close during a run both go through it, which is what ends the
/// application's whole tree and brings the run back to release its device - ADR-57.
///
/// ⚠️ THE LAST RESORT HAS ONE SLOT IN THE PROCESS, and that is fine because every screen runs in
/// a process of its own and this one holds at most one run at a time. The use case registers
/// with it once a device exists and forgets it after the release.
/// </remarks>
public partial class RunScenarioWindow : Window
{
    /// <summary>How many of the application's newest lines the screen keeps.</summary>
    /// <remarks>
    /// A choice, not a measurement: enough for a person to read back what the application said
    /// just before it ended, few enough that an application printing without stopping costs the
    /// interface thread little. The log says how many lines it did not keep.
    /// </remarks>
    private const int ApplicationOutputLines = 500;

    /// <summary>How often the screen looks at a run in progress.</summary>
    /// <remarks>
    /// 🔴 LOOKED AT, NOT TOLD. The phase is read from the run's interruption on a timer rather than
    /// raised as an event from inside the run, because an event handler runs on the run's thread
    /// at the moment the run moves into a phase - including the release - and a handler that
    /// threw there would stand between the run and the release of its device. A timer on this
    /// thread cannot. A choice, not a measurement: often enough that a phase change and the
    /// application's output read as immediate.
    /// </remarks>
    private static readonly TimeSpan PulseInterval = TimeSpan.FromMilliseconds(200);

    private readonly string _culture = App.Language;
    private readonly ScenarioReading<RunScenarioOutcome> _reading = new(RunScreenModel.ReadScenario);
    private readonly DispatcherTimer _pulse;

    /// <summary>What the last finished read gave, or null before the first one.</summary>
    private RunScenarioOutcome? _scenario;

    /// <summary>The summary under the scenario row as last shown, so it is shown again only when it changes.</summary>
    private ScenarioSummaryModel? _summary;

    /// <summary>The run in progress, or null when none is.</summary>
    private ActiveRun? _active;

    /// <summary>The report of the last finished run, for the save button.</summary>
    private RunReport? _lastReport;

    /// <summary>The scenario file the last finished run came from, which names it in a JUnit report.</summary>
    /// <remarks>Kept beside the report rather than read from the row, which the person may have edited since.</remarks>
    private string _lastScenarioPath = string.Empty;

    /// <summary>What the line under the buttons says while the run's own phase does not decide it.</summary>
    private string _runStatusKey = UiStrings.RunIdle;

    /// <summary>Whether the person asked to close the window, which happens once the run has stopped.</summary>
    private bool _closeWhenStopped;

    /// <summary>Whether this window holds the rights a run with an application needs.</summary>
    /// <remarks>Read once: a process keeps the rights it was started with until it ends.</remarks>
    private readonly bool _hasCreationRights = IscsiDeviceExecutor.HasCreationRights();

    /// <summary>
    /// What the line under the buttons says about a form carried from another window, until the
    /// first run - or null when there is nothing to say.
    /// </summary>
    private string? _handoverNotice;

    /// <summary>Dark chrome - see GalleryWindow for why it is asked for here.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    /// <param name="scenarioPath">The scenario the window opens with, or empty.</param>
    /// <param name="carried">
    /// The form of the window this one replaced when it started again as administrator, or null.
    /// It fills the fields and nothing more - inviolable rule 2, FormHandover.
    /// </param>
    /// <param name="handoverRefused">Whether a form was carried but could not be read.</param>
    public RunScenarioWindow(string scenarioPath, FormHandover? carried = null, bool handoverRefused = false)
    {
        InitializeComponent();

        Title = UiStrings.WindowTitleFor(UiStrings.RunHeading, _culture);
        Heading.Text = Text(UiStrings.RunHeading);
        Explanation.Text = Text(UiStrings.RunExplanation);

        ScenarioSection.Header = Text(UiStrings.RunScenarioSection);
        ApplicationSection.Header = Text(UiStrings.RunApplicationSection);
        ApplicationHint.Text = Text(UiStrings.ApplicationHint);
        MountFolderHint.Text = Text(UiStrings.MountFolderHint);
        ResultSection.Header = Text(UiStrings.RunResultSection);
        LogSection.Header = Text(UiStrings.RunLogSection);
        OutputSection.Header = Text(UiStrings.ApplicationOutputSection);

        RunButton.Content = Text(UiStrings.ActionRun);
        StopButton.Content = Text(UiStrings.ActionStop);
        ConfirmStopButton.Content = Text(UiStrings.ActionConfirmStop);
        KeepRunningButton.Content = Text(UiStrings.ActionKeepRunning);

        ApplicationOutput.LineCeiling = ApplicationOutputLines;
        Result.SaveRequested += OnSaveReport;
        Elevation.RestartRequested += OnRestartAsAdministrator;

        if (carried is not null)
        {
            scenarioPath = carried.Scenario;
            ApplicationRow.FilePath = carried.Application;
            MountFolderRow.FilePath = carried.MountFolder;
        }

        _handoverNotice = RunScreenModel.HandoverNotice(handoverRefused, carried?.LeftBehind ?? [], _culture);

        _pulse = new DispatcherTimer(PulseInterval, DispatcherPriority.Background, OnPulse, Dispatcher);
        _pulse.Stop();

        ScenarioRow.FilePath = scenarioPath;
        Refresh();

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            // The status under the row arrives after the window opens, and the window takes its
            // size from the answer rather than from "reading" - OBS-98.
            WindowSizing.WaitForContent(this);
            Dispatcher.ReportFailureOf(ReadScenarioAsync(scenarioPath));
        }
    }

    private async void OnScenarioPathSettled(object sender, RoutedEventArgs e)
    {
        // The row is inert during a run, so this is a second line rather than the first: a
        // scenario replaced under a run would leave its result describing another file.
        if (_active is null)
        {
            await ReadScenarioAsync(ScenarioRow.FilePath).ConfigureAwait(true);
        }
    }

    /// <summary>The field names another file than the one read, so what was read stops counting.</summary>
    private void OnScenarioPathEdited(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>A program or a profile in the application row decides whether the folder row applies.</summary>
    private void OnApplicationPathEdited(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>A folder for the device decides whether a program saving files will find it.</summary>
    private void OnMountFolderPathEdited(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>Reads the scenario off this thread and shows what it found.</summary>
    /// <remarks>
    /// A result and the logs of an earlier run are taken down when a new file arrives, because
    /// beside another scenario they would read as belonging to it - the create screen learned that
    /// one in W12 (OBS-83).
    ///
    /// The field stays open while the file is read, because a path is read when the person stops
    /// typing and they may not have stopped. SettledRead says what happens to an answer the field
    /// has moved on from.
    /// </remarks>
    private async Task ReadScenarioAsync(string? path)
    {
        IInputElement? focused = FocusReturn.Take(this);
        Task<RunScenarioOutcome?> pending = _reading.ReadAsync(path);
        Refresh();

        RunScenarioOutcome? outcome = null;

        try
        {
            outcome = await pending.ConfigureAwait(true);

            if (outcome is not null && SettledRead.StillNamed(path, ScenarioRow.FilePath))
            {
                _scenario = outcome;
                ClearEarlierRun();
            }

            Refresh();
            FocusReturn.GiveBack(focused, this);
        }
        finally
        {
            WindowSizing.ContentSettled(this);
        }

        if (_active is null && SettledRead.ReadAgain(outcome is not null, path, ScenarioRow.FilePath))
        {
            await ReadScenarioAsync(ScenarioRow.FilePath).ConfigureAwait(true);
        }
    }

    /// <summary>Runs the scenario on a worker thread and shows what it proved.</summary>
    /// <remarks>
    /// 🔴 THE CATCH IS DELIBERATELY EVERYTHING, for the reason the create screen gives: an
    /// exception escaping here ends the application, and the application ending is what leaves a
    /// device behind. The use case has already released its device on the way out (the finally
    /// in ScenarioRun) by the time an exception reaches this line, so what is left is saying so.
    /// </remarks>
    private async void OnRun(object sender, RoutedEventArgs e)
    {
        if (_active is not null || _reading.IsReading || ScenarioToRun() is not { } scenario)
        {
            return;
        }

        RequestedLaunch? launch = ApplicationChoice.LaunchFor(ApplicationRow.FilePath, MountFolderRow.FilePath);
        ActiveRun active = BeginRun(launch is not null);
        ScenarioRun run = CompositionOf(active);
        DocumentNode document = scenario.Document!;
        ScenarioMeta? meta = scenario.Meta;

        RunResult result;
        bool threw = false;

        try
        {
            result = await Task.Run(() => run.Execute(document, meta, launch)).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // everything: a throw leaving an event handler ends the application with a device attached
        catch (Exception failure)
#pragma warning restore CA1031
        {
            threw = true;
            SayTheRunThrew(failure);
            result = new RunResult(ExitCode.Runtime, null);
        }
        finally
        {
            _pulse.Stop();
            TakeOutput(active, runIsOver: true);
            _active = null;

            // A stop asked for a moment before the run ended may still be ending the application's
            // tree on another thread, through this interruption - so it is let go only after.
            if (active.StopRequest is { } stopping)
            {
                await stopping.ConfigureAwait(true);
            }

            active.Interruption.Dispose();
        }

        ShowOutcome(active, scenario, result, threw);
    }

    /// <summary>Clears the screen for a new run and starts looking at it.</summary>
    private ActiveRun BeginRun(bool withApplication)
    {
#pragma warning disable CA2000 // the run owns the interruption, and it is disposed when the run is over
        var active = new ActiveRun(new RunInterruption(), new ApplicationOutputBuffer(ApplicationOutputLines), withApplication);
#pragma warning restore CA2000

        _active = active;
        _lastReport = null;
        _runStatusKey = UiStrings.RunIdle;
        _closeWhenStopped = false;
        _handoverNotice = null;

        ClearEarlierRun();
        LogSection.Visibility = Visibility.Visible;
        OutputSection.Visibility = active.WithApplication ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
        _pulse.Start();
        return active;
    }

    /// <summary>The use case behind this screen, wired to its log, its consent window and its Stop.</summary>
    private ScenarioRun CompositionOf(ActiveRun active)
    {
        // Captured rather than read from fields inside the worker, which runs while this thread
        // moves on: by the time a field is read there it may describe another run.
        Dispatcher dispatcher = Dispatcher;
        NarrationLog log = RunLog;
        var narrator = new ScreenNarrator(_culture, line => dispatcher.Post(() => log.Append(line)));
        return new ScenarioRun(
            narrator,
            active.Interruption,
            DeviceExecutors.Create,
            new ProcessLauncher(active.Output),
            new WindowConsentPrompt(this, _culture, active.Interruption.StopRequested),
            new RunInstruments(new PerformanceCounterClock(), new MachineRunLock(), new EtwIoMonitor()));
    }

    private void SayTheRunThrew(Exception failure)
    {
        RunLog.Append(Text(UiStrings.RunThrew));
        RunLog.Append($"{failure.GetType().FullName}: {failure.Message}");
    }

    /// <summary>Shows what the run proved, or closes the window that was only waiting for it to end.</summary>
    private void ShowOutcome(ActiveRun active, RunScenarioOutcome scenario, RunResult result, bool threw)
    {
        _lastReport = result.Report;
        _lastScenarioPath = scenario.Path ?? string.Empty;
        Result.Show(RunScreenModel.From(result, active.WithApplication, _culture));
        ResultSection.Visibility = Visibility.Visible;
        HideStopConfirmation();

        bool somethingToRead = threw || result.Report?.Hold is { Created: true, Released: false };

        if (_closeWhenStopped && !somethingToRead)
        {
            Close();
            return;
        }

        _runStatusKey = _closeWhenStopped ? UiStrings.RunStayedOpen : UiStrings.RunFinished;
        _closeWhenStopped = false;
        Refresh();

        // After the result has been laid out, or there is nothing yet to bring into view.
        Dispatcher.Post(() => ResultSection.BringIntoView(), DispatcherPriority.Background);
    }

    /// <summary>The scenario that was read, as long as the field still names the file it came from.</summary>
    private RunScenarioOutcome? ScenarioToRun() =>
        _scenario is { CanRun: true } scenario && string.Equals(scenario.Path, ScenarioRow.FilePath, StringComparison.Ordinal)
            ? scenario
            : null;

    private void OnStop(object sender, RoutedEventArgs e)
    {
        if (OffersStop(_active))
        {
            ShowStopConfirmation(UiStrings.StopQuestion);
        }
    }

    /// <summary>Whether this run can still be stopped - RunScreenModel.OffersStop.</summary>
    private static bool OffersStop(ActiveRun? active) => active is { } run
        && RunScreenModel.OffersStop(running: true, run.WithApplication, run.StopRequested, run.Interruption.Phase);

    private async void OnConfirmStop(object sender, RoutedEventArgs e)
    {
        HideStopConfirmation();
        await RequestStopAsync().ConfigureAwait(true);
    }

    private void OnKeepRunning(object sender, RoutedEventArgs e)
    {
        HideStopConfirmation();

        // Whoever answered "keep running" to a close has decided to stay.
        _closeWhenStopped = false;
        Refresh();
        StopButton.Focus();
    }

    /// <summary>Asks the run to stop: the application's tree is ended and the device released.</summary>
    /// <remarks>
    /// The request itself is made off this thread. It ends the application's whole process tree
    /// on the thread that asks (the launcher's cancellation callback), and a tree that takes its
    /// time to die would hold the screen for as long.
    /// </remarks>
    private async Task RequestStopAsync()
    {
        if (_active is not { StopRequested: false } active)
        {
            return;
        }

        active.StopRequested = true;
        Refresh();

        // The sentence joins the log's queue - the one the run's own lines take - before the
        // application is ended, so nothing the run says about that end can come before it (OBS-111).
        Dispatcher dispatcher = Dispatcher;
        NarrationLog log = RunLog;
        string culture = _culture;
        Task<InterruptionResponse> request = Task.Run(() => active.Interruption.Request(
            InterruptionSource.Person,
            decided => dispatcher.Post(
                () => log.Append(UiStrings.Render(RunInterruption.MessageKeyFor(decided), culture)))));
        active.StopRequest = request;

        await request.ConfigureAwait(true);
    }

    private void ShowStopConfirmation(string questionKey)
    {
        StopQuestion.Text = Text(questionKey);
        StopConfirmation.Visibility = Visibility.Visible;

        // The safe answer takes the keyboard, as in the consent window.
        Dispatcher.Post(() =>
        {
            StopConfirmation.BringIntoView();
            KeepRunningButton.Focus();
        }, DispatcherPriority.Background);
    }

    private void HideStopConfirmation() => StopConfirmation.Visibility = Visibility.Collapsed;

    /// <summary>Takes the application's newest lines into its log, and refreshes what the run is doing.</summary>
    private void OnPulse(object? sender, EventArgs e)
    {
        if (_active is { } active)
        {
            TakeOutput(active, runIsOver: false);
            Refresh();
        }
    }

    private void TakeOutput(ActiveRun active, bool runIsOver)
    {
        (IReadOnlyList<string> lines, long dropped) = active.Output.Take(includeUnfinished: runIsOver);
        ApplicationOutput.Append(lines, dropped);
    }

    /// <summary>Takes down the result and the logs of an earlier run.</summary>
    private void ClearEarlierRun()
    {
        ResultSection.Visibility = Visibility.Collapsed;
        RunLog.Clear();
        ApplicationOutput.Clear();

        if (_active is null)
        {
            LogSection.Visibility = Visibility.Collapsed;
            OutputSection.Visibility = Visibility.Collapsed;
            _runStatusKey = UiStrings.RunIdle;
        }
    }

    /// <summary>Makes every input and both status lines say what the screen's state says.</summary>
    /// <remarks>
    /// One place for all of them, called after every change, for the reason the create screen
    /// gives: a control set on its own path is a control that disagrees with the others after
    /// the second change.
    /// </remarks>
    private void Refresh()
    {
        bool reading = _reading.IsReading;
        bool running = _active is not null;

        RefreshScenario();

        // Open during a read, which a pause in typing starts (FilePathRow) - SettledRead.
        ScenarioRow.IsEnabled = !running;
        ApplicationRow.IsEnabled = !running;

        // A launch profile names its own folder (mountPath), so the row is for a program named
        // directly - ApplicationChoice reads it only then, and the hint says so.
        MountFolderRow.IsEnabled = !running && ApplicationChoice.NamesAProgram(ApplicationRow.FilePath);

        // Run waits while the offer stands: pressed, it could only end in the refusal the offer
        // is there to spare - so one filled, pressable button still says what can be done.
        bool elevationOffered = RunScreenModel.OffersElevation(_hasCreationRights, ApplicationRow.FilePath);
        RefreshElevation(elevationOffered, running);
        RunButton.IsEnabled = !reading && !running && ScenarioToRun() is not null && !elevationOffered;

        RefreshStop();

        ActivityBadge.Activity = _active is { } active
            ? RunScreenModel.ActivityOf(running: true, active.WithApplication, active.StopRequested, active.Interruption.Phase)
            : RunActivity.None;
        RunStatus.Text = StatusOfTheRun();

        // No wait cursor during a run: the window stays usable for as long as the application
        // works, and Stop is in reach the whole time.
        Cursor = reading ? Cursors.Wait : null;
    }

    /// <summary>What was read from the scenario, or why nothing was.</summary>
    private void RefreshScenario()
    {
        bool stale = _scenario is { CanRun: true } && ScenarioToRun() is null;

        ScenarioStatus.Text = Text(_reading.StatusKey(
            stale ? UiStrings.RunScenarioPathChanged : _scenario?.StatusKey ?? UiStrings.NothingLoadedYet));

        // Shown again only when it changed: this runs on every pulse of a run, and handing the
        // list a new source each time would rebuild its rows five times a second.
        ScenarioSummaryModel? summary = ScenarioToRun() is { } readable
            ? ScenarioSummaryModel.Of(readable.Meta, readable.Device, FolderForTheDevice(), _culture)
            : null;

        if (summary != _summary)
        {
            _summary = summary;
            Summary.Show(summary);
        }
    }

    private void RefreshElevation(bool offered, bool running)
    {
        Elevation.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
        Elevation.CanRestart = offered && !running;

        // An answer about an offer that is gone would read as being about something else.
        if (!offered)
        {
            Elevation.AnswerText = null;
        }
    }

    private void RefreshStop()
    {
        bool offered = OffersStop(_active);
        StopButton.IsEnabled = offered;

        // A question nobody can answer any more goes: the run moved into the release, or ended.
        if (!offered)
        {
            HideStopConfirmation();
        }
    }

    /// <summary>The line under the buttons.</summary>
    private string StatusOfTheRun() => _active is null && _handoverNotice is { } notice ? notice : Text(_active switch
    {
        null => _runStatusKey,
        { StopRequested: true } or { WithApplication: false } when _closeWhenStopped => UiStrings.RunWillClose,
        { StopRequested: true } => UiStrings.RunStopping,
        { } active => PhaseKey(active),
    });

    /// <summary>Starts this window again as administrator, carrying the form, and closes this one once it has.</summary>
    /// <remarks>
    /// Never during a run - the offer cannot be pressed then, and this checks again rather than
    /// trust that. Windows asks the person. A "no" or a failure is said under the button and this
    /// window stays exactly as it was.
    /// </remarks>
    private void OnRestartAsAdministrator(object? sender, EventArgs e)
    {
        if (_active is not null)
        {
            return;
        }

        string form = FormHandover.Of(
            ScenarioRow.FilePath, ApplicationRow.FilePath, MountFolderRow.FilePath, Environment.CurrentDirectory).Encode();

        ElevatedRestartAnswer answer = ElevatedRestart.Start([.. App.CarriedArguments(), FormHandover.ArgumentPrefix + form]);

        Elevation.AnswerText = RunScreenModel.ElevationAnswerText(answer, _culture);

        if (answer.Outcome == ElevatedRestartOutcome.Started)
        {
            Close();
        }
    }

    /// <summary>The folder the run will mount the device in, as far as this screen knows it.</summary>
    /// <remarks>
    /// Only with a program named directly - the one case the row is read (ApplicationChoice). A launch
    /// profile names its own folder, and the run says what it found once it has read it.
    /// </remarks>
    private string? FolderForTheDevice() =>
        ApplicationChoice.NamesAProgram(ApplicationRow.FilePath) && !string.IsNullOrWhiteSpace(MountFolderRow.FilePath)
            ? MountFolderRow.FilePath
            : null;

    /// <summary>The sentence for where the run is, read from its interruption.</summary>
    private static string PhaseKey(ActiveRun active)
    {
        if (!active.WithApplication)
        {
            return UiStrings.RunWorkingReadOnly;
        }

        return active.Interruption.Phase switch
        {
            RunPhase.CreatingDevice => UiStrings.RunPhaseCreatingDevice,
            RunPhase.HoldingDevice => UiStrings.RunPhaseHoldingDevice,
            RunPhase.ReleasingDevice => UiStrings.RunPhaseReleasingDevice,
            _ => UiStrings.RunPhaseBeforeDevice,
        };
    }

    /// <summary>Writes the last run's report where the person chooses, whole or not at all.</summary>
    /// <remarks>
    /// The same document `vpl run` writes to its data channel, through the same writer, so a
    /// report saved from here and one piped from the command line can be compared line by line.
    /// The same holds for the JUnit report and `vpl run --junit` (ADR-63): one writer, two surfaces.
    ///
    /// 🔴 WRITTEN OFF THIS THREAD AND ATOMICALLY. The folder can be a network share (threat model
    /// 5a), and an existing file the person chose to replace must never be left empty or cut short
    /// by a full disk on the way - inviolable rule 31, AtomicFile.
    /// </remarks>
    private async void OnSaveReport(object sender, RoutedEventArgs e)
    {
        if (_lastReport is not { } report)
        {
            return;
        }

        Microsoft.Win32.SaveFileDialog picker = ReportSaveDialog.For(_culture);

        if (picker.ShowDialog(this) != true)
        {
            return;
        }

        string path = picker.FileName;
        string scenarioPath = _lastScenarioPath;
        ReportSaveDialog.Format format = ReportSaveDialog.FormatOf(picker.FilterIndex, path);
        Result.SaveAvailable = false;

        try
        {
            await Task.Run(() => AtomicFile.WriteText(path, writer =>
            {
                if (format == ReportSaveDialog.Format.JUnit)
                {
                    JUnitReportWriter.Write(writer, scenarioPath, report);
                }
                else
                {
                    RunReportWriter.WriteMachineReport(writer, report);
                }
            })).ConfigureAwait(true);
            Result.ShowSaveOutcome(UiStrings.Render(UiStrings.ReportSaved, _culture, path));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            // The system's own sentence beside ours: "the disk is full" and "access is denied"
            // send a person to two different repairs.
            Result.ShowSaveOutcome(UiStrings.Render(UiStrings.ReportNotSaved, _culture, path, refused.Message));
        }
        finally
        {
            Result.SaveAvailable = true;
        }
    }

    /// <summary>A close during a run stops the run first, after the same one question Stop asks.</summary>
    /// <remarks>
    /// 🔴 THE CLOSE IS CANCELLED SO THAT THE RUN CAN END PROPERLY, the create screen's repair for
    /// S-38 on this screen: the application is ended, the device released, and only then does the
    /// window go - with nothing left on the machine and nothing left to say, or staying open when
    /// there is.
    ///
    /// A run without an application has nothing to end and finishes in a moment, so the window
    /// simply closes when it does.
    /// </remarks>
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnClosing(e);

        if (_active is not { } active)
        {
            return;
        }

        e.Cancel = true;

        _closeWhenStopped = true;

        // During the release there is nothing to ask: the window closes when it is done.
        if (OffersStop(active))
        {
            ShowStopConfirmation(UiStrings.StopQuestionClosing);
        }

        Refresh();
    }

    /// <summary>Ends a run the window is going without, then lets go of its device.</summary>
    /// <remarks>
    /// 🔴 NOT EVERY CLOSE COMES THROUGH OnClosing (Window.Closing in the WPF documentation, read
    /// 2026-10-27): during an application shutdown the cancel above is ignored. Then the run is
    /// told to end as the system ending it - the application's tree goes with it - and the device
    /// is released here, on this thread, through the last resort the run registered. The run's own
    /// release, arriving second, finds it done (SingleRelease). Nobody reads a sentence now, so
    /// none is shown. The next run names anything left behind.
    ///
    /// 🔴 A SHUTDOWN WHILE THE DEVICE IS BEING CREATED WAITS FOR THE CREATION - OBS-108. The run
    /// registers its release the moment the executor answers, and the last resort waits for that
    /// (LastResort.CreationUnderWay) - so this thread blocks for up to the creation's length. The
    /// run's thread never waits for this one: consent was given before creation, and its lines are
    /// queued, never handed over synchronously (ScreenNarrator).
    /// </remarks>
    protected override void OnClosed(EventArgs e)
    {
        _reading.Abandon();
        _pulse.Stop();

        if (_active is { } active)
        {
            _ = active.Interruption.Request(InterruptionSource.System);
            _ = LastResort.Release();
        }

        base.OnClosed(e);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);

    /// <summary>One run in progress: how to stop it, where the application's output collects, and what was asked.</summary>
    private sealed class ActiveRun(RunInterruption interruption, ApplicationOutputBuffer output, bool withApplication)
    {
        public RunInterruption Interruption { get; } = interruption;

        public ApplicationOutputBuffer Output { get; } = output;

        /// <summary>Whether the person named an application, which is what makes a run stoppable at all.</summary>
        public bool WithApplication { get; } = withApplication;

        /// <summary>Whether Stop has been confirmed, by the button or by a close.</summary>
        public bool StopRequested { get; set; }

        /// <summary>The request on its way, or null before Stop was confirmed.</summary>
        public Task? StopRequest { get; set; }
    }
}
