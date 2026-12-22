using SCSI;
using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Adapters.Iscsi.Tests;

/// <summary>
/// What the device does when the bytes arriving at it make no sense.
/// </summary>
/// <remarks>
/// 🔴 THIS IS INPUT SURFACE W7 AND IT IS THE ONLY ONE THAT WAS NOT VALIDATED. The
/// remarks above the executor that opens the socket say it plainly: the bytes arrive
/// from any process on the machine, at any privilege level. Every other input in this
/// product is inspected before it is believed. The command block was indexed straight
/// away, and the numbers inside it were multiplied without a glance.
///
/// 🔴 EVERY ASSERTION HERE IS ABOUT THE PROCESS SURVIVING, and that is not the same as
/// the request succeeding. A malformed command deserves a refusal. What it must never
/// get is an exception on one of the library's own threads, where nothing catches and
/// the run of somebody testing their own application ends instead.
///
/// Reachable at all because the test assembly sees the internals of this adapter -
/// granted in W1 so that a deadlock could be tested against a real pipe, and worth as
/// much here. Before that, every one of these was a defect nothing could guard.
/// </remarks>
public sealed class DeviceSurfaceTests
{
    private const string Serial = "VPLTESTSERIAL01";
    private const int SectorBytes = 512;
    private const long DiskBytes = 1024 * 1024;

    private static VirtualDisk NewDisk() => new(DiskBytes, SectorBytes);

    private static VplScsiTarget NewTarget(bool advertisesWriteCache = false) => new(
        NewDisk(),
        new DeviceProperties
        {
            SizeBytes = DiskBytes,
            SectorSize = SectorSizeKind.Native512,
            Removable = true,
            AdvertisesWriteCache = advertisesWriteCache,
        },
        Serial);

    /// <summary>MODE SENSE(6) for every page, as Windows sends it, cut to each shorter length.</summary>
    /// <remarks>
    /// Every length from one byte to one short of whole. Measured 2026-10-28 against the
    /// library itself (tools probe w16-k01-biblioteka): all five throw IndexOutOfRangeException
    /// inside it.
    /// </remarks>
    public static TheoryData<byte[]> TruncatedModeSense()
    {
        byte[] whole = [0x1A, 0x00, 0x3F, 0x00, 0xFF, 0x00];
        var data = new TheoryData<byte[]>();
        for (int length = 1; length < whole.Length; length++)
        {
            data.Add(whole[..length]);
        }

        return data;
    }

    /// <summary>
    /// 🔴 K01: A SHORT MODE SENSE ON A DEVICE THAT ADVERTISES A WRITE CACHE IS REFUSED, NOT THROWN ON.
    /// </summary>
    /// <remarks>
    /// The write cache bit is patched into EVERY mode sense answer of such a device, so the
    /// command went to the library through its own branch - outside the guard the other
    /// commands go through. Any local process holding a session could end the run with six
    /// bytes, or fewer.
    /// </remarks>
    [Theory]
    [MemberData(nameof(TruncatedModeSense))]
    public void ATruncatedModeSenseOnADeviceAdvertisingAWriteCacheIsRefused(byte[] commandBytes)
    {
        VplScsiTarget target = NewTarget(advertisesWriteCache: true);

        AssertRefusedWithoutAThrow(target, commandBytes, []);
    }

    /// <summary>The same short MODE SENSE while write-protect is armed, the other way into that branch.</summary>
    [Theory]
    [MemberData(nameof(TruncatedModeSense))]
    public void ATruncatedModeSenseOnAProtectedMediumIsRefused(byte[] commandBytes)
    {
        VplScsiTarget target = NewTarget();
        target.Arm(FaultKind.WriteProtect, FaultParameters.None);

        AssertRefusedWithoutAThrow(target, commandBytes, []);
    }

    /// <summary>
    /// The control arm: a short MODE SENSE on a device with neither reason to edit the answer.
    /// </summary>
    /// <remarks>
    /// This one went through the guarded path before K01 too, so it passes on both sides of
    /// the change - and if it ever fails, the two tests above are failing for a reason that
    /// is not the branch they name.
    /// </remarks>
    [Theory]
    [MemberData(nameof(TruncatedModeSense))]
    public void ATruncatedModeSenseOnAPlainDeviceIsRefused(byte[] commandBytes)
    {
        AssertRefusedWithoutAThrow(NewTarget(), commandBytes, []);
    }

