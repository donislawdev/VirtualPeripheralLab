using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// One session per device - the whole rule of ADR-28.
/// </summary>
/// <remarks>
/// 🔴 EVERY ASSERTION HERE IS ABOUT WHO GETS IN, never about a flag being set. The
/// mutation that matters for this guard is one that lets a second comer through, and
/// a test asserting on internal state would stay green through it.
///
/// What these tests deliberately do NOT claim: that this is authentication. It is not
/// (D30). They pin the one property admission actually has.
/// </remarks>
public sealed class DeviceAdmissionTests
{
    private const ulong Ours = 0x1111_2222_3333_4444;
    private const ulong Stranger = 0x5555_6666_7777_8888;

    [Fact]
    public void TheFirstComerIsAdmitted()
    {
        var admission = new DeviceAdmission();

        Assert.True(admission.Admit(Ours));
    }

    [Fact]
    public void ASecondComerIsRefusedWhileTheFirstHoldsTheDevice()
    {
        var admission = new DeviceAdmission();
        admission.Admit(Ours);

        Assert.False(admission.Admit(Stranger));
    }

    [Fact]
    public void TheSameSessionAskingAgainIsAReconnectRatherThanASecondComer()
    {
        // A transport hiccup must not lock the tool out of its own device. Refusing
        // this would surface as a device fault that the run would then report as the
        // application's problem.
        var admission = new DeviceAdmission();
        admission.Admit(Ours);

        Assert.True(admission.Admit(Ours));
    }

    [Fact]
    public void OnceTheAdmittedSessionLeavesTheDeviceIsFreeAgain()
    {
        var admission = new DeviceAdmission();
        admission.Admit(Ours);
        admission.Release(Ours);

        Assert.True(admission.Admit(Stranger));
    }

    [Fact]
    public void ARefusedComerCannotFreeTheDeviceByDisconnecting()
    {
        // 🔴 THE ONE THAT MATTERS. If release ignored whose session ended, a refused
        // comer could hand itself the device: ask, get turned away, announce its own
        // termination, ask again. The slot must only be freed by whoever holds it.
        var admission = new DeviceAdmission();
        admission.Admit(Ours);

        admission.Release(Stranger);

        Assert.False(admission.Admit(Stranger));
    }

    [Fact]
    public void TheDeviceStaysHeldByUsAfterAStrangerIsTurnedAway()
    {
        var admission = new DeviceAdmission();
        admission.Admit(Ours);
        admission.Admit(Stranger);

        // The refusal must not have disturbed the holder - our own reconnect still works.
        Assert.True(admission.Admit(Ours));
    }

    [Fact]
    public void AnUntouchedDeviceIsNotOccupied()
    {
        var admission = new DeviceAdmission();

        Assert.False(admission.IsOccupied);
    }

    [Fact]
    public void EveryTurnedAwayComerIsCounted()
    {
        // The count is evidence rather than a statistic. A run has to be able to say
        // that somebody tried, and "was anyone refused" is not answerable afterwards
        // from anything else.
        var admission = new DeviceAdmission();
        admission.Admit(Ours);

        admission.Admit(Stranger);
        admission.Admit(Stranger + 1);

        Assert.Equal(2, admission.Refused);
    }

    [Fact]
    public void AReconnectByTheHolderIsNotCountedAsARefusal()
    {
        var admission = new DeviceAdmission();
        admission.Admit(Ours);

        admission.Admit(Ours);

        Assert.Equal(0, admission.Refused);
    }
}
