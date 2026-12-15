using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vpl.Gui.Views;

/// <summary>
/// The caption, path field and picker button every screen asks for a file with.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on screen
/// is a translation key. The defaults are the scenario row all three scenario screens use, so
/// those screens say nothing and get what they always had. The run screen's other rows, for
/// the application under test and its folder, name their own caption, filter and handles.
///
/// IT READS NOTHING. Reading belongs to the screen, which hands the path to its model, so
/// this control only says that the path is settled. Going inert is the ordinary IsEnabled of
/// the control itself: WPF carries it down to the field and the button, which is what the
/// create screen needs while a device is being built.
///
/// 🔴 A PATH IS SETTLED WHEN THE PERSON IS DONE WITH IT, and there is no button to say so. It
/// is settled when a file is picked in the dialog, when Enter is pressed in the field, when
/// the field has been quiet for <see cref="QuietBeforeSettling"/> after an edit, and when the
/// keyboard leaves the field with an edit not yet settled. A path the screen itself put in
/// the field is settled already - the screen reads it on its own - so it raises nothing.
///
/// Enter and the picker settle the path EVEN WHEN IT DID NOT CHANGE. That is how a person
/// reads a file again after editing it in another program, which the Load button used to be
/// for. The quiet period and leaving the field settle only a path that changed, so a field
/// somebody merely clicked through reads nothing.
///
/// ⚠️ NO STARTING FOLDER IS DERIVED FROM THE FIELD, on purpose. The path may be on a network
/// share (threat model 5a), and asking whether its folder exists would be file system work
/// on the interface thread - the freeze R11 moved off it. A file picker opens in the scenario
/// library next to the program, then where the last picked file was - PickerStartFolder.
/// </remarks>
public partial class FilePathRow : UserControl
{
    /// <summary>How long the field stays unchanged after an edit before the path counts as settled.</summary>
    /// <remarks>
    /// A choice, not a measurement: longer than the pause between keystrokes of somebody typing
    /// a path, short enough that a pasted path reads as soon as the hand leaves the keyboard. A
    /// read it starts too early costs one read of a path that is not a file, and the next pause
    /// reads the finished one.
    /// </remarks>
    public static readonly TimeSpan QuietBeforeSettling = TimeSpan.FromMilliseconds(500);

    private readonly string _culture = App.Language;
    private readonly DispatcherTimer _quiet;
    private readonly PathSettling _settling = new();
    private string _captionKey = UiStrings.ScenarioFileLabel;
    private string _browseFilterKey = UiStrings.ScenarioFileFilter;
    private bool _picksAFolder;
    private bool _opensInTheLibrary = true;
    private string? _chosenFolder;

    public FilePathRow()
    {
        InitializeComponent();
        BrowseAction.Content = UiStrings.Render(UiStrings.ActionBrowse, _culture);
        FieldAutomationId = "scenarioPath";
        BrowseAutomationId = "browseScenario";

        _quiet = new DispatcherTimer(QuietBeforeSettling, DispatcherPriority.Input, (_, _) => Settle(evenIfUnchanged: false), Dispatcher);
        _quiet.Stop();

        PathInput.TextChanged += OnTextChanged;
        PathInput.PreviewKeyDown += OnFieldKeyDown;
        PathInput.LostKeyboardFocus += (_, _) => Settle(evenIfUnchanged: false);
        Render();
    }

    /// <summary>Raised when the person is done with the path - see the remarks for when that is.</summary>
    public event RoutedEventHandler? PathSettled;

    /// <summary>Raised when the person picked a file or a folder in the dialog.</summary>
    public event RoutedEventHandler? PathChosen;

    /// <summary>Raised whenever the path in the field changes, typed, picked or set.</summary>
    /// <remarks>
    /// For a screen that keeps what it read from the path: once the field names another file,
    /// what it read no longer belongs to what the screen shows.
    /// </remarks>
    public event RoutedEventHandler? PathEdited;

