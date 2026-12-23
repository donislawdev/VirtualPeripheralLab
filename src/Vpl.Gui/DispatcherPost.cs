using System.Windows.Threading;

namespace Vpl.Gui;

/// <summary>The one way a window lets work go on without waiting for it, and still hears that it failed.</summary>
/// <remarks>
/// 🔴 NEVER Dispatcher.InvokeAsync WITH ITS RESULT DROPPED. That one keeps an exception in the
/// operation it returns, so when nobody reads the operation the exception is gone: measured
/// 2026-12-21, the dispatcher's UnhandledException saw none of it, and saw the same exception from
/// BeginInvoke. A line of the run's log that could not be shown would have been missing without a
/// word. The order of the work is the same either way, measured with it.
///
/// What an exception does from here is what App.OnStartup decides for every failure nothing else
/// caught: the device is released, the person is told, and the application ends.
/// </remarks>
public static class DispatcherPost
{
    /// <summary>Queues the work and returns at once. A failure in it reaches the application's own handler.</summary>
    public static void Post(this Dispatcher dispatcher, Action work, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(work);

        _ = dispatcher.BeginInvoke(priority, work);
    }

    /// <summary>Lets work already started go on by itself. A failure in it reaches the application's own handler.</summary>
    /// <remarks>
    /// For work a window starts where it cannot wait: while it is being built, and while it answers a
    /// request to close. A task nobody holds would keep its failure to itself. Reading the ended task's
    /// answer on the interface thread throws what the work threw, a cancellation included.
    /// </remarks>
    public static void ReportFailureOf(this Dispatcher dispatcher, Task work)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(work);

        _ = work.ContinueWith(
            ended => dispatcher.Post(() => ended.GetAwaiter().GetResult()),
            CancellationToken.None,
            TaskContinuationOptions.NotOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
