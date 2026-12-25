using Vpl.Core.Devices;
using Vpl.Core.Sessions;
using Xunit;

namespace Vpl.Core.Tests.Sessions;

/// <summary>What a line typed into a manual session asks for.</summary>
public sealed class SessionCommandTests
{
    private static readonly DeviceProperties Device = new() { SizeBytes = 536870912, FileSystem = "exFAT" };

    [Fact]
    public void NoWordOfTheSessionIsTheNameOfAFault() =>
        Assert.All(SessionCommand.Words.Keys, word => Assert.False(FaultNames.TryResolve(word, out _), word));

    /// <summary>A word the enumeration has and nobody can type would be a button without its command.</summary>
    [Fact]
    public void EveryRequestCanBeTyped() =>
        Assert.Equal(
            Enum.GetValues<SessionRequest>().Except([SessionRequest.Nothing, SessionRequest.Refused, SessionRequest.SwitchOn]).Order(),
            SessionCommand.Words.Values.Order());

    [Theory]
    [InlineData("", SessionRequest.Nothing)]
    [InlineData(" \t ", SessionRequest.Nothing)]
    [InlineData("healthy", SessionRequest.MakeHealthy)]
    [InlineData("  release  ", SessionRequest.Release)]
    [InlineData("status\r", SessionRequest.Status)]
    [InlineData("Healthy", SessionRequest.Refused)]
    [InlineData("healthy now", SessionRequest.Refused)]
    [InlineData("rm -rf", SessionRequest.Refused)]
    [InlineData("abrupt-disconnect", SessionRequest.SwitchOn)]
    [InlineData("silent-corruption  \r", SessionRequest.SwitchOn)]
    [InlineData("write-error\u00A0oneIn=5", SessionRequest.SwitchOn)]
    public void ALineAsksForOneThing(string line, SessionRequest expected) =>
        Assert.Equal(expected, SessionCommand.Parse(line, Device).Request);

    [Fact]
    public void AFaultCarriesItsSettings()
    {
        SessionCommand command = SessionCommand.Parse("latency  delayMs=200\toneIn=3 seconds=5", Device);

        Assert.Equal(FaultKind.Latency, command.Fault?.Kind);
        Assert.Equal(200, command.Fault!.Parameters.DelayMs);
        Assert.Equal(3, command.Fault.Frequency.OneIn);
        Assert.Equal(5, command.Fault.Moment.SecondsLater);
    }

    [Theory]
    [InlineData("latency 200", SessionRefusalKeys.SettingWithoutValue)]
    [InlineData("latency =200", SessionRefusalKeys.SettingWithoutValue)]
    [InlineData("latency delayMs=", SessionRefusalKeys.SettingOutOfRange)]
    [InlineData("latency", SessionRefusalKeys.SettingMissing)]
    [InlineData("save", SessionRefusalKeys.SaveNeedsAPath)]
    [InlineData("save \"\"", SessionRefusalKeys.SaveNeedsAPath)]
    [InlineData("status all", SessionRefusalKeys.TakesNothing)]
    [InlineData("eject it", SessionRefusalKeys.UnknownWord)]
    public void ARefusedLineSaysWhatIsWrong(string line, string expected) =>
        Assert.Equal(expected, SessionCommand.Parse(line, Device).Refusal?.MessageKey);

    [Theory]
    [InlineData(@"save C:\my files\one.yaml", @"C:\my files\one.yaml")]
    [InlineData(@"save ""C:\my files\one.yaml""", @"C:\my files\one.yaml")]
    [InlineData("save \"", "\"")]
    public void APathIsTakenWholeWithOrWithoutQuotes(string line, string expected) =>
        Assert.Equal(expected, SessionCommand.Parse(line, Device).Path);
}
