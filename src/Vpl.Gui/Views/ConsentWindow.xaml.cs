using System.Windows;
using Vpl.Core.Runs;

namespace Vpl.Gui.Views;

/// <summary>
/// The consent prompt of the run screen, as a window: the command, part by part, and the question.
/// </summary>
/// <remarks>
/// It shows and asks, and decides nothing - the decision is LaunchConsent in the core and the
/// order "show, settle, only then start" is the use case's (architecture 4f, 1d). What the
/// window shows is worked out by <see cref="ConsentScreenModel"/>, which runs without a desktop.
///
/// Closing it any way but Start is a no: Escape, the close button and "Do not start" all leave
/// DialogResult anything but true.
/// </remarks>
public partial class ConsentWindow : Window
{
    /// <summary>Dark chrome - see GalleryWindow for why it is asked for here.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TitleBar.Darken(this);
    }

    public ConsentWindow(LaunchProfile profile, string culture)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(culture);

        InitializeComponent();

        Title = UiStrings.WindowTitleFor(UiStrings.ConsentHeading, culture);
        Heading.Text = UiStrings.Render(UiStrings.ConsentHeading, culture);
        Explanation.Text = UiStrings.Render(UiStrings.ConsentExplanation, culture);
        HostileWarning.Text = UiStrings.Render(UiStrings.ConsentLooksHostile, culture);
        StartButton.Content = UiStrings.Render(UiStrings.ActionStartProgram, culture);
        DeclineButton.Content = UiStrings.Render(UiStrings.ActionDoNotStart, culture);

        ConsentScreenContent content = ConsentScreenModel.Of(profile, culture);
        Parts.ItemsSource = content.Parts;
        Notes.ItemsSource = content.Notes;
        HostileWarning.Visibility = content.LooksHostile ? Visibility.Visible : Visibility.Collapsed;

        StartButton.Click += (_, _) => DialogResult = true;

        // The safe answer holds the keyboard - the view file says why - and the window still opens
        // at its top, with the command in sight: a plain Focus would scroll to the button (OBS-112).
        Loaded += (_, _) => FocusInPlace.Give(DeclineButton);
    }
}
