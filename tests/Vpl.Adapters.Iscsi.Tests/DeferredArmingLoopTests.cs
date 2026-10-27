using System.Collections.Concurrent;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The thread that finishes deferred switches, and the one thing it may never do: let an
/// exception out.
/// </summary>
/// <remarks>
/// 🔴 AN EXCEPTION LEAVING THIS THREAD ENDS THE PROCESS WITH THE DEVICE ATTACHED - measured
/// 2026-10-26 by a probe: a failure on a thread other than the main one runs no `finally`
/// anywhere. Reachable without a device since W11, because the loop is its own type and the
/// finishing step is handed in - here, one that throws.
/// </remarks>
public sealed class DeferredArmingLoopTests
{
    private const string Serial = "VPLTESTSERIAL04";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    private static VplScsiTarget NewTarget() => new(
        new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        },
        Serial);

    private static SCSIStatusCodeName Write(VplScsiTarget target, int sector, int blocks) =>
        target.ExecuteCommand(
            [
                0x2A, 0,
                (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
                0,
                (byte)(blocks >> 8), (byte)blocks,
                0,
            ],
            new LUNStructure(0),
            new byte[blocks * SectorBytes],
            out _);

    private static FaultScheduleEntry At(long thresholdBytes, FaultKind kind) =>
        new(thresholdBytes, kind, FaultParameters.None);

    /// <summary>
    /// 🔴 A finishing step that throws is reported as a switch that did not arm, the thread
    /// lives on, and the device is left exactly as it was.
    /// </summary>
    /// <remarks>
    /// Three things, because the loop could get each wrong on its own: let the exception
    /// out (the task faults), swallow it without saying so (no problem reported), or leave
    /// the switch hanging or half armed (still due, or refusing writes).
    ///
    /// ⚠️ UNTIL W13 THE THIRD CHECK WAS "THE STEP AFTER IT FIRES". Nothing may follow
    /// write-protect since ADR-58, so the switch not hanging is now shown by the device
    /// taking writes and having nothing left due.
    /// </remarks>
    [Fact]
    public async Task AFinishingStepThatThrowsIsReportedAndLeavesTheDeviceAsItWas()
    {
        VplScsiTarget target = NewTarget();
        target.LoadSchedule(FaultSchedule.Of([At(2 * SectorBytes, FaultKind.WriteProtect)]));

        var problems = new ConcurrentQueue<string?>();
        Task serving = Task.Run(
            () => DeferredArmingLoop.Serve(
                target,
                _ => throw new InvalidOperationException("a failure nobody predicted"),
                problems.Enqueue),
            TestContext.Current.CancellationToken);

        Write(target, sector: 0, blocks: 4);

        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (problems.IsEmpty && waited.Elapsed < Patience)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(problems.TryDequeue(out string? problem), "The failure was swallowed without a word.");
        Assert.Equal(AdapterMessageKeys.MediumCouldNotBeProtected, problem);
        Assert.False(serving.IsFaulted, "The exception left the thread.");
        Assert.False(target.DeferredArmingIsDue);
        Assert.Equal(-1, target.FiredAtBytes[0]);

        // Nothing half armed: the medium still takes writes and the target refuses none.
        Assert.Equal(SCSIStatusCodeName.Good, Write(target, sector: 4, blocks: 8));
        Assert.Equal(0, target.RefusedOperations);
        Assert.True(target.ScheduleIsExhausted);

        // And the thread still obeys the one way it is told to stop.
        target.Disarm();
        Task first = await Task.WhenAny(serving, Task.Delay(Patience, TestContext.Current.CancellationToken));
        Assert.True(first == serving, "The loop did not end when the device went away.");
        Assert.False(serving.IsFaulted);
    }
}
