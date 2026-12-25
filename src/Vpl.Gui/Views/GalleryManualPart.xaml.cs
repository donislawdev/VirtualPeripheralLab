using System.Windows.Controls;
using Vpl.Application.Sessions;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;

namespace Vpl.Gui.Views;

/// <summary>Everything the manual screen is built from, in every state, without a device.</summary>
/// <remarks>
/// The states go through <see cref="ManualStatus"/> and the forms, as on the screen, so a sentence or a rule
/// changed there is changed here. Only the numbers and the drive letter are samples.
/// </remarks>
public partial class GalleryManualPart : UserControl
{
    private readonly string _culture = App.Language;

    /// <summary>The part with every sample filled in.</summary>
    public GalleryManualPart()
    {
        InitializeComponent();
        ShowControls();
        ShowForm();
        ShowSwitchAndQuestion();
        ShowCards();
        ShowForms();
        ShowTraffic();
        ShowPrograms();
    }

    private void ShowControls()
    {
        ChoicesCaption.Text = Text(ManualStrings.GalleryChoices);

        foreach (ListBox list in new[] { ChoicesNormal, ChoicesDisabled })
        {
            list.ItemsSource = new[] { Text(ManualStrings.KindUsb), Text(ManualStrings.KindFixed), Text(UiStrings.ActionOverlong) };
            list.SelectedIndex = 0;
        }

        CheckOff.Content = Text(ManualStrings.StayOnTop);
        CheckOn.Content = Text(ManualStrings.StayOnTop);
        CheckDisabled.Content = Text(UiStrings.ActionOverlong);
    }

    private void ShowForm()
    {
        FormCaption.Text = Text(ManualStrings.GalleryForm);
        Choice[] choices =
        [
            new(1, Text(ManualStrings.StartNow), Text(ManualStrings.StartNowNote)),
            new(2, Text(ManualStrings.StartAfterBytes), Text(ManualStrings.StartAfterBytesNote)),
        ];
        RowWithNote.Offer(Text(ManualStrings.StartLabel), choices, 2, "sampleRow");
        RowUnlabelled.Offer(Text(ManualStrings.StartLabel), choices, 1, "sampleRowUnlabelled");
        FieldEmpty.DataContext = Field(string.Empty, string.Empty);
        FieldWithProblem.DataContext = Field(
            Text(UiStrings.SampleLongest),
            UiStrings.Render(SessionRefusalKeys.SettingOutOfRange, _culture, FaultSettings.DelayMs, 1, 20000));
        FieldDisabled.DataContext = Field("1000", string.Empty);
    }

    private SettingField Field(string typed, string problem) =>
        new("sampleField", FaultSettings.DelayMs, UiStrings.Render(ManualStrings.DelayHint, _culture, 1, 20000))
        {
            Text = typed,
            Problem = problem,
        };

    private void ShowSwitchAndQuestion()
    {
        SwitchCaption.Text = Text(ManualStrings.GallerySwitch);
        SwitchHeld.HeldBecause = ManualStrings.ScreenHeldByDevice;

        QuestionCaption.Text = Text(ManualStrings.GalleryQuestion);
        Question.ConfirmKey = ManualStrings.ActionConfirmRelease;
        Question.KeepKey = ManualStrings.ActionKeepDevice;
        Question.Show(Text(ManualStrings.ReleaseQuestion));
    }

    private void ShowCards()
    {
        CardCaption.Text = Text(ManualStrings.GalleryCard);
        FaultByHand latency = FaultByHand.Read(
            FaultNames.Latency, [KeyValuePair.Create(FaultSettings.DelayMs, "1000")], SessionDevice.Usual).Fault!;
        SessionState ready = SampleState();
        Show(CardCreating, null, RunPhase.CreatingDevice);
        Show(CardHealthy, ready, RunPhase.HoldingDevice);
        Show(CardActing, ready with { Acting = latency }, RunPhase.HoldingDevice);
        Show(CardWaiting, ready with { Waiting = new SessionWait(latency, 3L << 20, null) }, RunPhase.HoldingDevice, Text(UiStrings.SampleLongest));
        Show(CardOut, ready with { IsPulledOut = true, DriveLetter = null }, RunPhase.HoldingDevice);
        Show(CardReleasing, ready, RunPhase.ReleasingDevice);
    }

    private void Show(DeviceStatusCard card, SessionState? state, RunPhase phase, params string[] trouble) =>
        card.Show(ManualStatus.Of(state, phase, isBusy: false, releaseAsked: false, _culture), trouble);

    private static SessionState SampleState() => new(
        null, null, false, 'E', 48L << 20, 5L << 20, new FaultCounters(1146, 12, 512, 40, 65536, 0, 0, 61, 12), 1, 0, 0, true, [],
        new DeviceUseReading(IsWatching: true, MissedSome: false, string.Empty, [], [], 0), null, []);

    private void ShowForms()
    {
        DeviceCaption.Text = Text(ManualStrings.DeviceSection);
        DeviceWithBadName.Choice = ManualDeviceChoice.Usual with { Sort = DeviceSort.FixedDisk, FileSystem = "FAT32", Label = "123456789012" };
        DeviceOfScenario.Choice = ManualDeviceChoice.Usual with { Sort = DeviceSort.FromScenario };

        FaultCaption.Text = Text(ManualStrings.FaultSection);
        FaultRefused.Refuse(Text(UiStrings.SampleLongest));
        FaultRefused.CanSwitchOn = false;
        FaultRefused.DeviceIsOut = true;
    }

    private void ShowTraffic()
    {
        WatchCaption.Text = Text(ManualStrings.TrafficSection);
        var clock = new SampleClock();
        var history = new TrafficHistory(clock);
        SessionState state = SampleState();

        // Eleven quiet seconds, then a program that saves in waves.
        for (int second = 1; second <= TrafficHistory.Length; second++)
        {
            long waves = Math.Max(0, second - 11);
            clock.Second = second;
            _ = history.Take(state.BytesWritten * waves * waves / 2401, state.BytesRead * (waves / 7) / 7);
        }

        TrafficBusy.Follow(history);
        TrafficBusy.Show(state);
        WatchOver.Say(Text(UiStrings.CreateSucceeded));
        WatchOver.End();
    }

    private void ShowPrograms()
    {
        SessionState nobody = SampleState();
        string longest = Text(UiStrings.SampleLongest);
        ProgramsNone.Show(nobody);
        ProgramsUnknown.Show(nobody with { Use = DeviceUseReading.NotWatching(longest) });
        ProgramsBusy.Show(nobody with
        {
            Use = nobody.Use with
            {
                MissedSome = true,
                Programs = [new("robocopy", 48L << 20, 0, 0), new(longest, 1L << 40, 512, 1200), new(null, 0, 3, 0)],
                Troubles =
                [
                    new("robocopy", @"photos\2026.zip", IoOperation.Write, DeviceErrors.Refused, CameLater: true, 12, 1, 12),
                    new(null, longest, IoOperation.Open, DeviceErrors.WriteProtected, CameLater: false, 1200, 2, 1212),
                ],
                NotListed = 7,
            },
            LostFiles = [@"photos\2026.zip", longest],
        });
    }

    private string Text(string key) => UiStrings.Render(key, _culture);

    /// <summary>A clock the samples move by hand, so that a minute of traffic is there at once.</summary>
    private sealed class SampleClock : TimeProvider
    {
        public long Second { get; set; }

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => Second;
    }
}
