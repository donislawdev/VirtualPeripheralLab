using System.Collections.Generic;
using System.Linq;
using ISCSI.Server;
using SCSI;
using Vpl.Adapters.Iscsi;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// The frequency modifier where it actually happens: on the device, one write at a time.
/// </summary>
/// <remarks>
/// 🔴 THE STRONGEST ASSERTION HERE IS THE ONE ON EXACT INDICES, and it is worth saying
/// why rather than leaving it to look like over specification. A rate can be right while
/// the mechanism is wrong: a gate that refused the first seven writes and then nothing
/// would give the same one in five over forty operations and be a completely different
/// experiment. Naming WHICH writes are refused is what separates "thinned out" from
/// "stopped early", and it ties the device's behaviour to the published derivation
/// rather than to itself.
///
/// ⚠️ THOSE INDICES WERE COMPUTED OUTSIDE THIS PRODUCT. The same second implementation
/// of SplitMix64 that CoordinateDrawTests is frozen against produced them, so this file
/// proves the whole chain agrees with it: seed to key in the core, key to draw on the
/// hot path, draw to a refused SCSI command.
/// </remarks>
public sealed class FrequencyTargetTests
{
    private const string Serial = "VPLTESTSERIAL03";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    /// <summary>The signature preset's seed and the step that carries the modifier.</summary>
    private const long PresetSeed = 20260908;
    private const int PresetStep = 2;

    /// <summary>
    /// Which of the first forty candidate operations one in five strikes.
    /// </summary>
    /// <remarks>
    /// Seven of forty rather than exactly eight, and that is the modifier being honest:
    /// a draw per operation gives about a fifth, never precisely every fifth. A test
    /// expecting eight would be testing a counter, which is the thing this deliberately
    /// is not.
    /// </remarks>
    private static readonly int[] StruckAmongForty = [4, 7, 9, 16, 27, 30, 32];

