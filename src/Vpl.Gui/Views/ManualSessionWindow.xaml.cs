using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Adapters.Observation;
using Vpl.Adapters.Storage;
using Vpl.Application.Sessions;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;

namespace Vpl.Gui.Views;

/// <summary>The screen on which a person switches faults on and off - ADR-78.</summary>
/// <remarks>
/// What it shows is worked out by <see cref="ManualStatus"/>, <see cref="ManualDeviceChoice"/> and
/// <see cref="ManualFaultForm"/>, which run without a window. What it does goes through
/// <see cref="RunningSession"/>, the same session the command line holds.
///
/// 🔴 THIS WINDOW CREATES A DEVICE WHEN ITS BUTTON IS PRESSED AND IN NO OTHER WAY. Nothing in an argument, a
/// file or a carried form presses it.
///
/// ⚠️ A device never outlives the window. Closing asks once, releases the device and closes then. Logging off
/// and a failure nobody caught go through <see cref="LastResort"/>, which the session registers with.
/// </remarks>
public partial class ManualSessionWindow : Window
{
    private static readonly TimeSpan PulseInterval = TimeSpan.FromMilliseconds(250);

    private readonly string _culture = App.Language;
    private readonly bool _hasCreationRights = IscsiDeviceExecutor.HasCreationRights();
    private readonly DispatcherTimer _pulse;
    private RunningSession? _session;
    private string _createNote;
    private bool _closeWhenReleased;
    private bool _wasPulledOut;

    /// <summary>The screen, with a device chosen and nothing created.</summary>
    /// <param name="choice">The device to begin with.</param>
    /// <param name="scenarioPath">A scenario file whose device may be wanted, or empty.</param>
    /// <param name="notice">What to say about how the window was started, or null.</param>
    public ManualSessionWindow(ManualDeviceChoice choice, string scenarioPath, string? notice)
    {
        InitializeComponent();
        Title = UiStrings.WindowTitleFor(ManualStrings.Heading, _culture);
        Heading.Text = Text(ManualStrings.Heading);
        Explanation.Text = Text(ManualStrings.Explanation);
        DeviceSection.Header = Text(ManualStrings.DeviceSection);
        FaultSection.Header = Text(ManualStrings.FaultSection);
        Elevation.ExplanationKey = ManualStrings.ElevationNeeded;
        CreateButton.Content = Text(UiStrings.ActionCreate);
        ReleaseConfirmation.ConfirmKey = ManualStrings.ActionConfirmRelease;
        ReleaseConfirmation.KeepKey = ManualStrings.ActionKeepDevice;
        SaveButton.Content = Text(ManualStrings.ActionSave);
        SaveNote.Text = Text(ManualStrings.SaveNote);
        StayOnTop.Content = Text(ManualStrings.StayOnTop);
        _createNote = notice ?? Text(ManualStrings.CreateNote);
        _pulse = new DispatcherTimer(PulseInterval, DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher);
        _pulse.Stop();
        DeviceChoice.Choice = choice;

        if (!string.IsNullOrWhiteSpace(scenarioPath))
        {
            DeviceChoice.ScenarioPath = scenarioPath;
        }

        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    // ----- the session ---------------------------------------------------------------------

    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_session is not null || DeviceChoice.Device is not { } device)
        {
            return;
        }

        RunningSession session = Begin(device);
        ExitCode code;

        try
        {
            code = await session.RunAsync(NarratorOf(Watch), DeviceExecutors.Create, Instruments()).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // everything: a throw leaving an event handler ends the application with a device attached
        catch (Exception failure)
#pragma warning restore CA1031
        {
            Watch.Say(UiStrings.Render(ManualStrings.SessionThrew, _culture, $"{failure.GetType().FullName}: {failure.Message}"));
            code = ExitCode.Runtime;
        }

        _pulse.Stop();
        bool wasReady = session.State is not null;
        await session.CloseAsync().ConfigureAwait(true);
        End(code, wasReady);
    }

    private RunningSession Begin(DeviceProperties device)
    {
        var session = new RunningSession(device);
        _session = session;
        _closeWhenReleased = false;
        _wasPulledOut = false;
        Faults.Device = device;
        Watch.Begin();
        WatchSection.Header = Text(ManualStrings.TrafficSection);
        Refresh();
        WindowSizing.GrowToContent(this);
        Page.ScrollToTop();
        _pulse.Start();
        return session;
    }

    private void End(ExitCode code, bool wasReady)
    {
        bool wentWell = code is ExitCode.Ok or ExitCode.Interrupted or ExitCode.Terminated;
        _session = null;
        Topmost = false;
        StayOnTop.IsChecked = false;
        ReleaseConfirmation.Withdraw();
        Watch.End();
        WatchSection.Header = Text(ManualStrings.JournalSection);
        string afterTrouble = wasReady ? ManualStrings.SessionOverWithTrouble : ManualStrings.SessionNeverBegan;
        _createNote = Text(wentWell ? ManualStrings.SessionOver : afterTrouble);

        // Whoever closed the window has seen it off, unless there is something they have to read.
        if (_closeWhenReleased && wentWell)
        {
            Close();
            return;
        }

        _closeWhenReleased = false;
        Refresh();
        Page.ScrollToTop();
        _ = CreateButton.Focus();
    }

    /// <summary>A narrator that writes into the journal, a line at a time and in order.</summary>
    private ScreenNarrator NarratorOf(SessionWatch watch)
    {
        Dispatcher dispatcher = Dispatcher;
        return new ScreenNarrator(_culture, line => dispatcher.Post(() => watch.Say(line)));
    }

