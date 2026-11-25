using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Vpl.Gui.Views;

/// <summary>A log in a well that scrolls, with a button that copies everything in it.</summary>
/// <remarks>
/// 🔴 IT FOLLOWS THE NEWEST LINE ONLY WHILE THE READER IS AT THE BOTTOM. A log that jumps to the
/// end on every line takes the page away from somebody who scrolled up to read what went wrong
/// a moment ago. So a new line scrolls the well only when it was already showing the end.
///
/// ⚠️ A CEILING ON LINES, for the log of an application that talks without stopping. Every line
/// is an element in the visual tree, and the tree is built on the interface thread, so an
/// application printing a million lines would freeze the screen that is supposed to stay
/// usable during a run. Over the ceiling the oldest lines go, and the first line says how many
/// went - the log never pretends to be whole when it is not (inviolable rule 1).
///
/// Copying can fail when another program holds the clipboard. That is not this screen's fault
/// and not worth a dialog, so the button simply does nothing that time.
/// </remarks>
public partial class NarrationLog : UserControl
{
    private readonly string _culture = App.Language;
    private readonly ObservableCollection<string> _lines = [];
    private string _emptyKey = UiStrings.RunLogEmpty;
    private int _dropped;

    public NarrationLog()
    {
        InitializeComponent();
        Lines.ItemsSource = _lines;
        CopyAction.Content = UiStrings.Render(UiStrings.ActionCopyLog, _culture);
        CopyAction.Click += (_, _) => CopyAll();
        Render();
    }

    /// <summary>The key of the sentence shown while the log is empty.</summary>
    public string EmptyKey
    {
        get => _emptyKey;
        set
        {
            _emptyKey = value;
            Render();
        }
    }

    /// <summary>How many lines the log keeps before the oldest go. Zero keeps every line.</summary>
    public int LineCeiling { get; set; }

    /// <summary>The automation handle of the copy button. Stable across languages.</summary>
    public string CopyAutomationId
    {
        get => System.Windows.Automation.AutomationProperties.GetAutomationId(CopyAction);
        set => System.Windows.Automation.AutomationProperties.SetAutomationId(CopyAction, value);
    }

    /// <summary>Adds a line at the end. Interface thread only.</summary>
    public void Append(string line)
    {
        bool atTheEnd = Scroller.VerticalOffset >= Scroller.ScrollableHeight;

        _lines.Add(line);

        // Once anything has gone, the first entry is the note saying how much, and the
        // ceiling counts only the lines kept after it.
        int noteLines = _dropped > 0 ? 1 : 0;

        if (LineCeiling > 0 && _lines.Count - noteLines > LineCeiling)
        {
            _lines.RemoveAt(noteLines);
            _dropped++;
            string note = UiStrings.Render(UiStrings.RunLogLinesDropped, _culture, _dropped);

            if (noteLines == 1)
            {
                _lines[0] = note;
            }
            else
            {
                _lines.Insert(0, note);
            }
        }

        Render();

        if (atTheEnd)
        {
            // After the new line has been laid out, or the end would be the old end.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, Scroller.ScrollToEnd);
        }
    }

    /// <summary>Empties the log, as a new run starts.</summary>
    public void Clear()
    {
        _lines.Clear();
        _dropped = 0;
        Render();
    }

    private void Render()
    {
        bool empty = _lines.Count == 0;
        EmptyNote.Text = UiStrings.Render(_emptyKey, _culture);
        EmptyNote.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        CopyAction.IsEnabled = !empty;
    }

    private void CopyAll()
    {
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _lines));
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard - see the remarks. COMException, which is
            // what the clipboard throws then, is one of these.
        }
    }
}
