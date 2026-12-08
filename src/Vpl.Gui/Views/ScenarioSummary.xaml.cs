using System.Windows;
using System.Windows.Controls;
using Vpl.Core.Verdicts;

namespace Vpl.Gui.Views;

/// <summary>What a scenario says about itself, under the row it was read from.</summary>
/// <remarks>
/// It shows a <see cref="ScenarioSummaryModel"/> and works nothing out: which warning, and how the
/// description is cut and cleaned, is decided by the model, which runs without a window.
/// </remarks>
public partial class ScenarioSummary : UserControl
{
    public ScenarioSummary()
    {
        InitializeComponent();

        // The warning's tone never changes, so it is set once rather than with every summary.
        VerdictLook.SetStatus(WarningMark, VerdictStatus.Blocked);
        VerdictLook.SetStatus(WarningText, VerdictStatus.Blocked);
    }

    /// <summary>Puts a summary under the row, or takes it down when there is none.</summary>
    public void Show(ScenarioSummaryModel? summary)
    {
        if (summary is null)
        {
            Facts.ItemsSource = null;
            WarningText.Text = string.Empty;
            WarningLine.Visibility = Visibility.Collapsed;
            Visibility = Visibility.Collapsed;
            return;
        }

        Facts.ItemsSource = summary.Facts;
        WarningText.Text = summary.Warning ?? string.Empty;
        WarningLine.Visibility = summary.Warning is null ? Visibility.Collapsed : Visibility.Visible;
        Visibility = Visibility.Visible;
    }
}