    // Replacing a file was agreed to in the dialog that named it, so the store may.
    private static SessionInstruments Instruments() =>
        new(new MachineRunLock(), TimeProvider.System, new SessionFile(mayReplace: true), new EtwIoMonitor { NameOf = ProcessNames.Of });

    // ----- what can be asked for -------------------------------------------------------------

    private void OnSwitchOn(object? sender, FaultChosenEventArgs e) => Ask(new SessionCommand(SessionRequest.SwitchOn, Fault: e.Fault));

    private void OnRepair(object? sender, EventArgs e) => Ask(new SessionCommand(SessionRequest.MakeHealthy));

    private void OnCancelWaiting(object? sender, EventArgs e) => Ask(new SessionCommand(SessionRequest.Cancel));

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog
        {
            Filter = Text(ManualStrings.ScenarioSaveFilter),
            FileName = Text(ManualStrings.ScenarioFileName),
            DefaultExt = ".yaml",
            AddExtension = true,
            OverwritePrompt = true,
            DefaultDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };

        if (picker.ShowDialog(this) == true)
        {
            Ask(new SessionCommand(SessionRequest.Save, Path: picker.FileName));
        }
    }

    private void Ask(SessionCommand command)
    {
        _ = _session?.Ask(command);
        Refresh();
    }

    // ----- letting the device go --------------------------------------------------------------

    private void OnRelease(object? sender, EventArgs e) => AskBeforeReleasing(ManualStrings.ReleaseQuestion);

    /// <summary>
    /// Asks, unless the device is still being created: nothing can be lost with a device nobody has used.
    /// </summary>
    private void AskBeforeReleasing(string questionKey)
    {
        if (_session?.State is not { } state)
        {
            Release();
            return;
        }

        ReleaseConfirmation.Ask(state.HasUnsavedFaults
            ? $"{Text(questionKey)} {Text(ManualStrings.NotSavedYet)}"
            : Text(questionKey));
    }

    private void OnReleaseConfirmed(object? sender, EventArgs e) => Release();

    private void OnDeviceKept(object? sender, EventArgs e) => _closeWhenReleased = false;

    private void Release()
    {
        _session?.Release(InterruptionSource.Person);
        Refresh();
    }

    // ----- what is on the screen ---------------------------------------------------------------

    private void OnDeviceChanged(object? sender, EventArgs e)
    {
        // Told while the window is being made as well, before there is anything to refresh.
        if (_pulse is not null)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        bool hasDevice = _session is not null;
        BeforeDevice.Visibility = hasDevice ? Visibility.Collapsed : Visibility.Visible;
        WithDevice.Visibility = hasDevice ? Visibility.Visible : Visibility.Collapsed;
        Afterwards.Visibility = WithDevice.Visibility;
        Screens.HeldBecause = hasDevice ? ManualStrings.ScreenHeldByDevice : null;

        if (_session is { } session)
        {
            WatchColumn.Visibility = Visibility.Visible;
            RefreshSession(session);
        }
        else
        {
            RefreshChoice();
        }
    }

    private void RefreshChoice()
    {
        Elevation.Visibility = _hasCreationRights ? Visibility.Collapsed : Visibility.Visible;
        CreateButton.IsEnabled = _hasCreationRights && DeviceChoice.Device is not null;
        CreateNote.Text = _createNote;
    }

    private void RefreshSession(RunningSession session)
    {
        SessionState? state = session.State;
        var status = ManualStatus.Of(state, session.Phase, session.IsBusy, session.ReleaseAsked, _culture);
        Status.Show(status, [.. (state?.Trouble ?? []).Select(line => ScreenNarrator.Render(line, _culture))]);
        Faults.CanSwitchOn = status.CanSwitchOn;
        Faults.DeviceIsOut = status.IsPulledOut;
        SaveButton.IsEnabled = state is not null && !session.ReleaseAsked && !session.IsBusy;

        if (state is not null)
        {
            Watch.Show(state);

            // A device pulled out leaves the desktop with nothing to work on, so its way back comes into sight.
            if (state.IsPulledOut && !_wasPulledOut)
            {
                Status.BringIntoView();
            }

            _wasPulledOut = state.IsPulledOut;
        }
    }

    private void OnStayOnTop(object sender, RoutedEventArgs e) => Topmost = StayOnTop.IsChecked == true;

    private void OnScreenChosen(object? sender, ScreenChosenEventArgs e) => ScreenNavigator.GoTo(e.Screen, this);

    private void OnRestartAsAdministrator(object? sender, EventArgs e)
    {
        string form = FormHandover.Of(DeviceChoice.ScenarioPath, null, null, Environment.CurrentDirectory).Encode();
        ElevatedRestartAnswer answer = ElevatedRestart.Start(
        [
            .. App.CarriedArguments(),
            App.ManualScreenArgument,
            DeviceChoice.Choice.ToArgument(),
            FormHandover.ArgumentPrefix + form,
        ]);
        Elevation.AnswerText = RunScreenModel.ElevationAnswerText(answer, _culture);

        if (answer.Outcome == ElevatedRestartOutcome.Started)
        {
            Close();
        }
    }

    // ----- closing -----------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);

        if (_session is not { } session)
        {
            return;
        }

        e.Cancel = true;
        _closeWhenReleased = true;

        if (!session.ReleaseAsked)
        {
            AskBeforeReleasing(ManualStrings.CloseQuestion);
        }
    }

    /// <summary>
    /// The window is gone. With a session still under way that means the application is being shut down around
    /// it, so the device goes the way of the last resort.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        _pulse.Stop();
        DeviceChoice.Abandon();

        if (_session is { } session)
        {
            session.Release(InterruptionSource.System);
            _ = LastResort.Release();
        }

        base.OnClosed(e);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
