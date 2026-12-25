using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Vpl.Gui.Views;

/// <summary>One answer a person can choose.</summary>
/// <param name="Value">What it stands for in the program.</param>
/// <param name="Text">What it is called on the screen.</param>
/// <param name="Note">What choosing it means, or empty when its name says it.</param>
public sealed record Choice(object Value, string Text, string Note = "")
{
    /// <summary>The name, because this is what the list shows and what a screen reader says.</summary>
    public override string ToString() => Text;
}

/// <summary>A question whose answers stand side by side.</summary>
public partial class ChoiceRow : UserControl
{
    private object? _value;

    /// <summary>An empty row, until <see cref="Offer"/> gives it a question.</summary>
    public ChoiceRow() => InitializeComponent();

    /// <summary>Another answer was chosen, by the person or by the screen.</summary>
    public event EventHandler? Chosen;

    /// <summary>The chosen answer, or null before there is a question.</summary>
    public object? Value => _value;

    /// <summary>
    /// Whether the question stands beside the answers. Without it they begin at the left edge, for a place
    /// whose heading already asks it, and a screen reader still hears it.
    /// </summary>
    public bool ShowsCaption
    {
        get;
        set
        {
            field = value;
            Row.SetResourceReference(StyleProperty, value ? "FormRow" : "FormRowUnlabelled");
        }
    } = true;

    /// <summary>Asks a question.</summary>
    /// <param name="caption">The question, in a word or two.</param>
    /// <param name="choices">The answers, in the order they are shown.</param>
    /// <param name="chosen">The answer chosen to begin with.</param>
    /// <param name="automationId">The name a tool finds the list by.</param>
    public void Offer(string caption, IReadOnlyList<Choice> choices, object chosen, string automationId)
    {
        Row.Header = caption;
        AutomationProperties.SetName(Choices, caption);
        AutomationProperties.SetAutomationId(Choices, automationId);
        Choices.ItemsSource = choices;
        Choose(chosen);
    }

    /// <summary>Chooses an answer, as a click on it would. One that is not offered changes nothing.</summary>
    /// <param name="value">What the answer stands for.</param>
    public void Choose(object? value) =>
        Choices.SelectedItem = Choices.Items.OfType<Choice>().FirstOrDefault(choice => Equals(choice.Value, value));

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Choices.SelectedItem is not Choice chosen)
        {
            // A click with Ctrl takes the choice away, and a question here always has an answer.
            Choose(_value);
            return;
        }

        if (Equals(chosen.Value, _value))
        {
            return;
        }

        _value = chosen.Value;
        Note.Text = chosen.Note;
        Note.Visibility = chosen.Note.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Chosen?.Invoke(this, EventArgs.Empty);
    }
}
