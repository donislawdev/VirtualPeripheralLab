using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Vpl.Gui.Views;

/// <summary>A question about something that cannot be taken back, asked in the window's own look.</summary>
public partial class ConfirmationPanel : UserControl
{
    private readonly string _culture = App.Language;

    /// <summary>A panel that asks nothing yet, so it is hidden.</summary>
    public ConfirmationPanel() => InitializeComponent();

    /// <summary>The person said yes.</summary>
    public event EventHandler? Confirmed;

    /// <summary>The person decided against it.</summary>
    public event EventHandler? Kept;

    /// <summary>The words on the button that goes ahead.</summary>
    public string ConfirmKey
    {
        get;
        set
        {
            field = value;
            ConfirmButton.Content = UiStrings.Render(value, _culture);
        }
    } = string.Empty;

    /// <summary>The words on the button that leaves everything as it is.</summary>
    public string KeepKey
    {
        get;
        set
        {
            field = value;
            KeepButton.Content = UiStrings.Render(value, _culture);
        }
    } = string.Empty;

    /// <summary>The name a tool finds the question by.</summary>
    public string QuestionAutomationId
    {
        get => AutomationProperties.GetAutomationId(Question);
        set => AutomationProperties.SetAutomationId(Question, value);
    }

    /// <summary>The name a tool finds the yes by.</summary>
    public string ConfirmAutomationId
    {
        get => AutomationProperties.GetAutomationId(ConfirmButton);
        set => AutomationProperties.SetAutomationId(ConfirmButton, value);
    }

    /// <summary>The name a tool finds the no by.</summary>
    public string KeepAutomationId
    {
        get => AutomationProperties.GetAutomationId(KeepButton);
        set => AutomationProperties.SetAutomationId(KeepButton, value);
    }

    /// <summary>Asks, and gives the keyboard to the safe answer.</summary>
    /// <param name="question">The question, already in the person's language.</param>
    public void Ask(string question)
    {
        Show(question);

        // Once it is laid out, or there is nothing yet to bring into view.
        Dispatcher.Post(() =>
        {
            BringIntoView();
            KeepButton.Focus();
        }, DispatcherPriority.Background);
    }

    /// <summary>Shows the question and leaves the keyboard where it is.</summary>
    /// <param name="question">The question, already in the person's language.</param>
    public void Show(string question)
    {
        Question.Text = question;
        Visibility = Visibility.Visible;
    }

    /// <summary>Takes the question away.</summary>
    public void Withdraw() => Visibility = Visibility.Collapsed;

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        Withdraw();
        Confirmed?.Invoke(this, EventArgs.Empty);
    }

    private void OnKeep(object sender, RoutedEventArgs e)
    {
        Withdraw();
        Kept?.Invoke(this, EventArgs.Empty);
    }
}
