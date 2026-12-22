using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>OBS-131: what an interrupted run left behind is taken away before the next device.</summary>
public sealed class AbandonedDeviceTests
{
    private readonly List<string> _sessions = [];
    private readonly List<string> _loggedOut = [];

    /// <summary>The ordinary run: one question to the initiator, one look at the disks, nothing touched.</summary>
    [Fact]
    public void ACleanMachineIsAskedOnceAndLeftAlone()
    {
        int asked = 0;
        var clean = new AbandonedDevice(
            () =>
            {
                asked++;
                return [];
            },
            _loggedOut.Add,
            () => false);

        Assert.Equal(AbandonedDeviceResult.NothingSeen, clean.Remove());
        Assert.Equal(1, asked);
        Assert.Empty(_loggedOut);
    }

    [Fact]
    public void EverySessionOfOursIsLoggedOutAndItsDiskGoesWithIt()
    {
        _sessions.AddRange(["one", "two"]);

        Assert.Equal(AbandonedDeviceResult.Removed, OnAMachineThatObeys().Remove());
        Assert.Empty(_sessions);
        Assert.Equal(["one", "two"], _loggedOut);
    }

    /// <summary>🔴 Measured on 2026-12-22: no session in the list, and the disk still there for a moment.</summary>
    [Fact]
    public void ADiskThatLeavesByItselfIsNotReportedAsLeftBehind()
    {
        Queue<bool> disk = new([true, false]);

        Assert.Equal(AbandonedDeviceResult.Removed, new AbandonedDevice(() => [], _loggedOut.Add, disk.Dequeue).Remove());
        Assert.Empty(_loggedOut);
    }

    /// <summary>The other half of the same moment: by the second look the session is in the list.</summary>
    [Fact]
    public void ASessionThatShowsUpOnTheSecondLookIsLoggedOutThen()
    {
        Queue<IReadOnlyList<string>?> answers = new([null, ["one"], []]);
        Queue<bool> disk = new([true, false]);

        Assert.Equal(AbandonedDeviceResult.Removed, new AbandonedDevice(answers.Dequeue, _loggedOut.Add, disk.Dequeue).Remove());
        Assert.Equal(["one"], _loggedOut);
    }

    /// <summary>One that will not go is said, and the run goes on: nothing here waits or asks a third time.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void OneThatStaysIsReported(bool diskStays, int timesAsked)
    {
        Assert.Equal(
            AbandonedDeviceResult.StillThere,
            new AbandonedDevice(() => ["one"], _loggedOut.Add, () => diskStays).Remove());
        Assert.Equal(timesAsked, _loggedOut.Count);
    }

    /// <summary>A disk that stays is left behind even when the list says there is no session.</summary>
    [Fact]
    public void ADiskThatStaysIsReportedWithoutASession() =>
        Assert.Equal(AbandonedDeviceResult.StillThere, new AbandonedDevice(() => [], _loggedOut.Add, () => true).Remove());

    /// <summary>A list nobody could read is no finding at first, and no proof afterwards.</summary>
    [Fact]
    public void AListThatDoesNotAnswerIsNeitherAFindingNorAProof()
    {
        Assert.Equal(AbandonedDeviceResult.NothingSeen, new AbandonedDevice(() => null, _loggedOut.Add, () => false).Remove());

        Queue<IReadOnlyList<string>?> answers = new([["one"], null]);
        Assert.Equal(AbandonedDeviceResult.StillThere, new AbandonedDevice(answers.Dequeue, _loggedOut.Add, () => false).Remove());
    }

    private AbandonedDevice OnAMachineThatObeys() =>
        new(
            () => [.. _sessions],
            session =>
            {
                _loggedOut.Add(session);
                _sessions.Remove(session);
            },
            () => _sessions.Count > 0);
}
