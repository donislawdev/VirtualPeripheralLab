using Vpl.Core.Devices;
using Xunit;

namespace Vpl.Core.Tests.Devices;

/// <summary>
/// Which operations each injectable fault actually touches, and what proves it fired.
/// </summary>
/// <remarks>
/// 🔴 THIS FILE IS A DEFECT MOVED WITHIN REACH, not a new feature described. The test
/// deciding whether a write is refused used to sit inside the SCSI command handler and
/// read "is any fault active" - correct while one fault existed, wrong the moment a
/// second one arrived. It would have made silent-corruption refuse every write, which
/// is write-error under somebody else's name, on a run that still looks right.
///
/// It was reachable only with a device attached, so nothing could redden for it. These
/// assertions exist because the question moved into the core, where they can be asked
/// at a desk.
///
/// 🔴 THE SAME DEFECT HAS NOW ARRIVED THREE TIMES, EACH WITH THE NEXT FAULT, and that
/// is the reason this file grows rather than being tidied. write-protect refuses writes
/// the way write-error does, so a predicate reading "does this fault refuse" would judge
/// it by refusals - and Windows turns a write to a read only disk away before any
/// command leaves the machine, so that counter stays at zero however hard an application
/// pushes. Measured 2026-09-06: twelve writes before arming and twelve after.
/// </remarks>
public sealed class FaultBehaviourTests
{
    /// <summary>A device on which nothing was counted at all.</summary>
    private static readonly FaultCounters Nothing = default;

