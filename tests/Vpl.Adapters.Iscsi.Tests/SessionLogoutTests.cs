using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// 🔴 OBS-129 and OBS-130: a refused logout ends with the device pulled out, and a list nobody could
/// read is never taken for a session that ended.
/// </summary>
/// <remarks>
/// The machine is played by <see cref="Machine"/>, which keeps the session for as long as the test
/// says somebody holds the device, and writes down every step in order. Its clock moves only when the
/// logout waits, so a busy build machine cannot run the patience out early.
/// </remarks>
public sealed class SessionLogoutTests
{
    private const string Session = "ffff928b6828f010-400001370000000e";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public void ASessionThatLeavesAtOnceIsLoggedOutOnceAndNothingElseHappens()
    {
        var machine = new Machine { RefusalsWhileHeld = 0 };

        Assert.Equal(new SessionLogoutResult(SessionEnd.Gone, TookTheDeviceOut: false), machine.LogOut(Patience));
        Assert.Equal(["logout"], machine.Steps);
    }

    [Fact]
    public void ASessionThatIsNotThereIsNotLoggedOut()
    {
        var machine = new Machine { Present = false };

        Assert.Equal(SessionEnd.Gone, machine.LogOut(Patience).End);
        Assert.Empty(machine.Steps);
    }

    /// <summary>A program that lets go within a second costs one more polite attempt and no pull.</summary>
    [Fact]
    public void AfterOneRefusalTheVolumeIsPutDownAgainAndTheDeviceIsNotPulled()
    {
        var machine = new Machine { RefusalsWhileHeld = 1 };

        Assert.Equal(new SessionLogoutResult(SessionEnd.Gone, TookTheDeviceOut: false), machine.LogOut(Patience));
        Assert.Equal(["logout", "pause", "volume", "logout"], machine.Steps);
    }

    /// <summary>🔴 OBS-129: the program never lets go, and the device still leaves.</summary>
    [Fact]
    public void AfterTwoRefusalsTheDeviceIsPulledOutAndLoggedOut()
    {
        var machine = new Machine { RefusalsWhileHeld = int.MaxValue };

        Assert.Equal(new SessionLogoutResult(SessionEnd.Gone, TookTheDeviceOut: true), machine.LogOut(Patience));
        Assert.Equal(["logout", "pause", "volume", "logout", "pull", "logout"], machine.Steps);
    }

    /// <summary>A pull that does not help ends with the truth, and is made once.</summary>
    [Fact]
    public void WhenEvenThePullDoesNotHelpTheSessionIsReportedAsStillThere()
    {
        var machine = new Machine { RefusalsWhileHeld = int.MaxValue, PullWorks = false };

        Assert.Equal(new SessionLogoutResult(SessionEnd.StillThere, TookTheDeviceOut: true), machine.LogOut(Patience));
        Assert.Single(machine.Steps, step => step == "pull");
        Assert.Equal("logout", machine.Steps[^1]);
    }

    /// <summary>🔴 OBS-130: the command that lists sessions failed, which says nothing about the session.</summary>
    [Fact]
    public void AListThatCannotBeReadIsNeverAnAnswer()
    {
        var machine = new Machine { ListAnswers = false };

        Assert.Equal(new SessionLogoutResult(SessionEnd.Unknown, TookTheDeviceOut: false), machine.LogOut(Patience));
        Assert.DoesNotContain("logout", machine.Steps);
    }

    /// <summary>The list failed once after the logout and then answered, so the answer counts.</summary>
    [Fact]
    public void AListThatFailsOnceIsAskedAgain()
    {
        var machine = new Machine { RefusalsWhileHeld = 0, ListFailuresAfterTheLogout = 1 };

        Assert.Equal(new SessionLogoutResult(SessionEnd.Gone, TookTheDeviceOut: false), machine.LogOut(Patience));
        Assert.Single(machine.Steps, step => step == "logout");
    }

    private sealed class Machine : TimeProvider
    {
        private bool loggedOutOnce;
        private long now;

        public bool Present { get; set; } = true;

        /// <summary>How many logouts are refused before whoever holds the device lets go.</summary>
        public int RefusalsWhileHeld { get; set; }

        public bool PullWorks { get; init; } = true;

        public bool ListAnswers { get; init; } = true;

        public int ListFailuresAfterTheLogout { get; set; }

        public List<string> Steps { get; } = [];

        public SessionLogoutResult LogOut(TimeSpan patience) =>
            new SessionLogout(Find, Refuse, () => Steps.Add("volume"), Pull, Pause, this).Run(patience);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => this.now;

        private SessionLookup Find()
        {
            if (!ListAnswers || (this.loggedOutOnce && ListFailuresAfterTheLogout-- > 0))
            {
                return SessionLookup.NotAnswered;
            }

            return new SessionLookup(Answered: true, Present ? Session : null);
        }

        private void Refuse(string session)
        {
            Assert.Equal(Session, session);
            Steps.Add("logout");
            this.loggedOutOnce = true;

            if (RefusalsWhileHeld-- <= 0)
            {
                Present = false;
            }
        }

        private void Pull()
        {
            Steps.Add("pull");

            if (PullWorks)
            {
                RefusalsWhileHeld = 0;
            }
        }

        private void Pause(TimeSpan asked)
        {
            Assert.Equal(SessionLogout.RetryPause, asked);
            Steps.Add("pause");
            this.now += asked.Ticks;
        }
    }
}
