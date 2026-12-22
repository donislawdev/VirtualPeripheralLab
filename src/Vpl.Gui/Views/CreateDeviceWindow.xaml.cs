using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Observation;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Gui.Views;

/// <summary>
/// The screen half of "device create". Reads a scenario and builds the device it
/// describes.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, and the reading logic and
/// plan layout are shared with the preview screen so the two cannot disagree about one
/// file.
///
/// THIS WINDOW OWNS A DEVICE while it is open, which the preview screen never does.
/// That is the whole difference between the two and it is the reason for the release
/// below: a window that goes away while its device stays attached leaves the user with
/// a disk nothing will tidy up, and says nothing about it. Inviolable rule 1 covers what
/// a run leaves behind as much as what it returns.
///
/// 🔴 THREE THINGS ABOUT THIS SCREEN WERE WRONG AND ARE WORTH READING BEFORE EDITING IT.
/// The external audit called them S-09 and S-38.
///
///   1. Creating was called ON THE INTERFACE THREAD. The waits on that path add up to
///      tens of seconds, so the window sat frozen with nothing on screen saying why.
///   2. Nothing caught anything. An exception from the storage layer ended the whole
///      application WITH A DEVICE ATTACHED, because the close that releases it never
///      happened.
///   3. The residue was reported to the diagnostic channel, and this project builds as
///      WinExe, so a copy started from the file manager has no console. The comment
///      justifying that channel argued against silence and then wrote into a quieter
///      place than the screen it rejected.
///
/// 🔴 THE THIRD ONE IS FIXED BY REMOVING ITS PREMISE RATHER THAN BY ARGUING WITH IT.
/// The old comment was right that a message written to a closing window is silence. So
/// the window does not close first: it cancels the close, releases while it is still on
/// screen, and only stays open when there is something to read. A release that came back
/// clean closes the window on the same click, because staying open with nothing to say
/// would train people to click twice without looking.
///
/// ⚠️ THE PATH THIS CANNOT COVER IS NAMED RATHER THAN GLOSSED OVER: a failure nothing
/// catches at all, where there is no screen left to write on. That one is handled by the
/// application, through <see cref="LastResort"/>, and it ends in a system dialog rather
/// than in our own theme. The cost is real and it is the only carrier that survives the
/// window.
///
/// 🔴 WHAT THIS WINDOW HOLDS LIVES IN <see cref="DeviceCustody"/>, NOT HERE - W12. Two
/// fields of this class used to carry it, disagreed after the first release, and let a
/// second device close without being released (OBS-77). The window now only wires buttons
/// to the custody, runs the waits off this thread and renders sentences.
/// </remarks>
public partial class CreateDeviceWindow : Window
{
    private readonly string _culture = App.Language;

    /// <summary>
    /// The executor, alive for as long as the window is.
    /// </summary>
    /// <remarks>
    /// Created lazily rather than in the constructor. Opening this screen is not the
    /// same as asking for a device, and constructing an executor before anybody has
    /// pressed anything would start doing work at the moment somebody merely looked.
    /// </remarks>
    private IscsiDeviceExecutor? _executor;

    /// <summary>The lock one run on this machine holds while it has a device - ADR-67 point 4.</summary>
    /// <remarks>Built with the window and asked nothing until a device is to be created.</remarks>
    private readonly IRunLock _runLock = new MachineRunLock();

    /// <summary>What this window holds and what follows from it. The one source of truth.</summary>
    private readonly DeviceCustody _custody;

    /// <summary>The device the loaded scenario describes, or null when there is not one.</summary>
    private DeviceProperties? _device;

    /// <summary>What reading the scenario said, for the status line while nothing is held.</summary>
    private string _scenarioStatusKey = UiStrings.NothingLoadedYet;

    /// <summary>Reads off the interface thread, one read at a time - W18, R11.</summary>
    /// <remarks>
    /// Beside the custody rather than inside it. A read happens only while nothing is held, and
    /// what this window holds is the device - the file it is reading is not part of that.
    /// </remarks>
    private readonly ScenarioReading _reading = new();

