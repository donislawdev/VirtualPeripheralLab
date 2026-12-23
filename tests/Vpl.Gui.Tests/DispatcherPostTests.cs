using System.Windows.Threading;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Work a window starts and does not wait for. Its failure has to reach the application's last
/// handler, because that is what releases the device and tells the person.
/// </summary>
public sealed class DispatcherPostTests
{
    /// <summary>The three ways work can end badly: at once, after a wait, and by being cancelled.</summary>
    public static TheoryData<string> Endings => ["at once", "after a wait", "cancelled"];

    [Theory]
    [MemberData(nameof(Endings))]
    public void AFailureOfWorkNobodyWaitsForReachesTheLastHandler(string how) => InterfaceThread.Run(() =>
    {
        Exception thrown = how == "cancelled" ? new OperationCanceledException() : new InvalidOperationException("planted");

        Exception? heard = HeardBy(dispatcher => dispatcher.ReportFailureOf(Failing(thrown, waits: how != "at once")));

        Assert.Same(thrown, heard);
    });

    [Fact]
    public void WorkThatEndsWellIsNotReported() => InterfaceThread.Run(() =>
        Assert.Null(HeardBy(dispatcher => dispatcher.ReportFailureOf(Task.CompletedTask))));

    private static async Task Failing(Exception thrown, bool waits)
    {
        if (waits)
        {
            await Task.Delay(20, CancellationToken.None).ConfigureAwait(false);
        }

        throw thrown;
    }

    /// <summary>What the dispatcher's own handler was given before a quiet moment passed.</summary>
    private static Exception? HeardBy(Action<Dispatcher> start)
    {
        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        var frame = new DispatcherFrame();
        Exception? heard = null;

        dispatcher.UnhandledException += (_, failure) =>
        {
            heard = failure.Exception;
            failure.Handled = true;
            frame.Continue = false;
        };

        var quiet = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(2) };
        quiet.Tick += (_, _) => frame.Continue = false;
        quiet.Start();

        start(dispatcher);
        Dispatcher.PushFrame(frame);
        quiet.Stop();
        return heard;
    }
}
