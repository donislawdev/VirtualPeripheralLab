using System.Windows;
using Vpl.Adapters.Iscsi;
using Vpl.Adapters.Launch;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;
using Vpl.Core.Verdicts;

namespace Vpl.Gui.Views;

/// <summary>
/// The one screen showing every control in every state.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on
/// screen is a translation key and a view cannot hold one.
///
/// The verdict marks are the exception that proves the rule about names. The four
/// words are the values of verdictStatus from the glossary - identifiers that travel
/// inside scenario files and other people's repositories - so they stay English in
/// every language, exactly as fault names do. The SHAPE beside each one is what makes
/// the row readable without colour, and it is a mark rather than prose, so it is not
/// a translation either.
/// </remarks>
public partial class GalleryWindow : Window
{
    private readonly string culture;

    /// <summary>
    /// Dark chrome, asked for at the first moment the window manager can hear it.
    /// </summary>
    /// <remarks>
    /// Here rather than in the constructor because the window has no handle until its source
    /// is initialised, and the call is made against a handle. One step earlier it succeeds and
    /// does nothing, which is the quietest way for this to go wrong.
    /// </remarks>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public GalleryWindow()
    {
        InitializeComponent();

        // A plain language name, never a CultureInfo - see App for why the runtime's
        // culture machinery is out of reach here. The switch exists because rule 13
        // section 3 wants the longest translation lookable at, and because a person
        // wanting the tool in another language is an ordinary case.
        culture = App.Language;

        // The title names THIS screen. The screenshot tool prints it as proof of which
        // window it caught, and until 2026-09-05 all three answered the same thing.
        Title = UiStrings.WindowTitleFor(UiStrings.GalleryHeading, culture);
        Heading.Text = Text(UiStrings.GalleryHeading);
        Explanation.Text = Text(UiStrings.GalleryExplanation);

        ShowButtons();
        ShowTypography();
        ShowVerdicts();
        ShowInputs();
        ShowStates();
        ShowScenarioSummaries();
        ShowResult();
        ShowLogAndCopyButton();
        ShowElevationOffer();
        ShowActivityAndTheLongestText();
    }

    private void ShowButtons()
    {
        ButtonsCaption.Text = Text(UiStrings.CaptionButtons);
        ButtonNormal.Content = Text(UiStrings.ActionPreview);
        ButtonDisabled.Content = Text(UiStrings.ActionClose);
        ButtonEmpty.Content = string.Empty;
        ButtonOverlong.Content = Text(UiStrings.ActionOverlong);
        ButtonPrimaryNormal.Content = Text(UiStrings.ActionRun);
        ButtonPrimaryDisabled.Content = Text(UiStrings.ActionRun);
        ButtonDangerNormal.Content = Text(UiStrings.ActionStop);
        ButtonDangerDisabled.Content = Text(UiStrings.ActionStop);
    }

    private void ShowTypography()
    {
        TypeCaption.Text = Text(UiStrings.CaptionType);
        TypeDisplaySample.Text = Text(UiStrings.SampleDisplay);
        TypeTitleSample.Text = Text(UiStrings.SampleTitle);
        TypeBodySample.Text = Text(UiStrings.SampleBody);
        TypeCaptionSample.Text = Text(UiStrings.SampleCaption);
        TypeDisabledSample.Text = Text(UiStrings.SampleDisabled);
    }

    private void ShowVerdicts()
    {
        // The marks and status words come from the line itself now - the appearance
        // dictionary and the report writer. Only the rule names are set here, and they are
        // catalogue identifiers, so they are not translated either.
        VerdictsCaption.Text = Text(UiStrings.CaptionVerdicts);
        VerdictPassedLine.RuleName = "partial-file-left";
        VerdictFailedLine.RuleName = "ignored-error";
        VerdictBlockedLine.RuleName = "data-integrity";
        VerdictBlockedLine.Reason = Text(UiStrings.SampleVerdictReason);
        VerdictNotApplicableLine.RuleName = "unverified-read";
    }

    private void ShowInputs()
    {
        // THE STATES W6 ADDED, SHOWN WITH THE PRODUCT'S OWN SENTENCES rather than with
        // wording invented for display. Reusing the real keys is what stops this screen
        // from becoming a second copy: reword a message and the catalogue follows,
        // because there is only ever one place the words live.
        InputsCaption.Text = Text(UiStrings.CaptionInputs);
        InputNormal.Text = Text(UiStrings.SampleScenarioPath);
        InputDisabled.Text = Text(UiStrings.SampleScenarioPath);

        PathRowCaption.Text = Text(UiStrings.CaptionPathRow);
        PathRowNormal.FilePath = Text(UiStrings.SampleScenarioPath);
        PathRowDisabled.FilePath = Text(UiStrings.SampleScenarioPath);
        PathRowEmpty.FilePath = string.Empty;
        PathRowOverlong.FilePath = Text(UiStrings.SampleOverlongPath);
        PathRowApplication.FilePath = Text(UiStrings.SampleApplicationPath);
        PathRowFolder.FilePath = Text(UiStrings.SampleMountFolderPath);
    }

