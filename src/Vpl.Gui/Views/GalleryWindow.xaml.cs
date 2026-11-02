using System.Windows;
using Vpl.Adapters.Iscsi;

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
        string culture = App.Language;

        // The title names THIS screen. The screenshot tool prints it as proof of which
        // window it caught, and until 2026-09-05 all three answered the same thing.
        Title = UiStrings.WindowTitleFor(UiStrings.GalleryHeading, culture);
        Heading.Text = Text(UiStrings.GalleryHeading);
        Explanation.Text = Text(UiStrings.GalleryExplanation);

        ButtonsCaption.Text = Text(UiStrings.CaptionButtons);
        ButtonNormal.Content = Text(UiStrings.ActionPreview);
        ButtonDisabled.Content = Text(UiStrings.ActionClose);
        ButtonEmpty.Content = string.Empty;
        ButtonOverlong.Content = Text(UiStrings.ActionOverlong);

        TypeCaption.Text = Text(UiStrings.CaptionType);
        TypeDisplaySample.Text = Text(UiStrings.SampleDisplay);
        TypeTitleSample.Text = Text(UiStrings.SampleTitle);
        TypeBodySample.Text = Text(UiStrings.SampleBody);
        TypeCaptionSample.Text = Text(UiStrings.SampleCaption);
        TypeDisabledSample.Text = Text(UiStrings.SampleDisabled);

        VerdictsCaption.Text = Text(UiStrings.CaptionVerdicts);
        VerdictPassedMark.Text = "+";
        VerdictPassedLabel.Text = "passed";
        VerdictFailedMark.Text = "x";
        VerdictFailedLabel.Text = "failed";
        VerdictBlockedMark.Text = "!";
        VerdictBlockedLabel.Text = "blocked";
        VerdictNotApplicableMark.Text = "-";
        VerdictNotApplicableLabel.Text = "notApplicable";

        // THE STATES W6 ADDED, SHOWN WITH THE PRODUCT'S OWN SENTENCES rather than with
        // wording invented for display. Reusing the real keys is what stops this screen
        // from becoming a second copy: reword a message and the catalogue follows,
        // because there is only ever one place the words live.
        InputsCaption.Text = Text(UiStrings.CaptionInputs);
        InputNormal.Text = Text(UiStrings.SampleScenarioPath);
        InputDisabled.Text = Text(UiStrings.SampleScenarioPath);

        PathRowCaption.Text = Text(UiStrings.CaptionPathRow);
        PathRowNormal.ScenarioPath = Text(UiStrings.SampleScenarioPath);
        PathRowDisabled.ScenarioPath = Text(UiStrings.SampleScenarioPath);
        PathRowEmpty.ScenarioPath = string.Empty;
        PathRowOverlong.ScenarioPath = Text(UiStrings.SampleOverlongPath);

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

        LongestCaption.Text = Text(UiStrings.CaptionLongest);
        LongestSample.Text = Text(UiStrings.SampleLongest);

        string Text(string key) => UiStrings.Render(key, culture);
    }
}