    /// <summary>The path as it stands in the field.</summary>
    /// <remarks>Setting it settles it: the screen that sets a path reads it itself.</remarks>
    public string FilePath
    {
        get => PathInput.Text;
        set
        {
            _settling.SetByTheScreen(value);
            _quiet.Stop();
            PathInput.Text = value;
        }
    }

    /// <summary>The key of the caption above the field.</summary>
    public string CaptionKey
    {
        get => _captionKey;
        set
        {
            _captionKey = value;
            Render();
        }
    }

    /// <summary>The key of the picker's file type list, or empty for a row without a picker.</summary>
    public string BrowseFilterKey
    {
        get => _browseFilterKey;
        set
        {
            _browseFilterKey = value;
            Render();
        }
    }

    /// <summary>Whether the picker chooses a folder rather than a file - the run screen's folder for the device (ADR-64).</summary>
    /// <remarks>A parameter of this row rather than a second row, so every path on every screen keeps one look.</remarks>
    public bool PicksAFolder
    {
        get => _picksAFolder;
        set
        {
            _picksAFolder = value;
            Render();
        }
    }

    /// <summary>Whether the file picker first opens in the scenario library - true for the scenario rows.</summary>
    /// <remarks>A row for another kind of file sets it false and leaves its first folder to Windows.</remarks>
    public bool OpensInTheLibrary
    {
        get => _opensInTheLibrary;
        set => _opensInTheLibrary = value;
    }

    /// <summary>The automation handle of the field. Stable across languages.</summary>
    public string FieldAutomationId
    {
        get => AutomationProperties.GetAutomationId(PathInput);
        set => AutomationProperties.SetAutomationId(PathInput, value);
    }

    /// <summary>The automation handle of the picker button.</summary>
    public string BrowseAutomationId
    {
        get => AutomationProperties.GetAutomationId(BrowseAction);
        set => AutomationProperties.SetAutomationId(BrowseAction, value);
    }

    private void Render()
    {
        Caption.Text = UiStrings.Render(_captionKey, _culture);
        BrowseAction.Visibility = _picksAFolder || !string.IsNullOrEmpty(_browseFilterKey) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        // Restarted on every change, so the quiet period counts from the last keystroke.
        _quiet.Stop();

        if (_settling.WaitsAfterEdit(PathInput.Text))
        {
            _quiet.Start();
        }

        PathEdited?.Invoke(this, e);
    }

    private void OnFieldKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Settle(evenIfUnchanged: true);
        }
    }

    /// <summary>Says the path is settled, once, unless nothing changed and nobody asked again - PathSettling.</summary>
    private void Settle(bool evenIfUnchanged)
    {
        _quiet.Stop();

        if (_settling.Settle(PathInput.Text, evenIfUnchanged))
        {
            PathSettled?.Invoke(this, new RoutedEventArgs());
        }
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        if (_picksAFolder)
        {
            var folderPicker = new OpenFolderDialog { Multiselect = false };

            if (folderPicker.ShowDialog(Window.GetWindow(this)) == true)
            {
                PathInput.Text = folderPicker.FolderName;
                PathChosen?.Invoke(this, e);
                Settle(evenIfUnchanged: true);
            }

            return;
        }

        var picker = new OpenFileDialog
        {
            Filter = UiStrings.Render(_browseFilterKey, _culture),
            CheckFileExists = true,
            Multiselect = false,
        };

        string? library = _opensInTheLibrary ? PickerStartFolder.Library : null;
        if (PickerStartFolder.Choose(_chosenFolder, library, Directory.Exists) is { } start)
        {
            picker.InitialDirectory = start;
        }

        if (picker.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        _chosenFolder = Path.GetDirectoryName(picker.FileName);
        PathInput.Text = picker.FileName;
        PathChosen?.Invoke(this, e);
        Settle(evenIfUnchanged: true);
    }
}
