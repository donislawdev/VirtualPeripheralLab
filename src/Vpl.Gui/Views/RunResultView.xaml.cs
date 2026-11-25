using System.Windows;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>The card that says what a finished run proved.</summary>
/// <remarks>
/// It shows a <see cref="RunResultModel"/> and works nothing out. Which headline, which tone
/// and which facts are decided by <see cref="RunScreenModel"/>, which runs without a window,
/// so the decisions are testable and this file stays a picture.
///
/// Saving the report belongs to the screen, which holds the report. This control only says
/// somebody asked.
/// </remarks>
public partial class RunResultView : UserControl
{
    private readonly string _culture = App.Language;

    public RunResultView()
    {
        InitializeComponent();
        VerdictsCaption.Text = UiStrings.Render(UiStrings.RunVerdictsCaption, _culture);
        SaveReport.Content = UiStrings.Render(UiStrings.ActionSaveReport, _culture);
        SaveReport.Click += (_, e) => SaveRequested?.Invoke(this, e);
    }

    /// <summary>Raised when the person asks for the run's report to be written to a file.</summary>
    public event RoutedEventHandler? SaveRequested;

    /// <summary>Puts a result on the card.</summary>
    public void Show(RunResultModel result)
    {
        ArgumentNullException.ThrowIfNull(result);

        VerdictLook.SetStatus(HeadlineMark, result.Tone);
        VerdictLook.SetStatus(Headline, result.Tone);
        Headline.Text = result.Headline;
        Explanation.Text = result.Explanation;
        Facts.ItemsSource = result.Facts;
        Verdicts.ItemsSource = result.Verdicts;

        bool anyVerdict = result.Verdicts.Count > 0;
        VerdictsCaption.Visibility = anyVerdict ? Visibility.Visible : Visibility.Collapsed;

        SaveReport.Visibility = result.CanSave ? Visibility.Visible : Visibility.Collapsed;
        SaveReport.IsEnabled = result.CanSave;
        ShowSaveOutcome(null);
    }

    /// <summary>Whether the save button can be pressed - not while a save is under way.</summary>
    public bool SaveAvailable
    {
        get => SaveReport.IsEnabled;
        set => SaveReport.IsEnabled = value;
    }

    /// <summary>Says where the report went or why it did not, under the button. Null takes the sentence down.</summary>
    public void ShowSaveOutcome(string? sentence)
    {
        SaveOutcome.Text = sentence ?? string.Empty;
        SaveOutcome.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
