using Vpl.Application.Sessions;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>The queue between whoever asks and the one thread that carries requests out.</summary>
public sealed class SessionInboxTests
{
    private static readonly SessionCommand Status = new(SessionRequest.Status);

    private static readonly SessionCommand Release = new(SessionRequest.Release);

    [Fact]
    public void RequestsComeOutInTheirOrderAndTheEndComesAfterThem()
    {
        using var inbox = new SessionInbox();
        Assert.True(inbox.Post(Status));
        Assert.True(inbox.TryPost(Release));
        inbox.Close();

        Assert.False(inbox.IsOver);
        Assert.Same(Status, inbox.Next(TimeSpan.Zero, CancellationToken.None));
        Assert.Same(Release, inbox.Next(TimeSpan.Zero, CancellationToken.None));
        Assert.True(inbox.IsOver);
        Assert.Null(inbox.Next(TimeSpan.FromMinutes(1), CancellationToken.None));
    }

    [Fact]
    public void NothingIsTakenOnceItIsClosedOrGone()
    {
        var inbox = new SessionInbox();
        inbox.Close();
        Assert.False(inbox.Post(Status));

        inbox.Dispose();
        inbox.Close();
        Assert.False(inbox.TryPost(Status));
    }

    /// <summary>A thread that shows a window never waits, and one that reads a pipe waits instead of piling lines up.</summary>
    [Fact]
    public async Task AFullQueueRefusesOneAndHoldsUpTheOther()
    {
        using var inbox = new SessionInbox();

        for (int each = 0; each < SessionInbox.Room; each++)
        {
            Assert.True(inbox.TryPost(Status));
        }

        Assert.False(inbox.TryPost(Release));

        Task<bool> held = Task.Run(() => inbox.Post(Release), TestContext.Current.CancellationToken);
        Assert.False(held.IsCompleted);
        _ = inbox.Next(TimeSpan.Zero, CancellationToken.None);
        Assert.True(await held);
    }

    [Fact]
    public void ARequestToStopEndsTheWait()
    {
        using var inbox = new SessionInbox();
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        Assert.Null(inbox.Next(TimeSpan.FromMinutes(1), stop.Token));
    }
}
