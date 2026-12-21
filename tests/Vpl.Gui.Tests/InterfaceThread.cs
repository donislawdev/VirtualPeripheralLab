using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Vpl.Gui.Tests;

/// <summary>
/// Runs a test body on a thread of its own in a single-threaded apartment, which every WPF
/// element demands of the thread that builds it.
/// </summary>
/// <remarks>
/// 🔴 NOTHING HERE IS EVER SHOWN. A shown window takes keyboard focus from whatever the person
/// at this machine is doing, and these tests run on the owner's desktop. What is built here is
/// a tree of elements that never gets a window handle, so only questions a tree can answer are
/// asked of it.
///
/// A failure on that thread is thrown again on the test's own, with its stack, so an assertion
/// reads as an assertion. A body that does not end within the limit fails the test rather than
/// hanging the run.
/// </remarks>
internal static class InterfaceThread
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static void Run(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);

        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
#pragma warning disable CA1031 // everything: carried to the test thread, which throws it again
            catch (Exception caught)
#pragma warning restore CA1031
            {
                failure = ExceptionDispatchInfo.Capture(caught);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        })
        {
            IsBackground = true,
            Name = "WPF test thread",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(Patience))
        {
            throw new TimeoutException("The test body on the interface thread did not end within " + Patience + ".");
        }

        failure?.Throw();
    }
}