    /// <summary>Dark chrome, asked for as soon as the window manager can hear it.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public CreateDeviceWindow()
        : this(string.Empty)
    {
    }

    /// <summary>Opens with a path already filled in.</summary>
    public CreateDeviceWindow(string scenarioPath)
    {
        InitializeComponent();

        string culture = _culture;
        _custody = new DeviceCustody(line => ScreenNarrator.Render(line, culture));

        // The title names THIS screen - see UiStrings.WindowTitleFor for why that is a
        // repair rather than a nicety.
        Title = UiStrings.WindowTitleFor(UiStrings.CreateHeading, _culture);
        Heading.Text = Text(UiStrings.CreateHeading);
        Explanation.Text = Text(UiStrings.CreateExplanation);
        CreateButton.Content = Text(UiStrings.ActionCreate);

        PathRow.FilePath = scenarioPath;
        Refresh();

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            // The plan and the create button under it arrive after the window opens, and the
            // window takes its size from them rather than from the status line - OBS-98.
            WindowSizing.WaitForContent(this);
            ReadScenario(scenarioPath);
        }
    }

    private void OnPathSettled(object sender, RoutedEventArgs e)
    {
        // The row is disabled while anything is held, so this is a second line rather than
        // the first: a plan replaced beside a device made from another one would describe
        // the wrong device.
        if (_custody.CanLoad)
        {
            ReadScenario(PathRow.FilePath);
        }
    }

    /// <summary>Reads the scenario off this thread and shows it when it arrives.</summary>
    /// <remarks>
    /// The plan of the previous file stays on screen until the answer comes, with the create
    /// button out of reach and a status line saying the read is under way. Taking it down
    /// first would make every local read, which takes milliseconds, blink the plan away and
    /// back.
    ///
    /// Every read that ends settles the window's size, whatever it answered - as on the preview
    /// screen, and for the same reason.
    ///
    /// The field stays open while the file is read - SettledRead says why, and what happens to
    /// an answer the field has moved on from.
    /// </remarks>
    private async void ReadScenario(string? path)
    {
        IInputElement? focused = FocusReturn.Take(this);
        Task<DeviceScreenOutcome?> pending = _reading.ReadAsync(path);
        Refresh();

        DeviceScreenOutcome? outcome = null;

        try
        {
            outcome = await pending.ConfigureAwait(true);

            if (outcome is not null && SettledRead.StillNamed(path, PathRow.FilePath))
            {
                Show(outcome);
            }
            else
            {
                Refresh();
            }

            FocusReturn.GiveBack(focused, this);
        }
        finally
        {
            WindowSizing.ContentSettled(this);
        }

        if (_custody.CanLoad && SettledRead.ReadAgain(outcome is not null, path, PathRow.FilePath))
        {
            ReadScenario(PathRow.FilePath);
        }
    }

    private void Show(DeviceScreenOutcome outcome)
    {
        _scenarioStatusKey = outcome.StatusKey;
        Plan.Show(outcome.Properties);

        _device = outcome.Properties;

        // A result from an earlier attempt is cleared rather than left standing beside a
        // newly loaded scenario, where it would read as belonging to it.
        ClearResults();

        Refresh();
    }

    /// <summary>Takes down everything an earlier attempt left on screen.</summary>
    /// <remarks>
    /// Called on a load and when a new attempt starts. Until W12 a second attempt ran under
    /// the first one's "the device was not created" and its leftovers, so the screen said
    /// "creating" and "not created" at once until the new answer arrived (OBS-83).
    /// </remarks>
    private void ClearResults()
    {
        CreateResult.Visibility = Visibility.Collapsed;
        CreateResult.Text = string.Empty;
        ReleaseResult.Visibility = Visibility.Collapsed;
        ReleaseResult.Text = string.Empty;
        LeftoverMessages.ItemsSource = null;
    }

    /// <summary>Makes every input and the status line say what the custody says.</summary>
    /// <remarks>
    /// One place for all four, called after every change. The status line used to keep
    /// whatever the last wait had written, and the create button used to come back on
    /// after a load while a device was held - both because each was set on its own path.
    /// </remarks>
    private void Refresh()
    {
        bool reading = _reading.IsReading;

        Status.Text = Text(_custody.StatusKey(_reading.StatusKey(_scenarioStatusKey)));
        CreateButton.IsEnabled = !reading && _custody.CanCreate(_device);
        // Open during a read, which a pause in typing starts (FilePathRow) - SettledRead.
        PathRow.IsEnabled = _custody.CanLoad;

        // No spinner, and the view file says why: the freeze this replaces is gone because
        // the work left this thread, and a progress control would mean styling one for the
        // dark theme.
        Cursor = _custody.IsWorking || reading ? Cursors.Wait : null;
    }

    /// <summary>
    /// Builds the device, off this thread, and says so while it happens.
    /// </summary>
    /// <remarks>
    /// 🔴 THE CATCH IS DELIBERATELY EVERYTHING AND IS NOT A HABIT TO COPY. Everywhere
    /// else in this product a narrow catch is the rule. Here an escaping exception ends
    /// the application, and the application ending is what leaves a real disk attached
    /// with nothing left pointing at it - the failure is not the crash, it is the device.
    /// A named error on the screen is an answer. A dead window is a device somebody has
    /// to find with disk management.
    /// </remarks>
    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        // A read under way is about to replace the plan this button would build from.
        if (_reading.IsReading || !_custody.CanCreate(_device) || _device is not { } device
            || !_custody.TryBeginCreating())
        {
            return;
        }

        // Taken before the button goes inert, so a creation that fails hands the keyboard
        // back to it - W12 measured the next Space press going nowhere (lesson C4).
        IInputElement? focused = FocusReturn.Take(this);

        ClearResults();
        Refresh();

        // Captured rather than read from the field inside the lambda. A field read at
        // the moment a callback happens is the shape W2 had to repair in the adapter:
        // by then the field can hold something else, or nothing.
        _executor ??= DeviceExecutors.NewExecutor();
        IscsiDeviceExecutor executor = _executor;
        DeviceCustody custody = _custody;
        IRunLock runLock = _runLock;

        // Set by the worker when the run lock refused, read once the creation has answered.
        RunLockTaking? lockRefused = null;

        try
        {
            CreateOutcome created = await Task.Run(() =>
            {
                // 🔴 THE RUN LOCK, BEFORE ANYTHING IS BUILT - ADR-67 point 4. Another run on this
                // machine holding a device is a refusal with a sentence, not a collision on the
                // port halfway through creation.
                RunLockTaking taking = runLock.TryTake();

                if (taking.Hold is not { } lockHeld)
                {
                    lockRefused = taking;
                    return CreateOutcome.Failed(
                        taking.Answer == RunLockAnswer.CouldNotAsk
                            ? ApplicationMessageKeys.RunLockUnavailable
                            : ApplicationMessageKeys.RunLockHeldByAnotherRun,
                        ExitCode.Runtime);
                }

                // 🔴 INSIDE A CREATION THE LAST RESORT WAITS FOR - OBS-108. A process ending
                // while this runs (logging off, the application shutting down) waits for the
                // executor to answer and then releases what it made. Nothing follows the
                // creation on this thread, so there is nothing to stop.
                using IDisposable underWay = LastResort.CreationUnderWay();
                bool held = false;

                try
                {
                    CreateOutcome outcome = executor.Create(device);

                    // 🔴 HELD ON THIS THREAD, THE MOMENT THE EXECUTOR ANSWERS. Waiting for the
                    // continuation on the interface thread left a gap with a device attached
                    // and no last resort registered - DeviceCustody says why that matters.
                    // The lock goes with the device: whichever way the release comes, it lets go
                    // of the lock once the release has answered.
                    if (outcome.Succeeded)
                    {
                        DeviceId made = outcome.Device;
                        custody.Hold(() =>
                        {
                            try
                            {
                                return executor.Release(made);
                            }
                            finally
                            {
                                lockHeld.Dispose();
                            }
                        });
                        held = true;
                    }

                    return outcome;
                }
                finally
                {
                    // Nothing held, nothing for the lock to guard any more - a failed creation
                    // and one that threw both let it go here.
                    if (!held)
                    {
                        lockHeld.Dispose();
                    }
                }
            }).ConfigureAwait(true);

            if (!created.Succeeded)
            {
                _custody.CreationEnded();
            }

            ShowCreation(created, device, executor, lockRefused);
        }
