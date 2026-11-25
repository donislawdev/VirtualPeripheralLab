using System.Windows;
using System.Windows.Controls;
using Vpl.Adapters.Storage.Reports;
using Vpl.Core.Verdicts;

namespace Vpl.Gui.Views;

/// <summary>One verdict: mark, status, rule and reason.</summary>
/// <remarks>
/// Dependency properties rather than plain ones, because the run screen builds these from a
/// list through a data template, and a binding can only set a dependency property.
///
/// 🔴 THE STATUS WORD COMES FROM THE REPORT WRITER, not from a table here. It is the word the
/// machine report prints for the same verdict, and two places spelling "notApplicable" are
/// two places that can disagree. The enum's own name is never shown: it is capitalised
/// differently, and a rename of the enum would change what a person reads.
/// </remarks>
public partial class VerdictLine : UserControl
{
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(
            nameof(Status), typeof(VerdictStatus), typeof(VerdictLine),
            new PropertyMetadata(VerdictStatus.NotApplicable, (line, _) => ((VerdictLine)line).Render()));

    public static readonly DependencyProperty RuleNameProperty =
        DependencyProperty.Register(
            nameof(RuleName), typeof(string), typeof(VerdictLine),
            new PropertyMetadata(string.Empty, (line, _) => ((VerdictLine)line).Render()));

    public static readonly DependencyProperty ReasonProperty =
        DependencyProperty.Register(
            nameof(Reason), typeof(string), typeof(VerdictLine),
            new PropertyMetadata(string.Empty, (line, _) => ((VerdictLine)line).Render()));

    public VerdictLine()
    {
        InitializeComponent();
        Render();
    }

    public VerdictStatus Status
    {
        get => (VerdictStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>The rule's name from the catalogue, shown as written there.</summary>
    public string RuleName
    {
        get => (string)GetValue(RuleNameProperty);
        set => SetValue(RuleNameProperty, value);
    }

    /// <summary>Why the rule came out this way, already in the screen's language. Empty hides it.</summary>
    public string Reason
    {
        get => (string)GetValue(ReasonProperty);
        set => SetValue(ReasonProperty, value);
    }

    private void Render()
    {
        VerdictLook.SetStatus(Mark, Status);
        VerdictLook.SetStatus(Word, Status);
        Word.Text = RunReportWriter.StatusName(Status);
        RuleText.Text = RuleName;
        ReasonText.Text = Reason;
        ReasonText.Visibility = string.IsNullOrEmpty(Reason) ? Visibility.Collapsed : Visibility.Visible;
    }
}
