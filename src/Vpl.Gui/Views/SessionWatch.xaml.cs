using System.Windows;
using System.Windows.Controls;
using Vpl.Application.Sessions;

namespace Vpl.Gui.Views;

/// <summary>What there is to watch during a manual session.</summary>
public partial class SessionWatch : UserControl
{
    private readonly string _culture = App.Language;
    private bool _isOver;

    /// <summary>A view with the traffic chosen.</summary>
    public SessionWatch()
    {
        InitializeComponent();
        Pane.Offer(
            Text(ManualStrings.PaneLabel),
            [
                new Choice(WatchPane.Traffic, Text(ManualStrings.PaneTraffic)),
                new Choice(WatchPane.Programs, Text(ManualStrings.PanePrograms)),
                new Choice(WatchPane.Journal, Text(ManualStrings.JournalSection)),
            ],
            WatchPane.Traffic,
            "watchPane");
    }

    private enum WatchPane
    {
        Traffic,
        Programs,
        Journal,
    }

    /// <summary>A device is being made: an empty journal and its traffic from the beginning.</summary>
    public void Begin()
    {
        _isOver = false;
        News.Text = string.Empty;
        Journal.Clear();
        Traffic.Follow(new TrafficHistory(TimeProvider.System));
        Pane.Choose(WatchPane.Traffic);
        Refresh();
    }

    /// <summary>The device is gone.</summary>
    public void End()
    {
        _isOver = true;
        News.Text = string.Empty;
        Refresh();
    }

    /// <summary>Adds a line to the journal.</summary>
    /// <param name="line">The line, in the person's language.</param>
    public void Say(string line) => Journal.Append(line);

    /// <summary>Shows what went through the device, and for whom.</summary>
    /// <param name="state">How the session is.</param>
    public void Show(SessionState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        News.Text = state.News is { } news ? ScreenNarrator.Render(news, _culture) : string.Empty;
        Traffic.Show(state);
        Programs.Show(state);
    }

    private void OnPaneChosen(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        WatchPane pane = !_isOver && Pane.Value is WatchPane chosen ? chosen : WatchPane.Journal;
        Pane.Visibility = _isOver ? Visibility.Collapsed : Visibility.Visible;
        Traffic.Visibility = ShownIn(WatchPane.Traffic);
        Programs.Visibility = ShownIn(WatchPane.Programs);
        Journal.Visibility = ShownIn(WatchPane.Journal);

        Visibility ShownIn(WatchPane its) => pane == its ? Visibility.Visible : Visibility.Collapsed;
    }

    private string Text(string key) => UiStrings.Render(key, _culture);
}
