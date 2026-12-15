using Vpl.Adapters.Iscsi;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// Asking for the iSCSI initiator service: started only when it is not running, and owned
/// by the run only when the run started it.
/// </summary>
/// <remarks>
/// 🔴 THE FIRST TEST IS THE ONE THAT MATTERS TO THE PERSON. A run that finds the service
/// running and still reports it as started for this run tells them something false about
/// their own machine (OBS-125). The answers below are sc.exe's own words, which are
/// English on a Polish Windows 11 too (measured 2026-09-03).
/// </remarks>
public sealed class InitiatorServiceTests
{
    private const string Running = "SERVICE_NAME: MSiSCSI\r\n        TYPE               : 20  WIN32_SHARE_PROCESS\r\n        STATE              : 4  RUNNING\r\n";
    private const string Stopped = "SERVICE_NAME: MSiSCSI\r\n        TYPE               : 20  WIN32_SHARE_PROCESS\r\n        STATE              : 1  STOPPED\r\n";
    private const string Pending = "SERVICE_NAME: MSiSCSI\r\n        TYPE               : 20  WIN32_SHARE_PROCESS\r\n        STATE              : 2  START_PENDING\r\n";

    /// <summary>Plays back a list of query answers and counts what was asked of the machine.</summary>
    private sealed class Machine((int, string)[] answers)
    {
        private int _next;

        public int Queries { get; private set; }

        public int Starts { get; private set; }

        public int Pauses { get; private set; }

        public (int, string) Query()
        {
            Queries++;
            (int, string) answer = answers[Math.Min(_next, answers.Length - 1)];
            _next++;
            return answer;
        }

        public void Start() => Starts++;

        public void Pause(TimeSpan step) => Pauses++;

        public InitiatorServiceStart Ask(TimeSpan timeout) =>
            InitiatorService.Start(Query, Start, timeout, Pause);
    }

    [Fact]
    public void AServiceRunningBeforeTheRunIsNeitherStartedNorClaimed()
    {
        var machine = new Machine([(0, Running)]);

        Assert.Equal(InitiatorServiceStart.AlreadyRunning, machine.Ask(TimeSpan.FromSeconds(20)));
        Assert.Equal(0, machine.Starts);
        Assert.Equal(1, machine.Queries);
    }

    [Fact]
    public void AStoppedServiceIsStartedOnceAndClaimedWhenItRuns()
    {
        var machine = new Machine([(0, Stopped), (0, Pending), (0, Running)]);

        Assert.Equal(InitiatorServiceStart.StartedByThisRun, machine.Ask(TimeSpan.FromSeconds(20)));
        Assert.Equal(1, machine.Starts);
        Assert.Equal(3, machine.Queries);
        Assert.Equal(1, machine.Pauses);
    }

    [Fact]
    public void AQueryThatFailsIsNotTakenAsRunning()
    {
        // sc.exe answers 1060 when the service does not exist - the state an unelevated
        // run sees too. It is asked to start rather than assumed to be there.
        var machine = new Machine([(1060, "[SC] EnumQueryServicesStatus:OpenService FAILED 1060"), (0, Running)]);

        Assert.Equal(InitiatorServiceStart.StartedByThisRun, machine.Ask(TimeSpan.FromSeconds(20)));
        Assert.Equal(1, machine.Starts);
    }

    [Fact]
    public void AServiceThatDoesNotComeUpInTimeIsReportedNotRunning()
    {
        var machine = new Machine([(0, Stopped)]);

        Assert.Equal(InitiatorServiceStart.NotRunning, machine.Ask(TimeSpan.Zero));
        Assert.Equal(1, machine.Starts);
    }

    [Theory]
    [InlineData(0, Running, true)]
    [InlineData(0, Stopped, false)]
    [InlineData(0, Pending, false)]
    [InlineData(1, Running, false)]
    [InlineData(0, "", false)]
    public void OnlyAnAnswerThatSaysRunningWithExitCodeZeroIsRunning(int exitCode, string output, bool running)
    {
        Assert.Equal(running, InitiatorService.IsRunning((exitCode, output)));
    }
}
