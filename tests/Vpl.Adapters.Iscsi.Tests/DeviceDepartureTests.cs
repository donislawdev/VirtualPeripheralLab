using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>What a run may say about its device once the teardown is over.</summary>
public sealed class DeviceDepartureTests
{
    private static readonly string[] Residue = ["device.targetEntryRemains"];

    [Fact]
    public void ADeviceThatLeftInOrderIsReleasedAndNothingMoreIsSaid()
    {
        ReleaseOutcome answer = After(SessionEnd.Gone).Answer(diskIsStillThere: false, Residue);

        Assert.True(answer.Succeeded);
        Assert.Null(answer.SurpriseRemoval);
        Assert.Equal(Residue, answer.ResidueMessageKeys);
        Assert.Null(After(SessionEnd.Gone).WorthSaying);
    }

    [Fact]
    public void ADeviceThatWasPulledOutIsReleasedAndSaysSo()
    {
        DeviceDeparture departure = After(SessionEnd.Gone, pulled: true);
        ReleaseOutcome answer = departure.Answer(diskIsStillThere: false, Residue);

        Assert.True(answer.Succeeded);
        Assert.NotNull(answer.SurpriseRemoval);
        Assert.Equal(RunMessageKeys.SurpriseRemovalHolderUnknown, departure.WorthSaying);
    }

    /// <summary>🔴 OBS-107: the session and the disk each decide alone, and a pull changes neither.</summary>
    [Theory]
    [InlineData(SessionEnd.StillThere, false)]
    [InlineData(SessionEnd.StillThere, true)]
    [InlineData(SessionEnd.Gone, true)]
    [InlineData(SessionEnd.Unknown, true)]
    internal void ADeviceThatIsStillThereIsNeverReportedAsReleased(SessionEnd end, bool diskIsStillThere)
    {
        ReleaseOutcome answer = After(end, pulled: true).Answer(diskIsStillThere, Residue);

        Assert.False(answer.Succeeded);
        Assert.Equal(ExitCode.Runtime, answer.ExitCode);
        Assert.Equal(AdapterMessageKeys.DeviceStillAttached, answer.MessageKey);
        Assert.Equal([.. Residue, AdapterMessageKeys.DeviceStillAttached], answer.ResidueMessageKeys);
    }

    /// <summary>🔴 OBS-130: nobody could say whether the session ended, and that is what the run says.</summary>
    [Fact]
    public void ASessionNobodyCouldAskAboutIsNotARelease()
    {
        ReleaseOutcome answer = After(SessionEnd.Unknown).Answer(diskIsStillThere: false, Residue);

        Assert.False(answer.Succeeded);
        Assert.Equal(ExitCode.Runtime, answer.ExitCode);
        Assert.Equal(AdapterMessageKeys.ReleaseNotConfirmed, answer.MessageKey);
        Assert.Contains(AdapterMessageKeys.ReleaseNotConfirmed, answer.ResidueMessageKeys);
    }

    /// <summary>A creation that failed before the login has nothing to log out and nothing to add.</summary>
    [Fact]
    public void ADeviceThatNeverLoggedInLeavesNothingToSay()
    {
        DeviceDeparture departure = New();

        Assert.Null(departure.WorthSaying);
        Assert.True(departure.Answer(diskIsStillThere: false, []).Succeeded);
    }

    private static DeviceDeparture After(SessionEnd end, bool pulled = false)
    {
        DeviceDeparture departure = New();
        departure.Logout = new SessionLogoutResult(end, pulled);
        return departure;
    }

    private static DeviceDeparture New()
    {
        var device = new VplScsiTarget(
            new VirtualDisk(1024 * 1024, 512),
            new DeviceProperties { SizeBytes = 1024 * 1024, SectorSize = SectorSizeKind.Native512, Removable = true },
            "VPLTESTSERIAL01");

        return new DeviceDeparture(new PullableTarget(device), "iqn.2026-08.dev.vpl:vpltestserial01", "VPLTESTSERIAL01");
    }
}
