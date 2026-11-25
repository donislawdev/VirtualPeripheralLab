using System.Windows;

namespace Vpl.Gui.Views;

/// <summary>
/// The screen half of <c>vpl run</c>: a scenario, an optional application, a run, a verdict.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on screen is
/// a translation key.
///
/// ⚠️ NOT WIRED YET, and stated rather than hidden. This is the look, built as the real view
/// so the picture and the build are the same thing (inviolable rule 24). Run stays disabled
/// until the run is connected to the application layer in the next step of this slice.
/// </remarks>
public partial class RunScenarioWindow : Window
{
    private readonly string _culture = App.Language;

    /// <summary>Dark chrome - see GalleryWindow for why it is asked for here.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public RunScenarioWindow(string scenarioPath)
    {
        InitializeComponent();

        Title = UiStrings.WindowTitleFor(UiStrings.RunHeading, _culture);
        Heading.Text = Text(UiStrings.RunHeading);
        Explanation.Text = Text(UiStrings.RunExplanation);

        ScenarioSection.Header = Text(UiStrings.RunScenarioSection);
        ApplicationSection.Header = Text(UiStrings.RunApplicationSection);
        ApplicationHint.Text = Text(UiStrings.ApplicationHint);
        ResultSection.Header = Text(UiStrings.RunResultSection);
        LogSection.Header = Text(UiStrings.RunLogSection);
        OutputSection.Header = Text(UiStrings.ApplicationOutputSection);

        RunButton.Content = Text(UiStrings.ActionRun);
        StopButton.Content = Text(UiStrings.ActionStop);

        ScenarioRow.FilePath = scenarioPath;
        ScenarioStatus.Text = Text(UiStrings.NothingLoadedYet);
        RunStatus.Text = Text(UiStrings.RunIdle);
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
