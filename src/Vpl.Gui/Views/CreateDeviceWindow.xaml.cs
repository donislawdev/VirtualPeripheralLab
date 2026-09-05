using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;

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

    /// <summary>The device this window made, while it still holds it.</summary>
    private DeviceId? _created;

    /// <summary>The device the loaded scenario describes, or null when there is not one.</summary>
    private DeviceProperties? _device;

    /// <summary>
    /// Which wait is happening right now, as a message key, or null when none is.
    /// </summary>
    /// <remarks>
    /// Read by the close handler as well as by the buttons. A close arriving while a
    /// device is being built would drop the only reference to something about to exist,
    /// so it is refused rather than raced.
    ///
    /// ⚠️ THE KEY RATHER THAN A FLAG, because there are two waits and the close handler
    /// has to name the right one. A boolean made it say "creating the device" to somebody
    /// who clicked again during the release, which is a sentence about the wrong half of
    /// the window's life.
    /// </remarks>
    private string? _workingKey;

    /// <summary>Whether the release has already run and had its say.</summary>
    /// <remarks>
    /// The close is cancelled exactly once. Without this the second close would cancel
    /// itself again, and a window that will not shut is worse than one that shuts too
    /// eagerly.
    /// </remarks>
    private bool _released;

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

        // The title names THIS screen - see UiStrings.WindowTitleFor for why that is a
        // repair rather than a nicety.
        Title = UiStrings.WindowTitleFor(UiStrings.CreateHeading, _culture);
        VirtualBadge.Text = Text(UiStrings.VirtualDeviceBadge);
        Heading.Text = Text(UiStrings.CreateHeading);
        Explanation.Text = Text(UiStrings.CreateExplanation);
        ScenarioLabel.Text = Text(UiStrings.ScenarioFileLabel);
        LoadButton.Content = Text(UiStrings.ActionLoad);
        CreateButton.Content = Text(UiStrings.ActionCreate);

        ScenarioPath.Text = scenarioPath;
        Status.Text = Text(UiStrings.NothingLoadedYet);

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            Show(DeviceScreenModel.Read(scenarioPath));
        }
    }

    private void OnLoad(object sender, RoutedEventArgs e) =>
        Show(DeviceScreenModel.Read(ScenarioPath.Text));

    private void Show(DeviceScreenOutcome outcome)
    {
        Status.Text = Text(outcome.StatusKey);
        Plan.Show(outcome.Properties);

        _device = outcome.Properties;

        // Enabled only when the core says every property a device needs is stated. The
        // same list the command refuses over, read from the same record, so the button
        // and the command cannot come to different conclusions.
        CreateButton.IsEnabled = _device is not null && _device.MissingForCreation.Count == 0;

        // A result from an earlier attempt is cleared rather than left standing beside a
        // newly loaded scenario, where it would read as belonging to it.
        CreateResult.Visibility = Visibility.Collapsed;
        CreateResult.Text = string.Empty;
        ReleaseResult.Visibility = Visibility.Collapsed;
        ReleaseResult.Text = string.Empty;
        LeftoverMessages.ItemsSource = null;
    }

    /// <summary>
    /// Builds the device, off this thread, and says so while it happens.
    /// </summary>
    /// <remarks>
    /// 🔴 THE CATCH IS DELIBERATELY EVERYTHING AND IS NOT A HABIT TO COPY. Everywhere
    /// else in this product a narrow catch is the rule. Here an escaping exception ends
    /// the application, and the application ending is what leaves a real disk attached
    /// with nothing left pointing at it - the failure is not the crash, it is the device.
    /// A named error on the screen is an answer; a dead window is a device somebody has
    /// to find with disk management.
    /// </remarks>
    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_device is not { } device || _workingKey is not null)
        {
            return;
        }

        BeginWorking(UiStrings.CreateWorking);

        // Captured rather than read from the field inside the lambda. A field read at
        // the moment a callback happens is the shape W2 had to repair in the adapter:
        // by then the field can hold something else, or nothing.
        _executor ??= new IscsiDeviceExecutor();
        IscsiDeviceExecutor executor = _executor;

        try
        {
            CreateOutcome created = await Task.Run(() => executor.Create(device));

            ShowCreation(created, device, executor);
        }
        catch (Exception failure)
        {
            ShowThrownWhileCreating(failure);
        }
        finally
        {
            EndWorking();
        }
    }

    private void ShowCreation(CreateOutcome created, DeviceProperties device, IscsiDeviceExecutor executor)
    {
        // Everything the executor could not tidy up, said out loud. These arrive whether
        // the attempt succeeded or not, so they are shown before the verdict rather than
        // only on the unhappy path.
        LeftoverMessages.ItemsSource = created.LeftoverMessageKeys.Select(Text).ToList();

        var lines = new List<string>();
        if (created.Succeeded)
        {
            _created = created.Device;

            // From this point a real device is attached, so the process must not be able
            // to end without at least trying to let go of it.
            string culture = _culture;
            DeviceId held = created.Device;
            LastResort.Register(() => ReleaseWithoutAScreen(executor, held, culture));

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
    /// </remarks>
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        base.OnClosing(e);

        if (_workingKey is { } waiting)
        {
            e.Cancel = true;

            // The sentence names the wait that is really happening. Creating and
            // releasing both hold this window open and they are not interchangeable to
            // somebody deciding whether to wait.
            ReleaseResult.Text = Text(waiting);
            ReleaseResult.Visibility = Visibility.Visible;
            return;
        }

        if (_released || _created is null)
        {
            return;
        }

        e.Cancel = true;
        ReleaseThenClose();
    }

    private async void ReleaseThenClose()
    {
        if (_executor is not { } executor || _created is not { } device)
        {
            _released = true;
            Close();
            return;
        }

        BeginWorking(UiStrings.ReleaseWorking);

        var lines = new List<string>();
        IReadOnlyList<string> residue = [];

        try
        {
            ReleaseOutcome released = await Task.Run(() => executor.Release(device));

            lines.Add(Text(released.Succeeded ? UiStrings.ReleaseSucceeded : UiStrings.ReleaseFailed));
            if (!released.Succeeded && released.MessageKey is { } failure)
            {
                lines.Add(Text(failure));
            }

            residue = [.. released.ResidueMessageKeys.Select(Text)];
        }
        catch (Exception failure)
        {
            // Same reasoning as the catch on the creating path, and one step more
            // pressing: a throw here would end the application while the device is still
            // attached, on the way out of the one screen that could have said so.
            lines.Add(Text(UiStrings.ReleaseFailed));
            lines.Add(failure.Message);
        }

        _released = true;
        _created = null;
        LastResort.Forget();
        EndWorking();

        LeftoverMessages.ItemsSource = residue.Count > 0 ? residue : null;

        // 🔴 NOTHING TO READ MEANS THE CLICK WORKS. Staying open to announce a clean
        // release would make every close take two clicks, and a window that always needs
        // a second click is a window nobody reads the first time.
        bool cleanAndQuiet =
            residue.Count == 0
            && lines.Count == 1
            && string.Equals(lines[0], Text(UiStrings.ReleaseSucceeded), StringComparison.Ordinal);

        if (cleanAndQuiet)
        {
            Close();
            return;
        }

        lines.Add(Text(UiStrings.ReleaseHasSomethingToRead));
        ReleaseResult.Text = string.Join(Environment.NewLine, lines);
        ReleaseResult.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Releases a device with no window left to report to, for the application's use.
    /// </summary>
    /// <remarks>
    /// Static, and takes everything it needs, because it runs when this instance may be
    /// in any state at all - including part way through the failure that caused it to be
    /// called. It touches no control: whatever it returns is somebody else's to display.
    /// </remarks>
    private static IReadOnlyList<string> ReleaseWithoutAScreen(
        IscsiDeviceExecutor executor, DeviceId device, string culture)
    {
        ReleaseOutcome released = executor.Release(device);

        var lines = new List<string>
        {
            UiStrings.Render(
                released.Succeeded ? UiStrings.ReleaseSucceeded : UiStrings.ReleaseFailed,
                culture),
        };

        if (!released.Succeeded && released.MessageKey is { } failure)
        {
            lines.Add(UiStrings.Render(failure, culture));
        }

        lines.AddRange(released.ResidueMessageKeys.Select(key => UiStrings.Render(key, culture)));

        return lines;
    }

    /// <summary>Puts the screen into the state that says work is happening.</summary>
    /// <remarks>
    /// Every input goes inert and the pointer says wait. There is no spinner, and the
    /// view file says why: the freeze this replaces is gone because the work left this
    /// thread, and a progress control would mean styling one for the dark theme.
    /// </remarks>
    private void BeginWorking(string statusKey)
    {
        _workingKey = statusKey;
        Status.Text = Text(statusKey);
        CreateButton.IsEnabled = false;
        LoadButton.IsEnabled = false;
        ScenarioPath.IsEnabled = false;
        Cursor = Cursors.Wait;
    }

    private void EndWorking()
    {
        _workingKey = null;
        LoadButton.IsEnabled = true;
        ScenarioPath.IsEnabled = true;
        Cursor = null;

        // One device at a time. While this window holds one, a second press would replace
        // the field naming the first and leave it attached with nothing pointing at it.
        // After a failure there is nothing held, so the button comes back.
        CreateButton.IsEnabled =
            _created is null && _device is not null && _device.MissingForCreation.Count == 0;
    }

    /// <summary>Lets go of the executor once the window is really gone.</summary>
    /// <remarks>
    /// The device itself was released before the close was allowed through, so this is
    /// only the executor's own handles. The registration is withdrawn here as well as on
    /// the release path, because a window closed without ever creating anything never
    /// reaches that path.
    /// </remarks>
    protected override void OnClosed(EventArgs e)
    {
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
