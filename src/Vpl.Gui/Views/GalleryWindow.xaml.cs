using System.Windows;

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

        Title = Text(UiStrings.WindowTitle);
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

        LongestCaption.Text = Text(UiStrings.CaptionLongest);
        LongestSample.Text = Text(UiStrings.SampleLongest);

        string Text(string key) => UiStrings.Render(key, culture);
    }
}
