using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Vpl.Gui.Views;

/// <summary>What a copy button says about its last press.</summary>
public enum CopyConfirmation
{
    /// <summary>Nothing to confirm: the button offers to copy.</summary>
    None,

    /// <summary>The text is on the clipboard.</summary>
    Copied,

    /// <summary>The clipboard refused - another program held it.</summary>
    NotCopied,
}

/// <summary>A button that copies text and says for a moment whether it did.</summary>
/// <remarks>
/// 🔴 A PRESS THAT DID NOTHING VISIBLE READS AS A PRESS THAT FAILED. The owner's first real use
/// (2026-12-01) asked for the caption to change after copying, because nothing on the screen
/// moves when text lands on the clipboard. So the caption says so, and goes back after
/// <see cref="ConfirmationHold"/>. Another press while it shows starts the hold again.
///
/// ⚠️ IT ALSO SAYS WHEN IT COULD NOT. Another program can hold the clipboard, and the clipboard
/// then throws (COMException, an ExternalException). That is not this screen's fault and not
/// worth a dialog - but a button saying "Copied" over a clipboard that still holds something
/// else would send a person off to paste the wrong text (inviolable rule 1).
///
/// The screen hands over the text as a function rather than a value, so the text is read at the
/// moment of the press and the button never holds a copy that goes stale.
///
/// <see cref="Confirmation"/> is settable so that the gallery can show each state standing still.
/// </remarks>
public partial class CopyButton : UserControl
{
    /// <summary>How long the caption says what the last press did.</summary>
    /// <remarks>
    /// A choice, not a measurement: long enough to be read after the eye comes back from the
    /// pointer, short enough that the button offers to copy again before anybody wants it to.
    /// </remarks>
    public static readonly TimeSpan ConfirmationHold = TimeSpan.FromSeconds(2);

    private readonly string _culture = App.Language;
    private readonly DispatcherTimer _hold;
    private CopyConfirmation _confirmation;

    public CopyButton()
    {
        InitializeComponent();

        CopyCaption.Text = UiStrings.Render(UiStrings.ActionCopyLog, _culture);
        CopiedCaption.Text = UiStrings.Render(UiStrings.ActionCopied, _culture);
        NotCopiedCaption.Text = UiStrings.Render(UiStrings.ActionNotCopied, _culture);

        _hold = new DispatcherTimer(ConfirmationHold, DispatcherPriority.Background, (_, _) => Confirmation = CopyConfirmation.None, Dispatcher);
        _hold.Stop();

        Render();
    }

    /// <summary>The text a press copies, read at the moment of the press.</summary>
    public Func<string>? TextToCopy { get; set; }

    /// <summary>What the caption says about the last press.</summary>
    public CopyConfirmation Confirmation
    {
        get => _confirmation;
        set
        {
            _confirmation = value;
            Render();
        }
    }

    /// <summary>The automation handle of the button. Stable across languages and captions.</summary>
    public string AutomationId
    {
        get => AutomationProperties.GetAutomationId(Action);
        set => AutomationProperties.SetAutomationId(Action, value);
    }

    private void Render()
    {
        CopyCaption.Visibility = Shown(CopyConfirmation.None);
        CopiedCaption.Visibility = Shown(CopyConfirmation.Copied);
        NotCopiedCaption.Visibility = Shown(CopyConfirmation.NotCopied);

        // The name a screen reader announces follows the caption a person sees.
        AutomationProperties.SetName(Action, _confirmation switch
        {
            CopyConfirmation.Copied => CopiedCaption.Text,
            CopyConfirmation.NotCopied => NotCopiedCaption.Text,
            _ => CopyCaption.Text,
        });

        // Hidden rather than collapsed: a hidden caption keeps its width - see the view.
        Visibility Shown(CopyConfirmation state) => _confirmation == state ? Visibility.Visible : Visibility.Hidden;
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        string text = TextToCopy?.Invoke() ?? string.Empty;

        Confirmation = TryCopy(text) ? CopyConfirmation.Copied : CopyConfirmation.NotCopied;

        _hold.Stop();
        _hold.Start();
    }

    private static bool TryCopy(string text)
    {
        // Nothing to copy is not copied. The screens disable the button before it can happen,
        // and the clipboard is not asked to take an empty text it may refuse with an exception
        // of another kind.
        if (text.Length == 0)
        {
            return false;
        }

        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard - see the remarks. COMException, which is what
            // the clipboard throws then, is one of these.
            return false;
        }
    }
}
