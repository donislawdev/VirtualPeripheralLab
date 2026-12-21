using System.Windows.Threading;

namespace Vpl.Gui;

/// <summary>The one way a window hands work to the interface thread without waiting for it.</summary>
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
internal static class DispatcherPost
{
    /// <summary>Queues the work and returns at once. A failure in it reaches the application's own handler.</summary>
    public static void Post(this Dispatcher dispatcher, Action work, DispatcherPriority priority = DispatcherPriority.Normal)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(work);

        _ = dispatcher.BeginInvoke(priority, work);
    }
}
