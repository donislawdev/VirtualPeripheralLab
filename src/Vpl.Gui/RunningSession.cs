using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Application.Sessions;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Sessions;

namespace Vpl.Gui;

/// <summary>One manual session as the window sees it: what it said last, and a way to ask for the next thing.</summary>
/// <remarks>
/// 🔴 THE SESSION HAS A THREAD OF ITS OWN AND THE WINDOW NEVER WAITS FOR IT. It leaves its state here four times
/// a second and the window picks it up when it is ready to draw. Handing every state over to the window's queue
/// would fill it with pictures of the past while the window was busy.
///
/// Every session has its own interruption, for the reason a run has one: a request to stop is never taken back.
/// </remarks>
/// <param name="device">The device to create.</param>
public sealed class RunningSession(DeviceProperties device) : IDisposable
{
    private readonly RunInterruption interruption = new();
    private readonly SessionInbox inbox = new();
    private volatile SessionState? state;
    private int asked;
    private Task stopping = Task.CompletedTask;

    /// <summary>The device this session is for.</summary>
    public DeviceProperties Device { get; } = device;

    /// <summary>What the session said last, or null while the device is being created.</summary>
    public SessionState? State => state;

    /// <summary>How far the session is.</summary>
    public RunPhase Phase => interruption.Phase;

    /// <summary>Whether the device was asked to go.</summary>
    public bool ReleaseAsked { get; private set; }

    /// <summary>Whether something asked for has not been done yet.</summary>
    public bool IsBusy => asked > (state?.RequestsDone ?? 0);

    /// <summary>Creates the device and works until it is released. When the task ends, nothing of the session runs any more.</summary>
    /// <param name="narrator">Who hears what happens. It is called on the session's thread.</param>
    /// <param name="executors">Makes the executor that creates the device.</param>
    /// <param name="instruments">The lock, the clock and the place for scenarios.</param>
    public async Task<ExitCode> RunAsync(INarrator narrator, Func<ExecutorHandle> executors, SessionInstruments instruments)
    {
        try
        {
            // Never called off from outside: the session has a device to release, and hears of a stop by itself.
            return await Task.Run(
                () => new ManualSession(narrator, interruption, executors, instruments).Run(Device, inbox, seen => state = seen),
                CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            await CloseAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Asks for one thing. False when the session is not taking any more.</summary>
    /// <param name="command">What to do.</param>
    public bool Ask(SessionCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (ReleaseAsked || !inbox.TryPost(command))
        {
            return false;
        }

        asked++;
        return true;
    }

    /// <summary>Asks for the device to go, in whatever phase the session is.</summary>
    /// <remarks>
    /// Away from the window's thread, because whoever is stopped first is told on the thread that asks.
    /// </remarks>
    /// <param name="source">Who wants it.</param>
    public void Release(InterruptionSource source)
    {
        if (!ReleaseAsked)
        {
            ReleaseAsked = true;
            stopping = Task.Run(() => interruption.Request(source), CancellationToken.None);
        }
    }

    /// <summary>Lets go of the session, once whoever asked for its end has finished asking on their own thread.</summary>
    private async Task CloseAsync()
    {
        try
        {
            await stopping.ConfigureAwait(false);
        }
        finally
        {
            Dispose();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        interruption.Dispose();
        inbox.Dispose();
    }
}