    /// <summary>
    /// 🔴 K01, THE SECOND HALF: A SHORT WRITE CARRYING FORCE UNIT ACCESS UNDER unflushed-write-cache.
    /// </summary>
    /// <remarks>
    /// Two bytes are enough to carry the bit, and the branch that honours it handed the
    /// command to the library unguarded. Measured against the library: WRITE(10) cut to two
    /// to nine bytes and WRITE(16) cut to two to fifteen all throw.
    /// </remarks>
    [Theory]
    [InlineData(new byte[] { 0x2A, 0x08 })]
    [InlineData(new byte[] { 0x2A, 0x08, 0x00, 0x00, 0x00, 0x01 })]
    [InlineData(new byte[] { 0x8A, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01 })]
    public void ATruncatedForcedWriteUnderAWithheldCacheIsRefused(byte[] commandBytes)
    {
        VplScsiTarget target = NewTarget();
        Assert.True(target.TryPrepareWriteBackCache());
        Assert.True(target.LoadSchedule(FaultSchedule.Of(
            [new FaultScheduleEntry(0, FaultKind.UnflushedWriteCache, FaultParameters.None)])));

        AssertRefusedWithoutAThrow(target, commandBytes, new byte[SectorBytes]);
        Assert.Equal(0, target.UnflushedBytes);
    }

    /// <summary>The command comes back as a refusal, and nothing escapes on the way.</summary>
    private static void AssertRefusedWithoutAThrow(VplScsiTarget target, byte[] commandBytes, byte[] data)
    {
        SCSIStatusCodeName status = SCSIStatusCodeName.Good;

        Exception? thrown = Record.Exception(
            () => status = target.ExecuteCommand(commandBytes, new LUNStructure(0), data, out _));

        Assert.Null(thrown);
        Assert.Equal(SCSIStatusCodeName.CheckCondition, status);
    }

    /// <summary>
    /// 🔴 AN EMPTY COMMAND BLOCK IS ANSWERED, NOT THROWN ON.
    /// </summary>
    /// <remarks>
    /// The first byte was read before anything was checked, so a zero length block
    /// ended the process. This is the cheapest possible thing for a stranger to send.
    /// </remarks>
    [Fact]
    public void AnEmptyCommandBlockIsRefusedRatherThanThrownOn()
    {
        VplScsiTarget target = NewTarget();

        SCSIStatusCodeName status = target.ExecuteCommand([], new LUNStructure(0), [], out byte[] response);

        Assert.Equal(SCSIStatusCodeName.CheckCondition, status);
        Assert.NotNull(response);
    }

    /// <summary>
    /// A command block cut short part way through is answered too.
    /// </summary>
    /// <remarks>
    /// Two of the branches read the second and third bytes to decide what is being
    /// asked. A block carrying only the operation code reached both.
    /// </remarks>
    [Theory]
    [InlineData(new byte[] { 0x12 })]
    [InlineData(new byte[] { 0x12, 0x01 })]
    [InlineData(new byte[] { 0x9E })]
    [InlineData(new byte[] { 0x25 })]
    public void ATruncatedCommandBlockDoesNotEndTheProcess(byte[] commandBytes)
    {
        VplScsiTarget target = NewTarget();

        // The assertion is that this returns at all. What it returns is the inner
        // target's business, and pinning that would be a test about the library.
        Exception? thrown = Record.Exception(
            () => target.ExecuteCommand(commandBytes, new LUNStructure(0), [], out _));

        Assert.Null(thrown);
    }

