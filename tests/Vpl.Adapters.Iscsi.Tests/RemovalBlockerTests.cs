using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>Which program held our device, read from events in the shape Windows gave them on 2026-12-22.</summary>
public sealed class RemovalBlockerTests
{
    private const string OurDisk = "SCSI\\Disk&Ven_VPL&Prod_VirtualDevice\\1&1c121344&0&000000";

    private const string SomebodyElsesDisk = "USB\\VID_0951&PID_1666\\E0D55EA573F0";

    /// <summary>🔴 The command line of somebody's program can hold a password, and never comes out.</summary>
    [Fact]
    public void TheProgramIsNamedByItsFileNameAlone()
    {
        string? named = RemovalBlocker.NamedIn(
            [Event(1, OurDisk, "\\Device\\HarddiskVolume4\\Users\\somebody\\tool.exe", "tool.exe --password hunter2")]);

        Assert.Equal("tool.exe", named);
    }

    /// <summary>The order of the answer is not promised, and an event about another device is not about us.</summary>
    [Fact]
    public void TheNewestEventAboutOurDeviceIsTheOneThatCounts()
    {
        string? named = RemovalBlocker.NamedIn(
        [
            Event(7, OurDisk, "\\Device\\HarddiskVolume4\\older.exe"),
            Event(9, SomebodyElsesDisk, "\\Device\\HarddiskVolume4\\backup.exe"),
            Event(8, OurDisk, "\\Device\\HarddiskVolume4\\Windows\\System32\\Taskmgr.exe"),
        ]);

        Assert.Equal("Taskmgr.exe", named);
    }

    [Fact]
    public void NoNameIsAnOrdinaryAnswer()
    {
        Assert.Null(RemovalBlocker.NamedIn([]));
        Assert.Null(RemovalBlocker.NamedIn([(1u, [])]));
        Assert.Null(RemovalBlocker.NamedIn([(1u, ["40188", "52", "\\Device\\x.exe"])]));
        Assert.Null(RemovalBlocker.NamedIn([Event(1, SomebodyElsesDisk, "\\Device\\HarddiskVolume4\\backup.exe")]));
        Assert.Null(RemovalBlocker.NamedIn([Event(1, OurDisk, string.Empty)]));
        Assert.Null(RemovalBlocker.NamedIn([Event(1, OurDisk, "\\Device\\HarddiskVolume4\\")]));
    }

    /// <summary>Nine values: every text comes after its own length.</summary>
    private static (uint Number, string[] Values) Event(uint number, string device, string program, string commandLine = "") =>
        (number, ["40188", "52", program, "56", device, "36", commandLine, "58", device]);
}