    /// <summary>Both refusing faults refuse, and the faults that do not, do not.</summary>
    /// <remarks>
    /// ⚠️ THIS TEST USED TO BE CALLED "only write-error refuses writes" AND THAT NAME
    /// STOPPED BEING TRUE. write-protect refuses at the device as well: the mounted
    /// volume is what normally turns a write away, but the socket is open to any process
    /// on the machine, and an initiator ignoring the MODE SENSE answer must get nowhere
    /// rather than through. The name is corrected rather than the assertion loosened.
    /// </remarks>
    [Fact]
    public void TheTwoRefusingFaultsRefuseAndTheOthersDoNot()
    {
        Assert.True(FaultBehaviour.RefusesWrites(FaultKind.WriteError));
        Assert.True(FaultBehaviour.RefusesWrites(FaultKind.WriteProtect));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.None));
    }

    [Fact]
    public void OnlySilentCorruptionAltersContentOnRead()
    {
        Assert.True(FaultBehaviour.AltersContentOnRead(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.WriteError));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.WriteProtect));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.None));
    }

    /// <summary>Only write-protect makes the medium answer that it is read only.</summary>
    /// <remarks>
    /// 🔴 SEPARATE FROM REFUSING, BECAUSE MEASUREMENT SAYS THEY ARE SEPARATE. The bit in
    /// the MODE SENSE answer stops nothing on its own - twenty nine writes reached the
    /// medium across two runs while it was set - and the disk attribute that does stop
    /// them is not a SCSI answer at all. A version of this predicate that agreed with
    /// RefusesWrites would put write-error on a device claiming to be write protected,
    /// which is a device lying about itself.
    /// </remarks>
    [Fact]
    public void OnlyWriteProtectReportsTheMediumProtected()
    {
        Assert.True(FaultBehaviour.ReportsMediumProtected(FaultKind.WriteProtect));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.WriteError));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.None));
    }

    /// <summary>Only write-protect owes a system call to finish arming.</summary>
    /// <remarks>
    /// 🔴 A FIFTH QUESTION RATHER THAN A REUSE OF THE ONE ABOVE, and the reason is that
    /// the two agree today by coincidence. One asks what the medium says about ITSELF, this
    /// asks whether the executor can finish arming where the trigger fired - and the day a
    /// fault answers the two differently, a single predicate would be answering the wrong
    /// question in whichever place it had been borrowed from. This project has paid for
    /// that shape twice already, both times recorded in FaultBehaviour's own header.
    ///
    /// ⚠️ latency IS THE ONE THAT MAKES THE POINT CHEAPLY. It is armed entirely on the
    /// target's own path, so a predicate returning true for it would send the arming
    /// thread off to hold a disk read only for a fault about a SLOW medium.
    /// </remarks>
    [Fact]
    public void OnlyTheFaultsThatOweASystemCallNeedDeferredArming()
    {
        // Over the whole enum since ADR-65, so another deferring fault has to be added here on
        // purpose - the executor refuses by name any deferred fault it has no branch for.
        FaultKind[] deferring = [.. Enum.GetValues<FaultKind>().Where(FaultBehaviour.NeedsDeferredArming)];

        Assert.Equal(new[] { FaultKind.WriteProtect, FaultKind.NoSpace, FaultKind.AbruptDisconnect }, deferring);
    }

    /// <summary>Exactly three faults end a schedule, and nothing else in the enum does.</summary>
    /// <remarks>
    /// 🔴 OVER THE WHOLE ENUM, NOT A HAND PICKED LIST - ADR-58, ADR-65. The refusal the reader
    /// prints names the faults in so many words ("comes after 'write-protect', 'no-space' or ..."),
    /// because they are the only ones this is true of. A fault added to this predicate later
    /// would get that sentence about somebody else - so adding one has to fail here, and the
    /// person who makes it fail is sent to the message in Vpl.Cli/Messages.cs.
    ///
    /// ⚠️ write-error IS THE NEIGHBOUR THAT MUST STAY OUT. It stops the counter too, but it
    /// is switched on on the library's thread straight after the crossing command, so the
    /// step after it is repeatable and replaces it honestly.
    /// </remarks>
    [Fact]
    public void ExactlyTheFaultsNothingCanFollowEndTheSchedule()
    {
        FaultKind[] ending = [.. Enum.GetValues<FaultKind>().Where(FaultBehaviour.EndsTheSchedule)];

        Assert.Equal(new[] { FaultKind.WriteProtect, FaultKind.NoSpace, FaultKind.AbruptDisconnect }, ending);
    }

    /// <summary>
    /// 🔴 The regression itself, written as its own assertion so it cannot be lost.
    /// </summary>
    /// <remarks>
    /// silent-corruption ACCEPTS every write - that is the whole fault. A device that
    /// refused them would produce a run reporting a corruption injection while the
    /// application saw write failures, and the two findings send an investigation in
    /// opposite directions.
    /// </remarks>
    [Fact]
    public void SilentCorruptionAcceptsWritesBecauseThatIsTheWholeFault()
    {
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.SilentCorruption));
    }

    /// <summary>No fault refuses and alters at once, and a device with none does neither.</summary>
    /// <remarks>
    /// Pins the shape rather than the two answers above. A predicate widened to "any
    /// fault at all" passes both of the first two tests for write-error and fails here
    /// - which is the mutation this file was written against.
    /// </remarks>
    [Theory]
    [InlineData(FaultKind.None)]
    [InlineData(FaultKind.WriteError)]
    [InlineData(FaultKind.SilentCorruption)]
    [InlineData(FaultKind.WriteProtect)]
    public void NoFaultBothRefusesWritesAndAltersContent(FaultKind fault)
    {
        Assert.False(
            FaultBehaviour.RefusesWrites(fault) && FaultBehaviour.AltersContentOnRead(fault),
            $"{fault} claims to do both, so a device carrying it would be two faults at once.");
    }

    [Fact]
    public void ADeviceWithNoFaultBehavesLikeAnOrdinaryOne()
    {
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.None));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.None));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.None));
    }

    /// <summary>write-error is proven by operations refused and by nothing else.</summary>
    [Fact]
    public void WriteErrorIsProvenByRefusedOperations()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.WriteError, new FaultCounters { RefusedOperations = 1 }, default));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.WriteError, Nothing, default));
    }

    /// <summary>silent-corruption is proven by bytes altered and by nothing else.</summary>
    [Fact]
    public void SilentCorruptionIsProvenByAlteredBytes()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.SilentCorruption, new FaultCounters { AlteredBytes = 512 }, default));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.SilentCorruption, Nothing, default));
    }

    /// <summary>latency is proven by operations held back and by nothing else.</summary>
    /// <remarks>
    /// 🔴 THE FOURTH ARRIVAL OF THE SAME DEFECT, AND THE ASSERTIONS ARE WRITTEN AGAINST
    /// IT. This fault refuses nothing, alters nothing and protects nothing, so a branch
    /// reading any of the other three counters would report the slowest possible medium
    /// as a fault that never fired. The three False cases below are the mutation
    /// targets: each hands the fault a full counter belonging to a DIFFERENT fault and
    /// requires the answer to stay false.
    /// </remarks>
    [Fact]
    public void LatencyIsProvenByDelayedOperations()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.Latency, new FaultCounters { DelayedOperations = 1 }, default));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.Latency, Nothing, default));

        // Somebody else's evidence proves nothing about this fault.
        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.Latency, new FaultCounters { RefusedOperations = 99 }, default));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.Latency, new FaultCounters { AlteredBytes = 512 }, default));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.Latency, Nothing, new FaultStateReading(MediumReadOnly: true)));
    }

    /// <summary>
    /// 🔴 AND THE MIRROR: A DELAY COUNT PROVES NOTHING ABOUT THE OTHER THREE FAULTS.
    /// </summary>
    /// <remarks>
    /// Without this, a repair that made TookEffect answer true whenever ANY counter had
    /// moved would pass every test above. That repair is exactly the "is any fault
    /// active" question this type was created to delete, coming back in the shape of
    /// evidence instead of behaviour.
    /// </remarks>
    [Fact]
    public void ADelayCountProvesNothingAboutTheOtherFaults()
    {
        foreach (FaultKind other in new[]
        {
            FaultKind.WriteError,
            FaultKind.SilentCorruption,
            FaultKind.WriteProtect,
        })
        {
            Assert.False(
                FaultBehaviour.TookEffect(
                    other, new FaultCounters { DelayedOperations = 99 }, default),
                $"{other} was reported as proven by a delay count.");
        }
    }

    /// <summary>Only latency makes the medium answer late.</summary>
    /// <remarks>
    /// The pair matters more than either half. A predicate answering true for everything
    /// would make write-error slow as well, and one answering false for everything would
    /// leave latency armed and instant - both look like a working device from outside.
    /// </remarks>
    [Fact]
    public void OnlyLatencyDelaysOperations()
    {
        Assert.True(FaultBehaviour.DelaysOperations(FaultKind.Latency));

        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.WriteError));
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.WriteProtect));
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.None));
    }

    /// <summary>
    /// latency refuses nothing, alters nothing and protects nothing.
    /// </summary>
    /// <remarks>
    /// 🔴 THE ASSERTION THAT KEEPS IT FROM BECOMING write-error UNDER A NEW NAME. Every
    /// operation it touches is SERVED - late, correct and without a sense code - so a
    /// device refusing anything under this fault would be a different experiment
    /// carrying the name of this one, which is the failure this whole type exists for.
    /// </remarks>
    [Fact]
    public void LatencyChangesNothingBesidesWhenTheAnswerArrives()
    {
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.Latency));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.Latency));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.Latency));
    }

    /// <summary>write-protect is proven by the medium being held read only.</summary>
    /// <remarks>
    /// Its shape in the catalogue is a PERIOD rather than an event, so it is in effect by
    /// being true rather than by somebody bumping into it. The report carries
    /// servedOperations beside this flag, which is how a reader tells "protected and
    /// nobody wrote" apart from "protected and a write was turned away".
    /// </remarks>
    [Fact]
    public void WriteProtectIsProvenByTheMediumBeingProtected()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.WriteProtect, Nothing, new FaultStateReading(MediumReadOnly: true)));

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.WriteProtect, Nothing, default));
    }

    /// <summary>
    /// 🔴 THE THIRD ARRIVAL OF THE DEFECT THIS TYPE EXISTS FOR, PINNED ON ITS OWN.
    /// </summary>
    /// <remarks>
    /// write-protect refuses writes at the device, so the obvious branch judges it by
    /// refusals - and that branch is wrong for a measured reason rather than a
    /// theoretical one. Windows turns a write to a read only disk away before the
    /// command is sent, so the target's counter never moves: measured 2026-09-06,
    /// twelve writes before arming and twelve after, on both the file system route and
    /// the raw device route.
    ///
    /// The assertion is deliberately extreme. A hundred refusals with the medium NOT
    /// held protected must still read as a fault that did not take effect, because the
    /// half that bites is the disk attribute and refusals say nothing about it.
    /// </remarks>
    [Fact]
    public void WriteProtectIsNotProvenByRefusedOperations()
    {
        Assert.False(
            FaultBehaviour.TookEffect(
                FaultKind.WriteProtect, new FaultCounters { RefusedOperations = 100 }, default),
            "write-protect was called proven by refusals, and the counter it would read "
            + "stays at zero in every measured run because Windows refuses first.");
    }

    /// <summary>
    /// 🔴 EACH FAULT IS JUDGED BY ITS OWN EVIDENCE AND NEVER BY ANOTHER'S.
    /// </summary>
    /// <remarks>
    /// This is the set that makes the tests above mean something, and it is the exact
    /// defect this whole type was created for, one level up. A run asking only "did
    /// anything get refused" would report the most thorough corruption imaginable as a
    /// fault that never fired, because silent-corruption refuses nothing by definition -
    /// and a run asking only "were bytes altered" would call write-error dead while the
    /// application was being refused on every write.
    ///
    /// Every direction is asserted with the OTHER faults' evidence set high, so a
    /// predicate that had quietly collapsed into "any of these is non zero" fails here
    /// while passing everything above.
    /// </remarks>
    [Fact]
    public void TheOtherFaultsEvidenceNeverCountsForThisOne()
    {
        Assert.False(
            FaultBehaviour.TookEffect(
                FaultKind.WriteError, new FaultCounters { AlteredBytes = 4096 }, new FaultStateReading(MediumReadOnly: true)),
            "write-error was called proven by evidence it never produces.");

        Assert.False(
            FaultBehaviour.TookEffect(
                FaultKind.SilentCorruption, new FaultCounters { RefusedOperations = 7 }, new FaultStateReading(MediumReadOnly: true)),
            "silent-corruption was called proven by evidence it never produces.");

        Assert.False(
            FaultBehaviour.TookEffect(
                FaultKind.WriteProtect, new FaultCounters { RefusedOperations = 7, AlteredBytes = 4096 }, default),
            "write-protect was called proven by evidence it never produces.");
    }

    /// <summary>
    /// unflushed-write-cache is proven by bytes withheld OR bytes committed on request,
    /// and by nothing else.
    /// </summary>
    /// <remarks>
    /// 🔴 EITHER HALF, AND THE SECOND HALF IS THE ONE A REPAIR WOULD DROP. An application
    /// that flushed everything leaves nothing unflushed, and the fault worked exactly as
    /// designed on that run - judging it by unflushed bytes alone would call the careful
    /// application's run a fault that never fired. The flushed only case is therefore
    /// asserted true on its own. The False cases hand the fault every other fault's
    /// evidence and require it to stay unproven.
    /// </remarks>
    [Fact]
    public void UnflushedWriteCacheIsProvenByBytesWithheldOrFlushedOnRequest()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.UnflushedWriteCache, new FaultCounters { UnflushedBytes = 512 }, default));

        Assert.True(
            FaultBehaviour.TookEffect(
                FaultKind.UnflushedWriteCache, new FaultCounters { FlushedBytes = 512 }, default),
            "A run where every withheld byte was flushed on request is the fault working "
            + "and the application surviving it, not a fault that never fired.");

        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.UnflushedWriteCache, Nothing, default));

        // Somebody else's evidence proves nothing about this fault.
        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.UnflushedWriteCache, new FaultCounters { RefusedOperations = 99, AlteredBytes = 4096, DelayedOperations = 99 }, new FaultStateReading(MediumReadOnly: true)));
    }

    /// <summary>
    /// 🔴 AND THE MIRROR: UNFLUSHED OR FLUSHED BYTES PROVE NOTHING ABOUT THE OTHER FOUR.
    /// </summary>
    [Fact]
    public void UnflushedBytesProveNothingAboutTheOtherFaults()
    {
        foreach (FaultKind other in new[]
        {
            FaultKind.WriteError,
            FaultKind.SilentCorruption,
            FaultKind.WriteProtect,
            FaultKind.Latency,
        })
        {
            Assert.False(
                FaultBehaviour.TookEffect(
                    other, new FaultCounters { UnflushedBytes = 4096, FlushedBytes = 4096 }, default),
                $"{other} was reported as proven by bytes a write cache withheld.");
        }
    }

    /// <summary>Only unflushed-write-cache withholds durability, and it does nothing else.</summary>
    /// <remarks>
    /// The pair matters more than either half, for the reason OnlyLatencyDelaysOperations
    /// gives: a predicate true for everything would put every fault's writes in a cache,
    /// one false for everything would leave this fault armed and writing through. And a
    /// device refusing, altering or delaying anything under it would be a different
    /// experiment carrying this fault's name.
    /// </remarks>
    [Fact]
    public void OnlyUnflushedWriteCacheWithholdsDurabilityAndItDoesNothingElse()
    {
        Assert.True(FaultBehaviour.WithholdsDurability(FaultKind.UnflushedWriteCache));

        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.WriteError));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.SilentCorruption));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.WriteProtect));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.Latency));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.None));

        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.UnflushedWriteCache));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.UnflushedWriteCache));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.UnflushedWriteCache));
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.UnflushedWriteCache));
        Assert.False(FaultBehaviour.NeedsDeferredArming(FaultKind.UnflushedWriteCache));
    }

    /// <summary>A write cache cannot be thinned out to one write in five.</summary>
    /// <remarks>
    /// It is a state of the medium's cache, like write-protect is a state of the medium,
    /// and a cache that kept one write in five is a device the catalogue does not
    /// describe. Refused, so that a scenario asking for it is told rather than run as a
    /// different experiment.
    /// </remarks>
    [Fact]
    public void UnflushedWriteCacheRefusesAFrequencyModifier() =>
        Assert.False(FaultBehaviour.AcceptsFrequency(FaultKind.UnflushedWriteCache));

    /// <summary>A fault that was never armed took no effect, whatever the counters say.</summary>
    /// <remarks>
    /// Answered rather than thrown. A run whose fault this version cannot carry has to
    /// end with a true statement about it, and "nothing took effect" is true.
    /// </remarks>
    [Fact]
    public void AFaultThisVersionCannotCarryTookNoEffect() =>
        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.None, new FaultCounters { RefusedOperations = 9, AlteredBytes = 9 }, new FaultStateReading(MediumReadOnly: true)));

    /// <summary>The code a protected medium delivers is the measured one.</summary>
    /// <remarks>
    /// 🔴 PINNED BECAUSE IT IS THE WHOLE REASON write-protect EXISTS BESIDE write-error.
    /// Sense data sent per write collapses into ERROR_IO_DEVICE 1117 whatever it says -
    /// measured on four variants - so if this fault delivered the same code the two
    /// would be indistinguishable at the application and one of them would be pointless.
    /// Measured 2026-09-06 on both write routes: ERROR_WRITE_PROTECT 19.
    /// </remarks>
    /// <summary>no-space is proven by the free space read back, and by nothing else.</summary>
    /// <remarks>
    /// 🔴 BOTH DIRECTIONS, THE SHAPE write-protect TAUGHT - ADR-65 point 7. A full volume turns
    /// writes away in the file system, so no device counter moves for it: every other fault's
    /// evidence at full strength must not prove it, and its own evidence must not prove theirs.
    /// Zero bytes free is a reading and proves it, null is "never armed" and does not.
    /// </remarks>
    [Fact]
    public void NoSpaceIsProvenByTheFreeSpaceReadBackAndNothingElse()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.NoSpace, Nothing, new FaultStateReading(FreeBytes: 0)));
        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.NoSpace, new FaultCounters { RefusedOperations = 9, AlteredBytes = 9, DelayedOperations = 9, UnflushedBytes = 9, FlushedBytes = 9 }, new FaultStateReading(MediumReadOnly: true)));

        foreach (FaultKind other in Enum.GetValues<FaultKind>().Where(kind => kind != FaultKind.NoSpace))
        {
            Assert.False(
                FaultBehaviour.TookEffect(
                    other, Nothing, new FaultStateReading(FreeBytes: 0)),
                $"{other} took effect on the strength of no-space's evidence alone.");
        }
    }

    /// <summary>
    /// ADR-76: abrupt-disconnect is proven by the system no longer showing the disk, and by nothing else,
    /// and that proves no other fault.
    /// </summary>
    [Fact]
    public void AbruptDisconnectIsProvenByTheDiskBeingGoneAndNothingElse()
    {
        Assert.True(FaultBehaviour.TookEffect(
            FaultKind.AbruptDisconnect, Nothing, new FaultStateReading(DiskGone: true)));
        Assert.False(FaultBehaviour.TookEffect(
            FaultKind.AbruptDisconnect,
            new FaultCounters { RefusedOperations = 9, AlteredBytes = 9, DelayedOperations = 9, UnflushedBytes = 9, FlushedBytes = 9 },
            new FaultStateReading(MediumReadOnly: true, FreeBytes: 0)));

        foreach (FaultKind other in Enum.GetValues<FaultKind>().Where(kind => kind != FaultKind.AbruptDisconnect))
        {
            Assert.False(
                FaultBehaviour.TookEffect(other, Nothing, new FaultStateReading(DiskGone: true)),
                $"{other} took effect on the strength of abrupt-disconnect's evidence alone.");
        }
    }

    /// <summary>Only abrupt-disconnect takes the device away, and a device that is there behaves as an ordinary one.</summary>
    [Fact]
    public void OnlyAbruptDisconnectTakesTheDeviceAwayAndItIsAState()
    {
        FaultKind[] taking = [.. Enum.GetValues<FaultKind>().Where(FaultBehaviour.TakesTheDeviceAway)];

        Assert.Equal(new[] { FaultKind.AbruptDisconnect }, taking);
        Assert.False(FaultBehaviour.AcceptsFrequency(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.NeedsAFileSystem(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.AbruptDisconnect));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.AbruptDisconnect));
    }

    /// <summary>Only no-space needs a file system, and it takes no frequency.</summary>
    [Fact]
    public void OnlyNoSpaceNeedsAFileSystemAndItIsAState()
    {
        FaultKind[] needing = [.. Enum.GetValues<FaultKind>().Where(FaultBehaviour.NeedsAFileSystem)];

        Assert.Equal(new[] { FaultKind.NoSpace }, needing);
        Assert.False(FaultBehaviour.AcceptsFrequency(FaultKind.NoSpace));
        Assert.False(FaultBehaviour.RefusesWrites(FaultKind.NoSpace), "The target serves a no-space device as an ordinary one.");
        Assert.False(FaultBehaviour.DelaysOperations(FaultKind.NoSpace));
        Assert.False(FaultBehaviour.WithholdsDurability(FaultKind.NoSpace));
        Assert.False(FaultBehaviour.AltersContentOnRead(FaultKind.NoSpace));
        Assert.False(FaultBehaviour.ReportsMediumProtected(FaultKind.NoSpace));
    }

    /// <summary>The code a full volume delivers is the measured one - 42 calls, one code, catalogue 3k.</summary>
    [Fact]
    public void AFullVolumeDeliversDiskFull() =>
        Assert.Equal(112, FaultBehaviour.DiskFullErrorCode);

    [Fact]
    public void AProtectedMediumDeliversTheCodeThatDescribesIt() =>
        Assert.True(
            FaultBehaviour.MediumProtectedErrorCode == 19,
            "ERROR_WRITE_PROTECT is 19, and it was measured rather than looked up. The "
            + "value here is "
            + FaultBehaviour.MediumProtectedErrorCode
            + ", which no longer matches what the system delivers.");
}