    /// <summary>
    /// 🔴 A TRANSFER LENGTH BIG ENOUGH TO OVERFLOW THE ARITHMETIC IS REFUSED.
    /// </summary>
    /// <remarks>
    /// The buffer used to be sized by an int by int multiplication, so a large enough
    /// sector count came back negative and the allocation threw. Anything that survives
    /// the multiplication and is still absurd would have been an allocation attempt.
    /// </remarks>
    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue / 2)]
    [InlineData(1 << 20)]
    public void AnAbsurdTransferLengthIsRefusedRatherThanAllocated(int sectorCount)
    {
        VirtualDisk disk = NewDisk();

        byte[] answer = disk.ReadSectors(0, sectorCount);

        Assert.Empty(answer);
    }

    /// <summary>A sector count of zero or below asks for nothing and gets nothing.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ATransferOfNothingComesBackEmpty(int sectorCount)
    {
        Assert.Empty(NewDisk().ReadSectors(0, sectorCount));
    }

    /// <summary>
    /// An address that overflows when turned into an offset does not reach the copy.
    /// </summary>
    /// <remarks>
    /// A sector index near the top of its range multiplied by the sector size wraps to a
    /// negative offset, which passes a "before the end" test and then throws inside the
    /// copy. The device answers zeroes for anything past its real end - a device that
    /// claims more capacity than it holds has to answer for what it claims - so the
    /// answer here is a buffer, not a refusal.
    /// </remarks>
    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MaxValue / 2)]
    [InlineData(-1L)]
    public void AnAddressThatOverflowsIsAnsweredRatherThanThrownOn(long sectorIndex)
    {
        VirtualDisk disk = NewDisk();

        Exception? thrown = Record.Exception(() => disk.ReadSectors(sectorIndex, 1));

        Assert.Null(thrown);
    }

    /// <summary>Writing at an impossible address changes nothing and throws nothing.</summary>
    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(-1L)]
    [InlineData(1L << 55)] // times 512 is exactly zero, the first sector
    public void WritingAtAnImpossibleAddressIsIgnored(long sectorIndex)
    {
        VirtualDisk disk = NewDisk();

        Exception? thrown = Record.Exception(
            () => disk.WriteSectors(sectorIndex, new byte[SectorBytes]));

        Assert.Null(thrown);
        Assert.Equal(-1, disk.HighestSectorWritten);
    }

    /// <summary>
    /// 🔴 A WRITE THAT CARRIED NOTHING DOES NOT COUNT AS PROOF A SECTOR WAS REACHED.
    /// </summary>
    /// <remarks>
    /// Integer division rounds towards zero, so an empty transfer used to record the
    /// sector the command NAMED. That number goes into the machine readable report as
    /// evidence the write reached the medium, so raising it here is forging evidence.
    /// </remarks>
    [Fact]
    public void AWriteCarryingNoBytesDoesNotRaiseTheProofOfWriting()
    {
        VirtualDisk disk = NewDisk();

        disk.WriteSectors(3, []);

        Assert.Equal(-1, disk.HighestSectorWritten);
    }

    /// <summary>
    /// The negative control: a write that DID carry bytes raises it.
    /// </summary>
    /// <remarks>
    /// Without this, a repair that simply stopped recording anything would pass the test
    /// above and destroy the only evidence that a write reached the device.
    /// </remarks>
    [Fact]
    public void AWriteCarryingBytesDoesRaiseTheProofOfWriting()
    {
        VirtualDisk disk = NewDisk();

        disk.WriteSectors(3, new byte[SectorBytes]);

        Assert.Equal(3, disk.HighestSectorWritten);
    }

    /// <summary>
    /// 🔴 THE MARK SURVIVES MANY WRITERS AT ONCE, which is how it really arrives.
    /// </summary>
    /// <remarks>
    /// Writes come in on the library's threads, several at a time. Read, compare and
    /// write as three separate steps can interleave so that a lower sector overwrites a
    /// higher one - and the direction matters, because the report would then say the
    /// proving write never reached a device it had reached.
    ///
    /// ⚠️ A RACE IS NOT PROVED BY A TEST PASSING ONCE, and this one does not claim to
    /// prove it. It exercises the path with real contention so that a version without
    /// the compare and swap has somewhere to go wrong. The argument for correctness is
    /// the loop itself.
    /// </remarks>
    [Fact]
    public void ManyWritersAtOnceLeaveTheHighestSectorRecorded()
    {
        VirtualDisk disk = NewDisk();
        int sectors = (int)(DiskBytes / SectorBytes);

        Parallel.For(0, sectors, sector => disk.WriteSectors(sector, new byte[SectorBytes]));

        Assert.Equal(sectors - 1, disk.HighestSectorWritten);
    }

    /// <summary>
    /// Operations the device really served are still counted while all of this happens.
    /// </summary>
    /// <remarks>
    /// The floor for this file: a guard that refused everything would pass every test
    /// above while turning the device into a brick. This says the ordinary path still
    /// works.
    /// </remarks>
    [Fact]
    public void OrdinaryReadsAndWritesStillWork()
    {
        VirtualDisk disk = NewDisk();
        var payload = new byte[SectorBytes];
        payload[0] = 0xAB;

        disk.WriteSectors(1, payload);
        byte[] back = disk.ReadSectors(1, 1);

        Assert.Equal(SectorBytes, back.Length);
        Assert.Equal(0xAB, back[0]);
        Assert.Equal(2, disk.ServedOperations);
    }

    /// <summary>
    /// 🔴 A SECOND FAULT REPLACES THE FIRST, INCLUDING TAKING THE FIRST ONE OFF.
    /// </summary>
    /// <remarks>
    /// The port promises that arming a fault REPLACES whatever was armed before, so
    /// moving from silent-corruption to write-error has to stop the corruption. The
    /// defence is structural - one method taking a range or its absence, with nothing
    /// to forget - and until 2026-09-03 nothing could ASK whether it worked: this disk
    /// is internal and the test assembly could not see it.
    ///
    /// ⚠️ The registry of mutations carried that as a gap for months, with the reason
    /// written down. Granting the test assembly the internals in W1 quietly made the
    /// reason false, which is why the entry was corrected the same day rather than left
    /// standing as a comfortable explanation.
    /// </remarks>
    [Fact]
    public void TakingTheCorruptionOffMakesTheDiskHonestAgain()
    {
        VirtualDisk disk = NewDisk();
        var payload = new byte[SectorBytes];
        payload[0] = 0xAB;
        disk.WriteSectors(0, payload);

        disk.SetCorruption((0, SectorBytes));
        byte[] whileArmed = disk.ReadSectors(0, 1);

        disk.SetCorruption(null);
        byte[] afterDisarming = disk.ReadSectors(0, 1);

        Assert.True(
            disk.AlteredBytes > 0,
            "The corruption altered nothing while armed, so this test proves nothing "
            + "about taking it off again.");

        Assert.NotEqual(payload[0], whileArmed[0]);
        Assert.Equal(payload[0], afterDisarming[0]);
    }

    /// <summary>
    /// 🔴 THE IDENTITY ANSWER HANDED OUT ONCE CANNOT SPOIL THE NEXT ONE.
    /// </summary>
    /// <remarks>
    /// Four answers are built once in the constructor because the hot path may not
    /// allocate. Handing out the cached array itself means trusting the library never to
    /// trim it to an allocation length or pad it in place - and the failure that would
    /// cause is the worst kind this product has, because the device keeps working and
    /// simply reports the wrong identity from then on, for every query.
    ///
    /// The test writes into the buffer it was given, which is exactly what a caller
    /// truncating in place would do, and then asks again.
    /// </remarks>
    [Fact]
    public void ScribblingOnOneIdentityAnswerDoesNotSpoilTheNext()
    {
        VplScsiTarget target = NewTarget();
        byte[] inquiry = [0x12, 0x01, 0x80, 0x00, 0xFF, 0x00];

        target.ExecuteCommand(inquiry, new LUNStructure(0), [], out byte[] first);

        // 🔴 PROVE THE CACHED ANSWER IS THE ONE UNDER TEST. Without this the whole test
        // passes when the command falls through to the inner target, because two fresh
        // buffers cannot spoil each other and nothing would have been measured.
        Assert.Equal(ScsiAnswers.UnitSerialNumber(Serial), first);

        byte[] asItShouldBe = [.. first];

        // What a caller trimming or padding the buffer in place would do.
        Array.Clear(first);

        target.ExecuteCommand(inquiry, new LUNStructure(0), [], out byte[] second);

        Assert.Equal(asItShouldBe, second);
        Assert.NotEqual(second, first);
    }

    /// <summary>
    /// Attaching the identity twice is refused rather than answered twice over.
    /// </summary>
    /// <remarks>
    /// Every call added another handler with nothing taking one off, so the answers
    /// would be written twice - harmless while they agree and impossible to reason about
    /// the moment they do not. Called once today. The method is public and its own
    /// remarks call it the part that goes wrong.
    /// </remarks>
    [Fact]
    public void AttachingTheIdentityTwiceIsRefused()
    {
        VplScsiTarget target = NewTarget();

        target.AttachIdentity();

        Assert.Throws<InvalidOperationException>(target.AttachIdentity);
    }

    /// <summary>MODE SENSE(6) as Windows sends it, asking for all pages.</summary>
    private static byte[] ModeSenseSix() => [0x1A, 0x00, 0x3F, 0x00, 0xFF, 0x00];

    /// <summary>The device specific parameter byte of a six byte mode header.</summary>
    private const int WriteProtectByte = 2;

    private const byte WriteProtectBit = 0x80;

    /// <summary>A protected medium says so when asked, and only then.</summary>
    /// <remarks>
    /// 🔴 THE NEGATIVE ARMS ARE THE POINT. A device answering that it is write protected
    /// while carrying write-error, or while carrying nothing at all, is a device lying
    /// about itself - and Windows believes that answer, so Get-Disk would report a read
    /// only medium on a run that never asked for one.
    ///
    /// Measured against a real initiator on 2026-09-06: the six byte form is the one
    /// Windows sends, the library answers it with 24, 32 and 44 byte replies, and the
    /// byte carrying this flag came back as 0x10 before the change and 0x90 after.
    /// </remarks>
    [Theory]
    [InlineData(FaultKind.WriteProtect, true)]
    [InlineData(FaultKind.WriteError, false)]
    [InlineData(FaultKind.None, false)]
    public void OnlyAProtectedMediumAnswersThatItIsProtected(FaultKind fault, bool expected)
    {
        VplScsiTarget target = NewTarget();
        target.Arm(fault, FaultParameters.None);

        target.ExecuteCommand(ModeSenseSix(), new LUNStructure(0), [], out byte[] response);

        Assert.True(
            response.Length > WriteProtectByte,
            "The mode header came back too short to carry the flag at all, so this test "
            + "would pass for the wrong reason. Length was " + response.Length + ".");

        bool answered = (response[WriteProtectByte] & WriteProtectBit) != 0;

        Assert.True(
            answered == expected,
            $"With {fault} armed the medium answered protected={answered}, expected "
            + $"{expected}. Header byte was 0x{response[WriteProtectByte]:X2}.");
    }

    /// <summary>
    /// 🔴 THE TWO REFUSING FAULTS DO NOT SAY THE SAME THING ABOUT THEMSELVES.
    /// </summary>
    /// <remarks>
    /// Both turn a write away, and both were measured to reach an application through a
    /// file system as ERROR_IO_DEVICE 1117 - the storage stack collapses sense data.
    /// They are still told apart here, because the sense data is what the device says
    /// about itself and a protected medium reporting a medium error would be describing
    /// a fault it does not have to anything that reads the bytes rather than the code.
    ///
    /// The assertion compares the two answers rather than pinning either one's bytes. A
    /// fixture spelling out a sense block would be a copy of the library's own layout,
    /// and it would pass while both faults sent the same wrong thing.
    /// </remarks>
    [Fact]
    public void TheTwoRefusingFaultsSendDifferentSenseData()
    {
        byte[] write = [0x2A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00];

        VplScsiTarget onError = NewTarget();
        onError.Arm(FaultKind.WriteError, FaultParameters.None);
        SCSIStatusCodeName errorStatus =
            onError.ExecuteCommand(write, new LUNStructure(0), new byte[SectorBytes], out byte[] errorSense);

        VplScsiTarget onProtect = NewTarget();
        onProtect.Arm(FaultKind.WriteProtect, FaultParameters.None);
        SCSIStatusCodeName protectStatus =
            onProtect.ExecuteCommand(write, new LUNStructure(0), new byte[SectorBytes], out byte[] protectSense);

        Assert.Equal(SCSIStatusCodeName.CheckCondition, errorStatus);
        Assert.Equal(SCSIStatusCodeName.CheckCondition, protectStatus);

        Assert.True(
            !errorSense.SequenceEqual(protectSense),
            "write-error and write-protect returned identical sense data, so the device "
            + "describes itself the same way whichever fault it carries.");
    }

    /// <summary>Both refusing faults refuse, and a device carrying neither does not.</summary>
    /// <remarks>
    /// The positive half of the pair above. Without it, sense data that differed while
    /// neither fault actually refused anything would still pass.
    /// </remarks>
    [Theory]
    [InlineData(FaultKind.WriteProtect, SCSIStatusCodeName.CheckCondition)]
    [InlineData(FaultKind.WriteError, SCSIStatusCodeName.CheckCondition)]
    [InlineData(FaultKind.SilentCorruption, SCSIStatusCodeName.Good)]
    public void OnlyTheRefusingFaultsTurnAWriteAway(FaultKind fault, SCSIStatusCodeName expected)
    {
        byte[] write = [0x2A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00];

        VplScsiTarget target = NewTarget();
        target.Arm(fault, FaultParameters.None);

        SCSIStatusCodeName status =
            target.ExecuteCommand(write, new LUNStructure(0), new byte[SectorBytes], out _);

        Assert.Equal(expected, status);
    }
}
