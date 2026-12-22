using System.Runtime.InteropServices;
using Xunit;

namespace Vpl.Adapters.Launch.Tests;

/// <summary>
/// A handle on loan stays open until it is given back, whoever closes it in the meantime.
/// </summary>
/// <remarks>
/// What the start of an application rests on: Windows reads the numbers of the handles after they
/// were written down, and the number of a closed handle may already belong to something else.
/// </remarks>
public sealed class LentHandleTests
{
    [Fact]
    public void AHandleClosedDuringTheLoanClosesWhenItIsGivenBack()
    {
        var handle = new WatchedHandle();
        var lent = new LentHandle(handle);

        handle.Dispose();
        Assert.Equal(WatchedHandle.Number, lent.Value);
        Assert.Equal(0, handle.TimesClosed);

        lent.Dispose();
        Assert.Equal(1, handle.TimesClosed);
    }

    [Fact]
    public void GivingAHandleBackLeavesItOpenForItsOwner()
    {
        using var handle = new WatchedHandle();

        var lent = new LentHandle(handle);
        lent.Dispose();
        lent.Dispose();

        Assert.Equal(0, handle.TimesClosed);
        Assert.False(handle.IsClosed);
    }

    [Fact]
    public void AHandleAlreadyClosedIsNotLent()
    {
        var handle = new WatchedHandle();
        handle.Dispose();

        Assert.Throws<ObjectDisposedException>(() => new LentHandle(handle));
    }

    /// <summary>A handle to nothing that counts how many times it was closed.</summary>
    private sealed class WatchedHandle : SafeHandle
    {
        public static readonly IntPtr Number = 1234;

        public WatchedHandle()
            : base(IntPtr.Zero, ownsHandle: true) => SetHandle(Number);

        public int TimesClosed { get; private set; }

        public override bool IsInvalid => false;

        protected override bool ReleaseHandle()
        {
            TimesClosed++;
            return true;
        }
    }
}