    private static VplScsiTarget NewTarget() => new(
        new VirtualDisk(DiskBytes, SectorBytes),
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
        },
        Serial);

    private static byte[] WriteBlocks(int sector, int blocks) =>
    [
        0x2A, 0,
        (byte)(sector >> 24), (byte)(sector >> 16), (byte)(sector >> 8), (byte)sector,
        0,
        (byte)(blocks >> 8), (byte)blocks,
        0,
    ];

    private static SCSIStatusCodeName Write(VplScsiTarget target, int sector, int blocks = 1) =>
        target.ExecuteCommand(
            WriteBlocks(sector, blocks),
            new LUNStructure(0),
            new byte[blocks * SectorBytes],
            out _);

    private static FaultScheduleEntry OneInFiveAtStart() => new(
        0,
        FaultKind.WriteError,
        FaultParameters.None,
        new FaultFrequency(5),
        CoordinateDraw.KeyFor(PresetSeed, PresetStep));

    /// <summary>Sends forty writes and reports which of them came back refused.</summary>
    private static int[] RefusedAmongForty(VplScsiTarget target) =>
        Enumerable.Range(0, 40)
            .Where(index => Write(target, sector: index) == SCSIStatusCodeName.CheckCondition)
            .ToArray();

    [Fact]
    public void OneInFiveRefusesExactlyTheOperationsTheDerivationNames()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(OneInFiveAtStart());

        Assert.Equal<IEnumerable<int>>(StruckAmongForty, RefusedAmongForty(target));
    }

    [Fact]
    public void WithoutAModifierEveryWriteIsRefused()
    {
        // 🔴 THE NEGATIVE CONTROL, AND WITHOUT IT THE TEST ABOVE PROVES HALF OF WHAT IT
        // LOOKS LIKE. A device that had simply become worse at refusing would also refuse
        // seven of forty. This says the same device, the same writes and the same fault
        // refuse all forty when nothing asked for a frequency.
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.WriteError, FaultParameters.None);

        Assert.Equal(40, RefusedAmongForty(target).Length);
    }

    [Fact]
    public void TheCountersSayHowManyWereJudgedAndHowManyWereStruck()
    {
        VplScsiTarget target = NewTarget();
        target.Arm(OneInFiveAtStart());

        RefusedAmongForty(target);

        // The pair is the only evidence a modifier leaves. Forty judged, seven struck -
        // "seven refused" alone could not tell a working modifier from a fault that
        // barely fired.
        Assert.Equal(40, target.FrequencyCandidates);
        Assert.Equal(StruckAmongForty.Length, target.FrequencyStrikes);
        Assert.Equal(StruckAmongForty.Length, target.RefusedOperations);
    }

    [Fact]
    public void ADeviceWithNoModifierJudgesNothingAtAll()
    {
        // ⚠️ ZERO HERE IS AN ANSWER, NOT A GAP, and this is the test that makes the
        // report readable: candidates stay at zero precisely when there was no modifier,
        // so a reader seeing zero beside forty refusals knows no thinning was asked for
        // rather than suspecting a broken counter.
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.WriteError, FaultParameters.None);

        RefusedAmongForty(target);

        Assert.Equal(0, target.FrequencyCandidates);
        Assert.Equal(0, target.FrequencyStrikes);
        Assert.Equal(40, target.RefusedOperations);
    }

    [Fact]
    public void TheWritesItSparesAreAcceptedAndCountTowardsTheNextStep()
    {
        // 🔴 THE INTERACTION THAT DECIDES WHETHER A PRESET STILL WORKS. A thinned out
        // write-error accepts most writes, and accepted bytes are what a bytesWritten
        // trigger counts (ADR-47). If sparing a write also stopped it counting, every
        // step after a frequency step would fire late or never - and the preset is
        // exactly that shape: a frequency step with another step behind it.
        VplScsiTarget target = NewTarget();
        target.Arm(OneInFiveAtStart());

        RefusedAmongForty(target);

        long accepted = (40 - StruckAmongForty.Length) * (long)SectorBytes;
        Assert.Equal(accepted, target.MediumBytesWritten);
    }

    [Fact]
    public void ArmingAgainStartsTheOperationIndexOver()
    {
        // The index is a coordinate within a step, not a running total. Carrying it
        // across a switch would make one step's results depend on how much traffic the
        // step before it happened to see, which is the one thing drawing by coordinate
        // exists to prevent.
        // 🔴 THE FIRST ARMING HAS TO CARRY A FREQUENCY TOO, and the first version of this
        // test did not - which made it pass against a device that never reset anything.
        // Found by mutation on 2026-09-12: with no modifier the gate returns before
        // touching the index, so those writes advanced nothing and there was no carried
        // over state to reset. ⚠️ The test asserted the right property and set up a state
        // in which the property could not be violated.
        VplScsiTarget first = NewTarget();
        first.Arm(OneInFiveAtStart());
        int[] before = RefusedAmongForty(first);

        VplScsiTarget second = NewTarget();
        second.Arm(OneInFiveAtStart());
        Write(second, sector: 100);
        Write(second, sector: 101);
        Write(second, sector: 102);
        second.Arm(OneInFiveAtStart());
        int[] after = RefusedAmongForty(second);

        Assert.Equal<IEnumerable<int>>(before, after);
    }

    [Fact]
    public void ArmingWithoutAModifierClearsTheOneBefore()
    {
        // ⚠️ THE HALF OF THE PAIR THAT IS EASY TO FORGET. The short form of arming has to
        // RESET the frequency rather than leave the previous one standing, or a fault
        // armed after a thinned out one would inherit a modifier its step never asked
        // for - a different experiment under the right name, again.
        VplScsiTarget target = NewTarget();
        target.Arm(OneInFiveAtStart());
        target.Arm(FaultKind.WriteError, FaultParameters.None);

        Assert.Equal(40, RefusedAmongForty(target).Length);
    }
}
