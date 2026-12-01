using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Devices;

/// <summary>
/// Arms the fault a scenario asks for on a freshly created device and proves, with this
/// tool's own writes, that it reaches the device.
/// </summary>
/// <remarks>
/// 🔴 TWO FAULTS, TWO INSTRUMENTS, AND THE SECOND ONE IS NOT THE FIRST ONE WITH A
/// DIFFERENT NAME. write-error is proven by an operation that FAILS: the same write
/// succeeds before the injection and is refused after it. silent-corruption never
/// fails at anything - the write is accepted, the read completes, no error is
/// delivered - so the only thing left to compare is the content, and comparing it
/// takes a read that reaches the device rather than the system cache (ADR-2).
///
/// What all of them share is the shape of the evidence: ONE ADDRESS, the same operation
/// twice, and the injection as the only difference between the two results. A
/// different address could differ for reasons of its own - past the end, inside a
/// mounted volume - and then the finding would be about geography.
///
/// In the application layer since A4a. Every call goes through the executor it is handed,
/// which is the guarded one, and nothing here knows which adapter is behind it.
/// </remarks>
internal sealed class FaultProofInstruments(INarrator narrator)
{
    /// <summary>
    /// How much this run writes to prove a fault whose evidence is the WAIT.
    /// </summary>
    /// <remarks>
    /// 🔴 SMALL ON PURPOSE, AND THE FULL RANGE WOULD BE A DEFECT RATHER THAN A WASTE.
    /// The refusing fault is proven by writing the whole cleared range, which costs
    /// nothing because the first operation comes back refused. Here every operation is
    /// SERVED, and served late: at the top of the allowed delay a megabyte would be
    /// minutes of the tool waiting on itself, for evidence that one held back operation
    /// already carries in full.
    ///
    /// Four kilobytes is a whole number of logical sectors on every sector size this
    /// product offers - 512, 512e and 4Kn resolve to 512 or 4096 - so the write stays
    /// aligned without asking which one the device has.
    /// </remarks>
    private const int BytesWrittenToProveADelay = 4096;

    /// <summary>
    /// The bytes written before the injection, so that a difference afterwards is
    /// visible rather than inferred.
    /// </summary>
    /// <remarks>
    /// A fixed value, because the run has to be repeatable. Not zero: the range is
    /// zeroed on creation anyway, so writing zeroes would leave "the write landed" and
    /// "the write did nothing" looking identical.
    /// </remarks>
    private const byte ProvingByte = 0x5A;

    /// <summary>
    /// How much this run writes to prove a fault whose evidence is what the medium lacks.
    /// </summary>
    /// <remarks>
    /// One sector's worth on every sector size this product offers, for the reason the
    /// delay proof gives: aligned without asking which size the device has, and enough
    /// - a withheld write is withheld whole, so one sector proves what a megabyte would.
    /// </remarks>
    private const int BytesWrittenToProveWithholding = 4096;