    private void ShowStates()
    {
        StatesCaption.Text = Text(UiStrings.CaptionStates);
        StateReading.Text = Text(UiStrings.ReadingScenario);
        StateWorking.Text = Text(UiStrings.CreateWorking);
        StateSucceeded.Text = Text(UiStrings.CreateSucceeded);
        StateFailed.Text = Text(UiStrings.CreateThrew);

        // The two things a run is documented as being unable to tidy up, which is what
        // makes them the honest sample: these are the sentences a person really meets.
        ResidueCaption.Text = Text(UiStrings.CaptionResidue);
        StateResidue.ItemsSource = new[]
        {
            Text(AdapterMessageKeys.TargetEntryRemains),
            Text(AdapterMessageKeys.InitiatorServiceLeftRunning),
        };

        BadgeCaption.Text = Text(UiStrings.CaptionBadge);

        SectionCaption.Text = Text(UiStrings.CaptionSection);
        SectionSample.Header = Text(UiStrings.SampleSectionHeading);
        SectionSampleBody.Text = Text(UiStrings.SampleBody);
    }

    private void ShowScenarioSummaries()
    {
        // Built by the screen's own model, so a change to how a description is cleaned, cut or
        // warned about shows here too. The scenario names are identifiers and stay as they are, the
        // description is a scenario's own words in the file's language.
        ScenarioSummaryCaption.Text = Text(UiStrings.CaptionScenarioSummary);
        string description = Text(UiStrings.SampleScenarioDescription);
        SummaryPlainSample.Show(ScenarioSummaryModel.Of(
            new ScenarioMeta("dying-pendrive", description, 0),
            new DeviceProperties { FileSystem = "exFAT", DriveLetter = RequestedDriveLetter.Auto },
            folder: null,
            culture));
        SummaryNoVolumeSample.Show(ScenarioSummaryModel.Of(
            new ScenarioMeta("no-file-system", description, 0), new DeviceProperties(), folder: null, culture));
        SummaryShortenedSample.Show(ScenarioSummaryModel.Of(
            new ScenarioMeta("long-description", string.Join(" ", Enumerable.Repeat(description, 4)), 0),
            new DeviceProperties { FileSystem = "exFAT" },
            folder: null,
            culture));
    }

    private void ShowResult()
    {
        // A run that broke an assertion, because that is the one tone this screen paints
        // red, and every status appears in its list. The facts are formatted through the
        // same keys the screen will use. Only the numbers and the device name are samples.
        ResultCaption.Text = Text(UiStrings.CaptionResult);

        // The two values the screen computes from the report rather than a single key: one line
        // per step (a step with a frequency modifier, a plain one, one that did not take effect),
        // and the numbers of the application's period, the longest value the card wraps.
        DeviceHold sampleHold = DeviceHold.None with { Created = true };
        FaultStepEvidence[] sampleSteps =
        [
            new(1, "write-error", FaultKind.WriteError, 1048576, 1064960, new FaultCounters(61, 12, 0, 0, 0, 0, 0, 61, 12), FaultStepFinding.TookEffect),
            new(2, "latency", FaultKind.Latency, 4194304, 4211712, new FaultCounters(40, 0, 0, 40, 0, 0, 0, 0, 0), FaultStepFinding.TookEffect),
            new(3, "write-protect", FaultKind.WriteProtect, 8388608, null, default, FaultStepFinding.ThresholdNotReached),
        ];
        var samplePeriod = new ApplicationPeriod(new FaultCounters(1146, 12, 0, 40, 0, 0, 0, 61, 12), 4894208);

        // The longest value of the monitor's row: numbers and a monitor that did not see everything.
        var sampleMonitor = new MonitorEvidence(
            MonitorCoverage.Incomplete, [MonitorCoverageReason.EventsLost], 14, 0, null, null, [], [], 0,
            new OutsideDeviceActivity(0, 0, 0))
        {
            OnDevice = new ApplicationOnDevice(4718592, 1048576, 23, 12, 31),
        };

        ResultSample.Show(new RunResultModel(
            RunScreenModel.ToneOf(Vpl.Core.ExitCode.AssertionFailed),
            Text(UiStrings.RunAssertionFailedHeadline),
            Text(UiStrings.RunAssertionFailedExplanation),
            [
                new RunFactRow(Text(UiStrings.FactExitCode), "10"),
                new RunFactRow(Text(UiStrings.FactFaults), UiStrings.Render(UiStrings.FactFaultsValue, culture, 3, 2)),
                new RunFactRow(Text(UiStrings.FactFaultEffects), RunFacts.FaultEffects(sampleSteps, sampleHold, culture)!),
                new RunFactRow(Text(UiStrings.FactApplication), UiStrings.Render(UiStrings.FactApplicationExited, culture, 0)),
                new RunFactRow(Text(UiStrings.FactApplicationPeriod), RunFacts.ApplicationPeriod(samplePeriod, culture)!),
                new RunFactRow(
                    Text(UiStrings.FactApplicationFiles),
                    RunFacts.ApplicationFiles(sampleMonitor, LaunchStep.Ran(0), culture)!),
                new RunFactRow(Text(UiStrings.FactMedium), RunFacts.Medium(SampleMedium(), culture)!),
                new RunFactRow(Text(UiStrings.FactDevice), UiStrings.Render(UiStrings.FactDeviceValue, culture, "VPL7C1E0A9B33D2", "E")),
            ],
            SampleVerdicts(),
            CanSave: true));

        // The sentence a save leaves under its button, with a sample path - the path is a value
        // and is the same in every language, the sentence around it is not.
        ResultSample.ShowSaveOutcome(UiStrings.Render(UiStrings.ReportSaved, culture, Text(UiStrings.SampleReportPath)));
    }

