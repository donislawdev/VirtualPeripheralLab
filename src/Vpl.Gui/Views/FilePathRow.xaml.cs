using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Vpl.Gui.Views;

/// <summary>
/// The caption, path field and buttons every screen asks for a file with.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on screen
/// is a translation key. The defaults are the scenario row both device screens use, so
/// those screens say nothing and get what they always had; the run screen's second row,
/// for the application under test, names its own caption, filter and handles.
///
/// IT READS NOTHING. Loading belongs to the screen, which hands the path to its model, so
/// this control only says that somebody asked. Going inert is the ordinary IsEnabled of the
/// control itself: WPF carries it down to the field and the buttons, which is what the
/// create screen needs while a device is being built.
///
/// THE PICKER FILLS THE FIELD AND THEN ACTS AS THE ACTION BUTTON WOULD. Somebody who chose
/// a file in a dialog has said what they want; making them press Load afterwards is a step
/// with no decision in it. A row with no action button only reports the choice.
///
/// ⚠️ NO STARTING FOLDER IS DERIVED FROM THE FIELD, on purpose. The path may be on a network
/// share (threat model 5a), and asking whether its folder exists would be file system work
/// on the interface thread - the freeze R11 moved off it. The dialog remembers the last
/// folder by itself.
/// </remarks>
public partial class FilePathRow : UserControl
{
    private readonly string _culture = App.Language;
    private string _captionKey = UiStrings.ScenarioFileLabel;
    private string _actionKey = UiStrings.ActionLoad;
    private string _browseFilterKey = UiStrings.ScenarioFileFilter;
    private bool _picksAFolder;

    public FilePathRow()
    {
        InitializeComponent();
        BrowseAction.Content = UiStrings.Render(UiStrings.ActionBrowse, _culture);
        FieldAutomationId = "scenarioPath";
        BrowseAutomationId = "browseScenario";
        ActionAutomationId = "loadScenario";
        PathInput.TextChanged += (_, e) => PathEdited?.Invoke(this, e);
        Render();
    }

    /// <summary>Raised when the person asks for the file in the field to be acted on.</summary>
    public event RoutedEventHandler? LoadRequested;

    /// <summary>Raised when the person picked a file in the dialog.</summary>
    public event RoutedEventHandler? PathChosen;

    /// <summary>Raised whenever the path in the field changes, typed, picked or set.</summary>
    /// <remarks>
    /// For a screen that keeps what it read from the path: once the field names another file,
    /// what it read no longer belongs to what the screen shows.
    /// </remarks>
    public event RoutedEventHandler? PathEdited;

    /// <summary>The path as it stands in the field.</summary>
    public string FilePath
    {
        get => PathInput.Text;
        set => PathInput.Text = value;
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

    /// <summary>The key of the action button's caption, or empty for a row without one.</summary>
    public string ActionKey
    {
        get => _actionKey;
        set
        {
            _actionKey = value;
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

    /// <summary>The automation handle of the action button.</summary>
    public string ActionAutomationId
    {
        get => AutomationProperties.GetAutomationId(LoadAction);
        set => AutomationProperties.SetAutomationId(LoadAction, value);
    }

    private void Render()
    {
        Caption.Text = UiStrings.Render(_captionKey, _culture);

        bool hasAction = !string.IsNullOrEmpty(_actionKey);
        LoadAction.Content = hasAction ? UiStrings.Render(_actionKey, _culture) : string.Empty;
        LoadAction.Visibility = hasAction ? Visibility.Visible : Visibility.Collapsed;

        BrowseAction.Visibility = _picksAFolder || !string.IsNullOrEmpty(_browseFilterKey) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLoadClick(object sender, RoutedEventArgs e) => LoadRequested?.Invoke(this, e);

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        if (_picksAFolder)
        {
            var folderPicker = new OpenFolderDialog { Multiselect = false };

            if (folderPicker.ShowDialog(Window.GetWindow(this)) == true)
            {
                PathInput.Text = folderPicker.FolderName;
                PathChosen?.Invoke(this, e);
            }

            return;
        }

        var picker = new OpenFileDialog
        {
            Filter = UiStrings.Render(_browseFilterKey, _culture),
            CheckFileExists = true,
            Multiselect = false,
        };

        if (picker.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        PathInput.Text = picker.FileName;
        PathChosen?.Invoke(this, e);

        if (!string.IsNullOrEmpty(_actionKey))
        {
            LoadRequested?.Invoke(this, e);
        }
    }
}
