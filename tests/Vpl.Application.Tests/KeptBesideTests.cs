using Vpl.Application.Devices;
using Vpl.Application.Tests.Fakes;
using Xunit;

namespace Vpl.Application.Tests;

/// <summary>What stands beside a device is opened once at most and never left behind.</summary>
public sealed class KeptBesideTests
{
    private readonly EventLog log = new();

    [Fact]
    public void ItIsOpenedOnceAndClosedWithItsKeeper()
    {
        using (var kept = new KeptBeside<Noted>())
        {
            Assert.Null(kept.Value);
            Noted? first = kept.Open(Open);

            Assert.Same(first, kept.Open(Open));
            Assert.Same(first, kept.Value);
        }

        log.RequireInOrder("open", "close");
    }

    /// <summary>The last resort got there first. What was opened now would stay on the machine after the program.</summary>
    [Fact]
    public void ItIsNeverOpenedOnceItsKeeperWasClosed()
    {
        var kept = new KeptBeside<Noted>();
        kept.Dispose();

        Assert.Null(kept.Open(Open));
        Assert.False(log.Saw("open"));
    }

    /// <summary>Two threads, many times over: whichever comes first, nothing that was opened stays open.</summary>
    [Fact]
    public async Task ACloseThatMeetsAnOpenLeavesNothingBehind()
    {
        for (int time = 0; time < 200; time++)
        {
            using var kept = new KeptBeside<Noted>();
            Noted? opened = null;
            using var together = new Barrier(2);

            await Task.WhenAll(
                Task.Run(
                    () =>
                    {
                        together.SignalAndWait(TestContext.Current.CancellationToken);
                        opened = kept.Open(Open);
                    },
                    TestContext.Current.CancellationToken),
                Task.Run(
                    () =>
                    {
                        together.SignalAndWait(TestContext.Current.CancellationToken);
                        kept.Dispose();
                    },
                    TestContext.Current.CancellationToken));

            Assert.True(opened is null || opened.IsClosed);
        }
    }

    private Noted Open()
    {
        log.Add("open");
        return new Noted(log);
    }

    private sealed class Noted(EventLog log) : IDisposable
    {
        public bool IsClosed { get; private set; }

        public void Dispose()
        {
            IsClosed = true;
            log.Add("close");
        }
    }
}
