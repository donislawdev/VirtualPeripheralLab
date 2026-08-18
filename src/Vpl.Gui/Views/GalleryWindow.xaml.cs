using System.Windows;

namespace Vpl.Gui.Views;

/// <summary>
/// The one screen showing every control in every state.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on
/// screen is a translation key and a view cannot hold one. The verdict labels spell
/// out the four values of verdictStatus - and they carry a written label precisely so
/// that the colour is never the only thing saying which is which.
/// </remarks>
public partial class GalleryWindow : Window
{
    public GalleryWindow()
    {
        InitializeComponent();

        Title = UiStrings.Render(UiStrings.WindowTitle);
        Heading.Text = UiStrings.Render(UiStrings.GalleryHeading);
        Explanation.Text = UiStrings.Render(UiStrings.GalleryExplanation);
        PreviewAction.Content = UiStrings.Render(UiStrings.ActionPreview);
        CloseAction.Content = UiStrings.Render(UiStrings.ActionClose);
        DisabledAction.Content = UiStrings.Render(UiStrings.ActionClose);

        VerdictPassedLabel.Text = "passed";
        VerdictFailedLabel.Text = "failed";
        VerdictBlockedLabel.Text = "blocked";
        VerdictNotApplicableLabel.Text = "notApplicable";
    }
}
