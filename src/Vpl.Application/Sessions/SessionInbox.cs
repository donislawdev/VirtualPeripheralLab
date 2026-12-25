using System.Collections.Concurrent;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>Where a manual session takes its requests from, one after another.</summary>
public interface ISessionInbox
{
    /// <summary>Whether no request is left and none can come any more.</summary>
    bool IsOver { get; }

    /// <summary>The next request, or null when none came in time, none can come, or the session is to stop.</summary>
    /// <param name="patience">How long to wait for one.</param>
    /// <param name="stop">Ends the wait at once.</param>
    SessionCommand? Next(TimeSpan patience, CancellationToken stop);
}

/// <summary>Requests from whoever types or clicks, for the one thread that carries them out.</summary>
/// <remarks>
/// It holds a limited number. A program that writes commands faster than a device can follow is made to wait, and
/// its lines do not pile up in the memory of a process with administrator rights.
/// </remarks>
public sealed class SessionInbox : ISessionInbox, IDisposable
{
    /// <summary>How many requests wait at most.</summary>
    public const int Room = 64;

    private readonly BlockingCollection<SessionCommand> waiting = new(Room);

    /// <inheritdoc/>
    public bool IsOver => waiting.IsCompleted;

    /// <summary>Hands a request over, waiting for room when there is none.</summary>
    /// <param name="command">The request.</param>
    /// <returns>False when the session takes no more requests.</returns>
    public bool Post(SessionCommand command) => Add(command, Timeout.Infinite);

    /// <summary>Hands a request over, or gives up at once when there is no room. For a thread that must not wait.</summary>
    /// <param name="command">The request.</param>
    public bool TryPost(SessionCommand command) => Add(command, 0);

    /// <summary>Says that no request will come any more. Does nothing once the session is over.</summary>
    public void Close()
    {
        try
        {
            waiting.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
            // Whoever typed the last line may find out later than the session that it was the last one.
        }
    }

    /// <inheritdoc/>
    public SessionCommand? Next(TimeSpan patience, CancellationToken stop)
    {
        try
        {
            return waiting.TryTake(out SessionCommand? next, (int)patience.TotalMilliseconds, stop) ? next : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => waiting.Dispose();

    private bool Add(SessionCommand command, int patience)
    {
        ArgumentNullException.ThrowIfNull(command);

        try
        {
            return waiting.TryAdd(command, patience);
        }
        catch (InvalidOperationException)
        {
            // Closed, or disposed of, between the asking and the adding.
            return false;
        }
    }
}