    /// <summary>Arms the fault the scenario asks for and proves it reaches the device.</summary>
    public FaultProof ProveFaultReachesTheDevice(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        DocumentNode? document,
        bool provingWriteSucceeded)
    {
        if (document is null)
        {
            return FaultProof.NothingAsked();
        }

        IReadOnlyList<TimelineStep> timeline = Timeline.Read(document);
        RefusalNarration.TimelineRefusals(narrator, timeline);

        // A scenario that named steps ASKED for something, even when none of them can
        // run here. Treating that as "no fault requested" is what let a refused run
        // exit 0.
        bool anyAsked = timeline.Count > 0;

        TimelineStep? carriable = timeline.FirstOrDefault(step => step.IsCarriable);
        if (carriable is null)
        {
            return anyAsked
                ? FaultProof.AskedAndFailed(timeline[0].FaultName)
                : FaultProof.NothingAsked();
        }

        // 🔴 THIS COMMAND CAN ONLY PROVE A FAULT ARMED FROM THE START, AND SAYS SO RATHER
        // THAN PROVING NOTHING QUIETLY. Its evidence comes from writes IT performs - a few
        // kilobytes, enough to make a device refuse, delay or lie - and a step keyed to a
        // threshold measured in megabytes will never be reached by them. Nothing is broken
        // in either the fault or the scenario: this instrument cannot see that step, and
        // `vpl run` with a real application is where it fires.
        //
        // ⚠️ THE ALTERNATIVE WAS ARMING IT ANYWAY AND IT IS THE WORSE ONE. The device
        // would become faulty at a moment the scenario did not choose, the proof would
        // succeed, and the report would carry a fault name beside evidence from an
        // experiment nobody described.
        if (carriable.Trigger is { IsAtStart: false })
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.FaultWaitsForAThresholdThisCommandCannotReach,
                carriable.FaultName ?? "-"));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 THE SAME SHAPE AS THE TURN AWAY ABOVE, AND FOR A REASON OF THE SAME KIND.
        // This command proves a fault with a HANDFUL of its own writes - four kilobytes
        // for a delay, one refused operation for a refusal. A fault asked to strike one
        // operation in five may legitimately spare every one of them, and the report
        // would then say the fault was asked for and not proven: a sentence that sends
        // the reader to look for a broken mechanism instead of at their own file.
        //
        // ⚠️ IT IS NOT FLAKINESS, WHICH IS WHY REFUSING IS RIGHT RATHER THAN RETRYING.
        // The draw is a function of the seed and the operation index, so the same
        // scenario misses in exactly the same way every time. A run that always reports a
        // working fault as unproven is worse than one that sometimes does, because
        // nobody ever sees it work.
        //
        // The condition for this refusal to go: a proof that performs enough operations
        // for a strike to be certain, or one that reads the candidate and struck counts
        // the device already keeps. `vpl run` with a real application needs neither,
        // because the application supplies the operations.
        if (!carriable.Frequency.IsAlways)
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.FaultStrikesTooRarelyForThisCommand,
                carriable.FaultName ?? "-"));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 BEFORE THE WRITABLE RANGE IS ASKED FOR, BECAUSE THIS PROOF NEEDS NONE - ADR-65 point 8.
        // no-space lives in the file system, so its device is always formatted and has no cleared
        // range, and a raw write of ours would land whatever the volume believes. Its evidence is
        // the system's account of the volume once the ballast stands.
        if (carriable.Kind == FaultKind.NoSpace)
        {
            return ProveByFreeSpace(guarded, target, carriable);
        }

        // Nothing to write into means nothing to prove with. A formatted device has no
        // cleared range - the volume covers it and Windows refuses raw writes there -
        // so the honest answer is that this device cannot carry the proof, not that the
        // fault failed.
        var ranges = DeviceLayout.RangesToClearAfterPartitioning(
            properties.SizeBytes!.Value, properties.WillCarryAFileSystem);

        // 🔴 TWO CAUSES, TWO SENTENCES, SPLIT 2026-09-06 BY OBS-49. Until then both arms
        // printed one message that explained the second cause only. A run that stopped
        // because the clearing write had failed was told its device has a file system -
        // and the scenario written to prove faults deliberately has none, so the reader
        // was sent to look at the one thing that was certainly not the problem. The
        // sentence was true and it was about the wrong run.
        if (!provingWriteSucceeded)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.FaultNeedsAProvenWritableRange));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        if (ranges.Count == 0)
        {
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.FaultCannotBeProvenHere));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 FOUR SHAPES OF EVIDENCE NOW, AND THE SWITCH NAMES THE FAULT RATHER THAN
        // ASKING A PREDICATE. It is a decision about which INSTRUMENT to reach for, not
        // about what the device does, and the core has no business owning that - the
        // asymmetry is deliberate and the opposite of FaultBehaviour, where naming the
        // fault at the call site is what this project keeps paying for.
        //
        // ⚠️ THE DEFAULT ARM IS THE REFUSING ONE, so a fault added to the enum without a
        // line here is proven by a write that has to fail. That fails SAFE: a fault whose
        // write succeeds reports "not injected" and earns code 12, which under claims.
        // The other default would claim a proof nobody produced.
        return carriable.Kind switch
        {
            FaultKind.SilentCorruption => ProveByContent(guarded, target, properties, carriable),
            FaultKind.Latency => ProveByDelay(guarded, target, ranges[0], carriable),
            FaultKind.UnflushedWriteCache => ProveByWithholding(guarded, target, ranges[0], carriable),
            _ => ProveByRefusedWrite(guarded, target, ranges[0], carriable),
        };
    }

    /// <summary>Proves a fault whose evidence is an operation the device holds back.</summary>
    /// <remarks>
    /// ⚠️ THE WRITE HAS TO SUCCEED HERE, which is the reverse of ProveByRefusedWrite and
    /// the reason this is a separate method rather than a flag on that one. latency
    /// refuses nothing, so a failed write means something else went wrong and the run
    /// has learned nothing about the fault.
    /// </remarks>
    private FaultProof ProveByDelay(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 A DIFFERENCE, NOT A TOTAL. Everything before this point already drove the
        // device - clearing the layout, creating a file system, assigning a letter - and
        // the fault was armed only just now, so the counter cannot have moved yet. It
        // reads as a total today and would stop reading as one the moment a fault is
        // armed earlier, which is exactly what the timeline this version refuses will do.
        long before = guarded.DelayedOperations;

        WriteOutcome afterInjection =
            guarded.Write(target, range.Offset, new byte[BytesWrittenToProveADelay]);

        if (!afterInjection.Succeeded)
        {
            // A write this fault should have served came back failed, so whatever
            // happened, it was not this fault taking effect. Reported as asked and not
            // proven rather than as proven, which is the under claiming direction.
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        return FaultProof.FromDelayedOperations(
            carriable.FaultName, guarded.DelayedOperations - before);
    }

    /// <summary>Arms one fault, before anything is written, as a schedule of one entry.</summary>
    /// <remarks>
    /// 🔴 THE SIMPLEST SCHEDULE THERE IS, AND THE ONLY ONE THIS COMMAND BUILDS. Everything
    /// this command proves it proves with its own writes, so a step waiting for a
    /// threshold is turned away above rather than reaching here - which is why a threshold
    /// of zero is the only value that can appear.
    /// </remarks>
    private static InjectOutcome ArmAtStart(
        IDeviceExecutor guarded, DeviceId target, TimelineStep carriable) =>
        guarded.ArmSchedule(
            target,
            FaultSchedule.Of([new FaultScheduleEntry(0, carriable.Kind, carriable.Parameters)]));

    /// <summary>Proves a fault whose evidence is the free space left on the volume.</summary>
    /// <remarks>
    /// Arming does the work: the executor lays the ballast and reads the free space back before
    /// it answers, and a read back that does not show the volume as full as asked leaves the
    /// fault unarmed. So what is left here is to take that number as the proof - with no write
    /// of ours before it, unlike every other instrument, because none could show anything.
    /// </remarks>
    private FaultProof ProveByFreeSpace(IDeviceExecutor guarded, DeviceId target, TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        return FaultProof.FromFreeSpace(carriable.FaultName, guarded.FaultFreeBytes);
    }

    /// <summary>Proves a fault whose evidence is an operation the device refuses.</summary>
    private FaultProof ProveByRefusedWrite(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // The count is read on both sides of the one write, so the proof can ask whether THIS
        // write raised it - B06. A failure without our fault's trace proves nothing.
        long refusedBefore = guarded.RefusedOperations;
        WriteOutcome afterInjection = guarded.Write(target, range.Offset, new byte[range.Length]);

        return FaultProof.FromRefusedWrite(
            carriable.FaultName,
            carriable.Kind,
            afterInjection.Succeeded,
            afterInjection.DeliveredErrorCode,
            refusedBefore,
            guarded.RefusedOperations,
            guarded.MediumReportedProtected,
            range.Offset,
            range.Length);
    }

    /// <summary>Proves a fault whose evidence is the content the device returns.</summary>
    /// <remarks>
    /// 🔴 FOUR STEPS AND NONE OF THEM IS OPTIONAL. Write a known pattern; read it back
    /// BEFORE arming anything and require it to match; arm; read the same address again
    /// and require it to differ.
    ///
    /// The third step is the one a reader will want to drop as redundant. It is the
    /// positive control: without it, "the bytes came back different" is equally
    /// consistent with the write never having landed and with the read being broken -
    /// and both of those would be reported as a working fault injection.
    /// </remarks>
    private FaultProof ProveByContent(
        IDeviceExecutor guarded,
        DeviceId target,
        DeviceProperties properties,
        TimelineStep carriable)
    {
        // From the core, and the same call the executor makes when it arms the fault.
        // Two derivations of one decision rather than two decisions - if this drifted
        // from that one, the proof would read an address the fault never touches and
        // report a working injection as dead.
        if (DeviceLayout.SilentCorruptionRange(
                properties.SizeBytes!.Value,
                properties.SectorSize!.Value.LogicalBytes()) is not { } where)
        {
            // 🔴 A THIRD CAUSE, AND IT WAS WEARING THE SAME SENTENCE AS THE OTHER TWO
            // until 2026-09-06. This arm is reached by a device too small to hold one
            // whole sector, which has nothing to do with a file system covering the
            // medium - and that was the only cause the shared sentence named.
            narrator.Say(NarratorLine.Of(ApplicationMessageKeys.FaultHasNoWholeSectorToAlter));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        var pattern = new byte[where.Length];
        Array.Fill(pattern, ProvingByte);

        WriteOutcome placed = guarded.Write(target, where.Offset, pattern);
        if (!placed.Succeeded)
        {
            narrator.Say(NarratorLine.Of(placed.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        // 🔴 POSITIVE CONTROL, BEFORE ANYTHING IS ARMED. A disagreement here is our
        // instrument failing, not the device, and the two must not end in the same
        // report - so this earns not evaluable rather than "the fault did not bite".
        ReadOutcome control = guarded.Read(target, where.Offset, pattern.Length);
        if (!control.Succeeded || !control.Bytes.Span.SequenceEqual(pattern))
        {
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.FaultControlReadDisagrees, carriable.FaultName ?? "-"));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: false,
                Provoked: false,
                RefusedOperations: 0,
                control.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length,
                ProofEvidence.Content);
        }

        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        ReadOutcome after = guarded.Read(target, where.Offset, pattern.Length);
        if (!after.Succeeded)
        {
            // Armed, and then the verifying read did not happen. Not evaluable: the
            // device was never asked the question this proof rests on.
            narrator.Say(NarratorLine.Of(after.MessageKey ?? string.Empty));

            return new FaultProof(
                carriable.FaultName,
                AnyFaultRequested: true,
                Armed: true,
                Provoked: false,
                RefusedOperations: 0,
                after.DeliveredErrorCode,
                ReadPath.Missing,
                DifferingBytes: 0,
                where.Offset,
                where.Length,
                ProofEvidence.Content);
        }

        return FaultProof.FromContentComparison(
            carriable.FaultName, pattern, after.Bytes, after.Path, where.Offset);
    }

    /// <summary>Proves a fault whose evidence is bytes the medium lacks, in two halves.</summary>
    /// <remarks>
    /// 🔴 FIVE STEPS AND THE ORDER IS THE PROOF. Arm; write a known pattern; read the
    /// same address around the system cache and require the medium NOT to have it -
    /// the write was withheld; send a flush request; read again and require the medium
    /// to have it now - the flush committed. The two halves are two claims and a device
    /// that passes only the first swallows data whatever the application does, which is
    /// the probe of 2026-08-17 and not the catalogue's fault.
    ///
    /// ⚠️ THE RANGE WAS ZEROED BY THIS RUN, AND THAT IS THE POSITIVE CONTROL. ClearLayout
    /// wrote zeroes here and the caller proved that write landed; a first read coming
    /// back as the pattern therefore means the write went straight to the medium, and a
    /// first read coming back as anything but zeroes or the pattern means the instrument
    /// is reading somewhere else. Both are reported as what they are rather than as a
    /// fault that did or did not bite.
    ///
    /// The counters are read AFTER the second read and before the caller releases, for
    /// the reason every counter here is: after the release they answer zero.
    /// </remarks>
    private FaultProof ProveByWithholding(
        IDeviceExecutor guarded,
        DeviceId target,
        (long Offset, long Length) range,
        TimelineStep carriable)
    {
        InjectOutcome injected = ArmAtStart(guarded, target, carriable);
        if (!injected.Armed)
        {
            narrator.Say(NarratorLine.Of(injected.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        int length = (int)Math.Min(BytesWrittenToProveWithholding, range.Length);
        var pattern = new byte[length];
        Array.Fill(pattern, ProvingByte);

        WriteOutcome placed = guarded.Write(target, range.Offset, pattern);
        if (!placed.Succeeded)
        {
            // This fault refuses nothing, so a failed write is something else going
            // wrong and the run has learned nothing about the fault. Under claiming.
            narrator.Say(NarratorLine.Of(placed.MessageKey ?? string.Empty));
            return FaultProof.AskedAndFailed(carriable.FaultName);
        }

        ReadOutcome held = guarded.Read(target, range.Offset, length);
        if (!held.Succeeded)
        {
            narrator.Say(NarratorLine.Of(held.MessageKey ?? string.Empty));
            return NotEvaluableLossProof(carriable.FaultName, held.DeliveredErrorCode, range.Offset, length);
        }

        FlushOutcome flushed = guarded.Flush(target);
        if (!flushed.Succeeded)
        {
            // The first half stands - the read above already said whether the bytes
            // were withheld - and the second could not be taken. Reported as the
            // proof it is: withheld with no flush delivered earns the sentence about a
            // flush that did not commit, and never the one about a working fault.
            narrator.Say(NarratorLine.Of(flushed.MessageKey ?? string.Empty));
        }

        ReadOutcome committed = guarded.Read(target, range.Offset, length);
        if (!committed.Succeeded)
        {
            narrator.Say(NarratorLine.Of(committed.MessageKey ?? string.Empty));
            return NotEvaluableLossProof(carriable.FaultName, committed.DeliveredErrorCode, range.Offset, length);
        }

        return FaultProof.FromWithheldWrite(
            carriable.FaultName,
            pattern,
            held.Bytes,
            committed.Bytes,
            committed.Path,
            range.Offset,
            guarded.UnflushedBytes,
            guarded.FlushedBytes,
            guarded.FlushRequests);
    }

    /// <summary>A loss proof whose verifying read never happened: armed, not evaluable.</summary>
    private static FaultProof NotEvaluableLossProof(string? faultName, int errorCode, long offset, long length) =>
        new(
            faultName,
            AnyFaultRequested: true,
            Armed: true,
            Provoked: false,
            RefusedOperations: 0,
            errorCode,
            ReadPath.Missing,
            DifferingBytes: 0,
            offset,
            length,
            ProofEvidence.Loss);
}
