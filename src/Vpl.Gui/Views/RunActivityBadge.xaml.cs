using System.Windows;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>A mark and a word saying whether a run is under way, and in which part of it.</summary>
/// <remarks>
/// It decides nothing: <see cref="RunScreenModel.ActivityOf"/> says which state a run is in, and
/// this only shows it. A badge for no run at all collapses, so the row of buttons it sits in
/// looks as it always did between runs.
///
/// <see cref="Activity"/> is settable so that the gallery can show each state standing still.
/// </remarks>
public partial class RunActivityBadge : UserControl
{
    private readonly string _culture = App.Language;
    private RunActivity _activity;

    public RunActivityBadge()
    {
        InitializeComponent();
        Render();
    }

    /// <summary>The state the badge shows.</summary>
    public RunActivity Activity
    {
        get => _activity;
        set
        {
            _activity = value;
            Render();
        }
    }

    private void Render()
    {
        Visibility = _activity == RunActivity.None ? Visibility.Collapsed : Visibility.Visible;

        bool working = _activity == RunActivity.Working;
        WorkingMark.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
        ChangingMark.Visibility = working ? Visibility.Collapsed : Visibility.Visible;

        Label.Text = _activity switch
        {
            RunActivity.Starting => UiStrings.Render(UiStrings.ActivityStarting, _culture),
            RunActivity.Working => UiStrings.Render(UiStrings.ActivityWorking, _culture),
            RunActivity.Stopping => UiStrings.Render(UiStrings.ActivityStopping, _culture),
            RunActivity.Finishing => UiStrings.Render(UiStrings.ActivityFinishing, _culture),
            _ => string.Empty,
        };
    }
}
