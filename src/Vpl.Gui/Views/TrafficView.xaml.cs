using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Vpl.Application.Sessions;
using Vpl.Core.Devices;

namespace Vpl.Gui.Views;

/// <summary>Draws a <see cref="TrafficHistory"/> and lists what the faults did.</summary>
public partial class TrafficView : UserControl
{
    private readonly string _culture = App.Language;
    private TrafficHistory _history = new(TimeProvider.System);
    private FaultCounters? _counters;
    private int? _pointedAt;

    /// <summary>A view of a device nothing has touched.</summary>
    public TrafficView()
    {
        InitializeComponent();
        Note.Text = Text(ManualStrings.EffectsNote) + " " + Text(ManualStrings.TrafficNote);
        Draw();
    }

    /// <summary>Shows another device from its beginning.</summary>
    /// <param name="history">Its traffic so far.</param>
    public void Follow(TrafficHistory history)
    {
        _history = history;
        _counters = null;
        Draw();
    }

    /// <summary>Takes what the session said and draws it when a second is over.</summary>
    /// <param name="state">How the session is.</param>
    public void Show(SessionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        long before = _history.Total.Written + _history.Total.Read;

        if (_history.Take(state.BytesWritten, state.BytesRead))
        {
            Draw();
        }
        else if (before != state.BytesWritten + state.BytesRead)
        {
            ShowTotals();
        }

        if (_counters != state.Counters)
        {
            _counters = state.Counters;
            Effects.ItemsSource = EffectsOf(state.Counters);
        }
    }

    private RunFactRow[] EffectsOf(FaultCounters counters) =>
    [
        new(Text(ManualStrings.EffectRefused), SessionText.Of(counters.RefusedOperations)),
        new(Text(ManualStrings.EffectDelayed), SessionText.Of(counters.DelayedOperations)),
        new(Text(ManualStrings.EffectChanged), SizeText.Of(counters.AlteredBytes, _culture)),
        new(Text(ManualStrings.EffectHeldBack), SizeText.Of(counters.UnflushedBytes, _culture)),
    ];

    private void Draw()
    {
        ShowTotals();
        ShowScale();
        double width = Drawing.ActualWidth;
        double height = Drawing.ActualHeight;
        Lay(TopLine, 0, width, 0, 0);
        Lay(BaseLine, 0, width, height, height);
        WrittenLine.Points = PointsOf(second => second.Written);
        ReadLine.Points = PointsOf(second => second.Read);

        PointCollection PointsOf(Func<TrafficSecond, long> amount) =>
            new(_history.Seconds.Select((second, at) => new Point(
                XOf(at), height - (height * amount(second) / _history.Scale))));
    }

    private double XOf(int second) => Drawing.ActualWidth * second / (TrafficHistory.Length - 1);

    private static void Lay(Line line, double fromX, double toX, double fromY, double toY) =>
        (line.X1, line.X2, line.Y1, line.Y2) = (fromX, toX, fromY, toY);

    private void ShowTotals()
    {
        Written.Text = Amounts(ManualStrings.TrafficWritten, _history.Total.Written, _history.Last.Written);
        Read.Text = Amounts(ManualStrings.TrafficRead, _history.Total.Read, _history.Last.Read);
    }

    private void ShowScale()
    {
        if (_pointedAt is { } at)
        {
            TrafficSecond second = _history.Seconds[at];
            Scale.Text = UiStrings.Render(
                ManualStrings.TrafficAt,
                _culture,
                SessionText.Of(TrafficHistory.Length - at),
                SizeText.Of(second.Written, _culture),
                SizeText.Of(second.Read, _culture));
            return;
        }

        Scale.Text = UiStrings.Render(ManualStrings.TrafficScale, _culture, SizeText.Of(_history.Scale, _culture));
    }

    private void OnDrawingResized(object sender, SizeChangedEventArgs e) => Draw();

    private void OnPointerMoved(object sender, MouseEventArgs e)
    {
        double along = e.GetPosition(Drawing).X / Drawing.ActualWidth;
        int at = Math.Clamp((int)Math.Round(along * (TrafficHistory.Length - 1)), 0, TrafficHistory.Length - 1);
        _pointedAt = at;
        Lay(PointerLine, XOf(at), XOf(at), 0, Drawing.ActualHeight);
        PointerLine.Visibility = Visibility.Visible;
        ShowScale();
    }

    private void OnPointerLeft(object sender, MouseEventArgs e)
    {
        _pointedAt = null;
        PointerLine.Visibility = Visibility.Collapsed;
        ShowScale();
    }

    private string Amounts(string key, long total, long lastSecond) =>
        UiStrings.Render(key, _culture, SizeText.Of(total, _culture), SizeText.Of(lastSecond, _culture));

    private string Text(string key) => UiStrings.Render(key, _culture);
}