    /// <summary>One file of every kind of loss, on a check that could not go through all of them.</summary>
    private static MediumEvidence SampleMedium() => new(
        MediumCheck.Incomplete, [MediumCheckReason.TooManyFiles], 73728,
        [
            new MediumFile("report.docx", MediumFileState.OtherVersion, null, true, false),
            new MediumFile(@"photos\holiday.jpg", MediumFileState.Missing, null, true, false),
            new MediumFile("data.db", MediumFileState.Damaged, 65536, true, false),
            new MediumFile("report.tmp", MediumFileState.CameBack, null, true, false),
        ]);

    /// <summary>Every status a rule can have, the two that carry the longest reasons with one.</summary>
    private VerdictRow[] SampleVerdicts() =>
    [
        new VerdictRow(VerdictStatus.Failed, "unflushed-completion", RunScreenModel.StandingAlone(
            UiStrings.Render(VerdictReasons.CompletedWithoutFlush, culture, 3, 1052672, "data.bin, index.db, log.txt"))),
        new VerdictRow(VerdictStatus.Blocked, "data-integrity", Text(UiStrings.SampleVerdictReason)),
        new VerdictRow(VerdictStatus.Blocked, "handle-leak", string.Empty),
        new VerdictRow(VerdictStatus.Passed, "partial-file-left", string.Empty),
        new VerdictRow(VerdictStatus.Passed, "temp-litter", string.Empty),
        new VerdictRow(VerdictStatus.NotApplicable, "ignored-error", RunScreenModel.StandingAlone(
            UiStrings.Render(VerdictReasons.ApplicationWroteNothing, culture))),
        new VerdictRow(VerdictStatus.NotApplicable, "unverified-read", string.Empty),
    ];

    private void ShowLogAndCopyButton()
    {
        // Empty as a screen opens, then holding the product's own sentences - the ones a
        // run really says about what it could not tidy up - and the longest one there is.
        LogCaption.Text = Text(UiStrings.CaptionLog);
        foreach (string line in new[]
        {
            Text(UiStrings.CreateWorking),
            Text(AdapterMessageKeys.TargetEntryRemains),
            Text(AdapterMessageKeys.InitiatorServiceLeftRunning),
            Text(UiStrings.SampleLongest),
        })
        {
            LogFilledSample.Append(line);
        }

        CopyButtonCaption.Text = Text(UiStrings.CaptionCopyButton);
        foreach (CopyButton sample in new[] { CopyReadySample, CopyDisabledSample, CopyDoneSample, CopyRefusedSample })
        {
            sample.TextToCopy = () => Text(UiStrings.SampleScenarioPath);
        }

        CopyDoneSample.Confirmation = CopyConfirmation.Copied;
        CopyRefusedSample.Confirmation = CopyConfirmation.NotCopied;
    }

    private void ShowElevationOffer()
    {
        ElevationCaption.Text = Text(UiStrings.CaptionElevationOffer);
        ElevationDuringRunSample.CanRestart = false;
        ElevationDeclinedSample.AnswerText = RunScreenModel.ElevationAnswerText(
            new ElevatedRestartAnswer(ElevatedRestartOutcome.Declined, string.Empty), App.Language);
        ElevationFailedSample.AnswerText = RunScreenModel.ElevationAnswerText(
            new ElevatedRestartAnswer(ElevatedRestartOutcome.NotStarted, Text(UiStrings.SampleLongest)), App.Language);
    }

    private void ShowActivityAndTheLongestText()
    {
        ActivityCaption.Text = Text(UiStrings.CaptionActivityBadge);
        ActivityStartingSample.Activity = RunActivity.Starting;
        ActivityWorkingSample.Activity = RunActivity.Working;
        ActivityStoppingSample.Activity = RunActivity.Stopping;
        ActivityFinishingSample.Activity = RunActivity.Finishing;

        LongestCaption.Text = Text(UiStrings.CaptionLongest);
        LongestSample.Text = Text(UiStrings.SampleLongest);
    }

    private string Text(string key) => UiStrings.Render(key, culture);
}
