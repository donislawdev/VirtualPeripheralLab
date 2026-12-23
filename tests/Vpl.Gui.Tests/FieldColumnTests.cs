using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>Holds the one left edge the values of a card share, whatever the length of the names beside them.</summary>
/// <remarks>
/// 🔴 MEASURED ON A LAID OUT TREE, NOT READ FROM THE VIEW. A minimum width in place of a width reads as the same
/// intention and lays out differently for one name longer than the column, which is how a value came to stand
/// apart from the ones above it. A longer name comes with every translation.
/// </remarks>
public sealed class FieldColumnTests
{
    private const double CardWidth = 700;

    [Fact]
    public void ALongNameDoesNotPushItsValueAside() =>
        InterfaceThread.Run(() =>
        {
            var rows = new[]
            {
                new RunFactRow("Device", "first value"),
                new RunFactRow("A name longer than the column that names are given on any card", "second value"),
            };

            double[] edges = [.. LeftEdgesOf(rows)];

            Assert.Equal(2, edges.Length);
            Assert.True(edges[0] > 0, "The values stand under their names, so nothing here was laid out.");
            Assert.Equal(edges[0], edges[1], precision: 3);
        });

    /// <summary>Where each value starts, measured from the left edge of the card.</summary>
    /// <remarks>
    /// The rows come straight out of the template the cards use. A list of items builds none of its rows
    /// without a window, and nothing here ever gets one.
    /// </remarks>
    private static IEnumerable<double> LeftEdgesOf(RunFactRow[] rows)
    {
        // The address of a resource is understood only once the application class of WPF has been started, and
        // without this line that depended on which other test had run first.
        RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Application).TypeHandle);

        var theme = new ResourceDictionary { Source = new Uri("/vpl-gui;component/Theme/Appearance.xaml", UriKind.Relative) };
        var template = (DataTemplate)theme["FieldValueRowTemplate"];
        var card = new StackPanel { Width = CardWidth, Resources = theme };

        foreach (RunFactRow row in rows)
        {
            var line = (DockPanel)template.LoadContent();
            line.DataContext = row;
            card.Children.Add(line);
        }

        // The names and the values are bound, and a binding delivers through the queue of this thread.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        card.Measure(new Size(CardWidth, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));

        foreach (DockPanel line in card.Children)
        {
            var value = (TextBlock)line.Children[1];
            Assert.Equal(((RunFactRow)line.DataContext).Value, value.Text);
            yield return value.TranslatePoint(default, card).X;
        }
    }
}