#pragma warning disable CA1031 // everything: a throw leaving an event handler ends the application with a device attached
        catch (Exception failure)
#pragma warning restore CA1031
        {
            _custody.CreationEnded();
            ShowThrownWhileCreating(failure);
        }
        finally
        {
            Refresh();

            // Only a failure leaves the button usable. A device that is held keeps it inert,
            // and the focus stays where it is.
            FocusReturn.GiveBack(focused, this);
        }
    }

    /// <param name="lockRefused">
    /// The run lock's answer when it refused, or null when the executor was asked. A refusal never
    /// reached the executor, so whatever the executor caught belongs to an earlier attempt and is
    /// not shown.
    /// </param>
    private void ShowCreation(
        CreateOutcome created, DeviceProperties device, IscsiDeviceExecutor executor, RunLockTaking? lockRefused)
    {
        // Everything the executor could not tidy up, said out loud. These arrive whether
        // the attempt succeeded or not, so they are shown before the verdict rather than
        // only on the unhappy path.
        LeftoverMessages.ItemsSource = created.LeftoverMessageKeys.Select(Text).ToList();

        var lines = new List<string>();
        if (created.Succeeded)
        {
            lines.Add(Text(UiStrings.CreateSucceeded));

            // What was really made, rather than what was asked for. The two can differ
            // even on a success, because FAT12 and FAT16 share one name in the
            // formatting API and the width follows the volume size.
            if (device.FileSystem is not null && executor.CreatedFileSystem is { } made)
            {
                lines.Add(made);
            }
        }
        else
        {
            lines.Add(Text(UiStrings.CreateFailed));
            if (created.MessageKey is { } key)
            {
                lines.Add(Text(key));
            }

            if (lockRefused is { } refusal)
            {
                // The system's own words, when it refused the question itself.
                if (refusal.Detail.Length > 0)
                {
                    lines.Add(refusal.Detail);
                }
            }
            else if (executor.CreationFailure is { } caught)
            {
                // What the executor caught and took down after - its own sentence is above,
                // and only the exception knows which call threw. Type and message, as for a
                // release that threw: a stack trace on a screen helps nobody who reads it.
                lines.Add($"{caught.GetType().FullName}: {caught.Message}");
            }
        }

        CreateResult.Text = string.Join(Environment.NewLine, lines);
        CreateResult.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Shows a failure the storage layer threw rather than reported.
    /// </summary>
    /// <remarks>
    /// The system's own sentence travels beside ours. "It failed" and "it failed because
    /// access was denied" are two different repairs, and this window is the only place
    /// the second one can reach a person.
    ///
    /// ⚠️ The wording says the device MAY exist, because that is the truth: the throw can
    /// have come from anywhere on that path, including after the device appeared.
    /// Claiming either way would be a statement nobody measured.
    ///
    /// Rarer since W12: the executor now catches what is thrown once it has started
    /// building and takes it down itself, reporting CreationThrew through the ordinary
    /// path above. What still arrives here escaped before that guard or around it.
    /// </remarks>
    private void ShowThrownWhileCreating(Exception failure)
    {
        CreateResult.Text = string.Join(
            Environment.NewLine,
            Text(UiStrings.CreateThrew),
            failure.Message);

        CreateResult.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Releases what this window holds, on screen, before letting the close through.
    /// </summary>
    /// <remarks>
    /// 🔴 THE CLOSE IS CANCELLED SO THAT THERE IS STILL A SCREEN TO WRITE ON. That is the
    /// whole repair for S-38: the old code released after the window had gone and then
    /// reported the residue to a console this executable does not have.
    ///
    /// A close arriving while the storage layer is being waited on is refused outright.
    /// Letting it through would drop the only reference to a device that is in the middle
    /// of being built.
    ///
    /// ⚠️ NOT EVERY CLOSE COMES THROUGH HERE, and OnClosed covers the two that do not
    /// (Window.Closing in the WPF documentation, read 2026-10-27): during an application
    /// shutdown this runs but the cancel is ignored, and when the session ends it does
    /// not run at all.
    /// </remarks>
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnClosing(e);

        switch (_custody.AnswerClose())
        {
            case CloseAnswer.RefuseWhileWorking:
                e.Cancel = true;

                // The sentence names the wait that is really happening. Creating and
                // releasing both hold this window open and they are not interchangeable to
                // somebody deciding whether to wait.
                ReleaseResult.Text = Text(_custody.WorkingKey ?? UiStrings.ReleaseWorking);
                ReleaseResult.Visibility = Visibility.Visible;
                return;

            case CloseAnswer.ReleaseFirst:
                e.Cancel = true;
                ReleaseThenClose();
                return;

            default:
                return;
        }
    }

    /// <summary>Releases off this thread, then closes or stays to show what it found.</summary>
    /// <remarks>
    /// No catch here, unlike the creating path: the custody releases through
    /// SingleRelease, which turns a throw into an outcome with the exception's words beside
    /// it, so there is nothing left that could escape and end the application.
    /// </remarks>
    private async void ReleaseThenClose()
    {
        Refresh();

        DeviceCustody custody = _custody;
        ReleaseReport? report = await Task.Run(custody.Release).ConfigureAwait(true);

        Refresh();

        // 🔴 NOTHING TO READ MEANS THE CLICK WORKS. Today that never happens after a
        // successful creation - ReleaseReport.NothingToRead says why - so closing a window
        // that held a device takes two clicks, and the second one reads two true leftovers.
        if (report is null || report.NothingToRead)
        {
            Close();
            return;
        }

        LeftoverMessages.ItemsSource =
            report.ResidueKeys.Count > 0 ? report.ResidueKeys.Select(Text).ToList() : null;

        var lines = report.LineKeys.Select(Text).ToList();
        if (report.PulledOut is { } pulled)
        {
            lines.Add(ScreenNarrator.Render(pulled, _culture));
        }

        if (report.FailureDetail.Length > 0)
        {
            lines.Add(report.FailureDetail);
        }

        lines.Add(Text(UiStrings.ReleaseHasSomethingToRead));
        ReleaseResult.Text = string.Join(Environment.NewLine, lines);
        ReleaseResult.Visibility = Visibility.Visible;
    }

    /// <summary>Lets go of the device if the window went without a close, then of the executor.</summary>
    /// <remarks>
    /// 🔴 RELEASED HERE WHEN STILL HELD, BEFORE ANYTHING IS LET GO - W12, OBS-83. An
    /// application shutdown closes this window even though OnClosing cancelled, and until
    /// W12 this method then withdrew the last resort and disposed the executor, which stops
    /// our server and logs nothing out. The release blocks this thread, and that is the
    /// right price: the window is gone, nobody is clicking, and the alternative is a disk
    /// nobody takes down. When the release already happened - on the close path, or through
    /// the last resort before a shutdown - this returns what it found at once.
    ///
    /// What it found is not shown, because there is no screen left. The next run names
    /// anything left behind (NoteLeftoversFromEarlierRuns in the executor).
    ///
    /// 🔴 A CREATION UNDER WAY IS WAITED FOR FIRST - OBS-108. The last resort waits for the
    /// executor to answer and runs the release custody registered then. Only after that may
    /// the executor be disposed: disposing it under a creation stops our server beneath a
    /// login in progress.
    /// </remarks>
    protected override void OnClosed(EventArgs e)
    {
        // A read still under way has no screen left to answer on, and nothing is held yet.
        _reading.Abandon();

        if (_custody.Phase == CustodyPhase.Creating)
        {
            _ = LastResort.Release();
        }

        _ = _custody.Release();

        LastResort.Forget();

        if (_executor is { } executor)
        {
            executor.Dispose();
            _executor = null;
        }

        base.OnClosed(e);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
