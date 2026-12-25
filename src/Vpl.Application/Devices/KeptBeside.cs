namespace Vpl.Application.Devices;

/// <summary>Something a use case opens beside its device: opened once at most, and closed on every way out.</summary>
/// <remarks>
/// 🔴 CLOSED BEFORE IT WAS OPENED MEANS NEVER OPENED. The last resort runs on another thread and may close this
/// while the use case's own thread is about to open what it keeps, and what is opened after the process was told to
/// end would be left behind on the machine. The gate makes the two orders the only ones there are.
/// </remarks>
/// <typeparam name="T">What is kept. Closing it twice has to be allowed.</typeparam>
internal sealed class KeptBeside<T> : IDisposable
    where T : class, IDisposable
{
    private readonly Lock gate = new();
    private T? kept;
    private bool closed;

    /// <summary>What was opened, or null when nothing was.</summary>
    public T? Value
    {
        get
        {
            lock (gate)
            {
                return kept;
            }
        }
    }

    /// <summary>Opens it, unless this was closed first. A second call keeps what the first one opened.</summary>
    /// <param name="open">Opens it.</param>
    /// <returns>What is kept, or null when this was closed before anything was opened.</returns>
    public T? Open(Func<T> open)
    {
        lock (gate)
        {
            if (!closed)
            {
                kept ??= open();
            }

            return kept;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        T? opened;

        lock (gate)
        {
            closed = true;
            opened = kept;
        }

        opened?.Dispose();
    }
}
