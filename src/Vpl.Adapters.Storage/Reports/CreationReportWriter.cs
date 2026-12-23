using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using static Vpl.Adapters.Storage.Reports.ReportJson;

namespace Vpl.Adapters.Storage.Reports;

/// <summary>Writes the machine report of `vpl device create`.</summary>
/// <remarks>
/// Here since A4a, from the command line, and nothing in the output moved - architecture 1d.
/// </remarks>
public static class CreationReportWriter
{
    public static void WriteCreateReport(TextWriter output, CreationReport report)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(report);

        CreateOutcome created = report.Created;
        WriteOutcome cleared = report.Cleared;
        ReleaseOutcome released = report.Released;
        ObservedLayout observed = report.Observed;
        FaultProof proof = report.Proof;

        // Hand written for the same reason the other two reports are: the output
        // format is a public contract with its own schema version and it does not
        // exist yet.
        output.WriteLine("{");
        output.WriteLine($"  \"deviceId\": {Quoted(created.Device.Value)},");
        output.WriteLine($"  \"created\": {Lower(created.Succeeded)},");
        output.WriteLine($"  \"layoutCleared\": {Lower(cleared.Succeeded)},");

        // 🔴 THE FIELD THAT TURNS THE LINE ABOVE FROM A VERDICT INTO A FINDING, added
        // 2026-09-06 by OBS-49. The clearing write is what every proof on this path
        // rests on, and until now its failure was reported as a bare false. The code was
        // computed by the executor, carried on WriteOutcome, and dropped here.
        //
        // ⚠️ ZERO IS NOT "NO ERROR" ON A FAILED CLEAR, and the two cases are worth
        // telling apart. A cleared layout reports zero because nothing was delivered. A
        // clear that failed reports zero only when this tool's own guard refused the
        // write before it reached the system, so the reason belongs to us rather than to
        // Windows. Read it next to layoutCleared, never on its own.
        //
        // 🔴 NOT THE SAME FIELD AS faultDeliveredErrorCode five lines down, and the
        // difference is the whole point of carrying both. That one is EVIDENCE: a
        // non-zero there means the injected fault reached the device and the experiment
        // worked. This one is the opposite polarity: a non-zero here means the
        // experiment was never set up and the run proves nothing.
        output.WriteLine($"  \"layoutClearErrorCode\": {cleared.DeliveredErrorCode},");

        // 🔴 THE LAYOUT AS THE SYSTEM SEES IT, never as it was planned. The plan already
        // has a home in the preview report, where nothing has been built yet and stating
        // the intention is the whole job. Here the device exists, so repeating the
        // intention would be the report agreeing with itself.
        //
        // These four fields exist because their absence was measured. For a fortnight the
        // boot signature sat at the end of sector zero, which is offset 510 on a 512 byte
        // device and 4094 on a 4Kn one, and Windows reads 510. No 4Kn device carried the
        // layout that was written, and every report of one looked perfect: created,
        // cleared, lettered, exit code zero. An invalid table is loud on a fixed disk,
        // which shows as raw, and silent on a removable one, which is handed back as a
        // single volume spanning the medium. Removable is what this product is about.
        //
        // layoutAdopted has THREE values. Null is not decoration: it means the system
        // could not be asked, which is a statement about this tool rather than about the
        // device, and reporting that as false would blame the wrong thing.
        output.WriteLine($"  \"observedPartitionStyle\": {Quoted(observed.Style)},");
        output.WriteLine($"  \"observedPartitionOffset\": {Number(observed.PartitionOffset)},");
        output.WriteLine($"  \"observedPartitionSize\": {Number(observed.PartitionSize)},");
        output.WriteLine($"  \"layoutAdopted\": {Flag(report.LayoutAdopted)},");

        // 🔴 READ FROM THE VOLUME, never echoed from the request. FAT12 and FAT16 share
        // one name in the format API and the width is chosen by volume size, so a
        // report repeating what was asked for would state the wrong thing on exactly
        // the runs where it matters.
        output.WriteLine($"  \"fileSystem\": {Quoted(report.CreatedFileSystem)},");

        // 🔴 READ FROM THE PARTITION, never echoed from the request - the same rule as
        // the line above and for a sharper reason. With "auto" nobody knows the answer
        // in advance, and with a named letter the assignment can have failed. This is
        // the field an application is pointed at, so a value repeated from the request
        // would be wrong on exactly the runs that matter.
        output.WriteLine($"  \"driveLetter\": {Quoted(report.AssignedDriveLetter?.ToString())},");

        // Proof the write LANDED rather than proof the call returned. Those are two
        // different claims and this project has already paid for confusing them.
        output.WriteLine($"  \"highestSectorWritten\": {report.HighestSectorWritten},");
        output.WriteLine($"  \"leftoversFound\": {created.LeftoverMessageKeys.Count},");

        // 🔴 Taken from the outcome, never written as a constant. This line said "true"
        // unconditionally in the first version, and the first live run printed it while
        // the device was still attached. A field that is always true reports nothing
        // and reads like proof.
        output.WriteLine($"  \"released\": {Lower(released.Succeeded)},");
        output.WriteLine($"  \"residue\": {released.ResidueMessageKeys.Count},");

        // 🔴 THREE SEPARATE FIELDS BECAUSE THEY ARE THREE SEPARATE CLAIMS, and one
        // boolean covering all of them would be the report this project keeps warning
        // about: asked is not armed, and armed is not proven. A run can arm a fault the
        // device then ignores, and that run has to look different from one where the
        // fault bit.
        output.WriteLine($"  \"faultRequested\": {Quoted(proof.FaultName)},");
        output.WriteLine($"  \"faultArmed\": {Lower(proof.Armed)},");
        output.WriteLine($"  \"faultRefusedOperations\": {proof.RefusedOperations},");

        // 🔴 THE FIELD THAT KEEPS THE ONE ABOVE FROM READING AS A CONTRADICTION. A
        // write-protect run that was PROVEN prints zero refusals, and it is not a
        // mistake: Windows turns the write away before any command reaches the device,
        // so the target has nothing to count. Measured on the test machine 2026-09-06 -
        // faultArmed true, faultRefusedOperations 0, faultDeliveredErrorCode 19. Without
        // this line a reader has the zero and nothing to read it against.
        output.WriteLine(
            $"  \"mediumReportedProtected\": {Lower(report.FaultState.MediumReadOnly)},");

        // 🔴 THE EVIDENCE FOR no-space, ON BOTH REPORTS IN ONE BREATH - ADR-65 point 7, and for
        // the reason the next comment tells: a field living on one of the two goes missing from
        // the other for weeks. Placed where the run report has it. Null unless no-space was
        // armed, because zero is a reading.
        output.WriteLine(
            $"  \"faultFreeBytes\": {report.FaultState.FreeBytes?.ToString(CultureInfo.InvariantCulture) ?? "null"},");

        // The evidence for abrupt-disconnect, on both reports for the reason above - ADR-76.
        output.WriteLine($"  \"deviceReportedGone\": {Lower(report.FaultState.DiskGone)},");

        // 🔴 THE NEIGHBOUR THE LINE ABOVE CANNOT BE READ WITHOUT, and it was missing from
        // THIS report while standing on the run report all along. The glossary entry for
        // mediumReportedProtected names this field as the one separating its two cases -
        // a medium held read only that nothing ever wrote to, and one that was written to
        // and held - and the repairs for those two point in opposite directions. Placed
        // beside it here in the same order as on the run path, so that one habit of
        // reading serves both reports.
        output.WriteLine($"  \"deviceServedOperations\": {report.ServedOperations},");

        // 🔴 THE EVIDENCE FOR latency, ADDED HERE IN THE SAME BREATH AS ON THE RUN
        // REPORT, because a field living on one of the two is how deviceServedOperations
        // came to be missing from this one for weeks. It counts operations the medium
        // held back: zero beside a fault named latency says the arming did not take, and
        // it is the only counter that moves for this fault.
        output.WriteLine($"  \"faultDelayedOperations\": {report.DelayedOperations},");

        // 🔴 THE EVIDENCE FOR unflushed-write-cache, ON BOTH REPORTS IN THE SAME EDIT,
        // for the reason the line above gives. Here they come from the proof, which read
        // the counters before the release: what the device withheld from the proving
        // write, what the flush request this command sent brought to the medium, and that
        // it sent one.
        output.WriteLine($"  \"faultUnflushedBytes\": {proof.UnflushedBytes},");
        output.WriteLine($"  \"faultFlushedBytes\": {proof.FlushedBytes},");
        output.WriteLine($"  \"faultFlushRequests\": {proof.FlushRequests},");

        // 🔴 NO faultFrequencyCandidates HERE, AND THE ABSENCE IS THE DECISION RATHER
        // THAN AN OVERSIGHT - which has to be written down, because this project already
        // paid for a field that lived on one report and not the other. The run report
        // carries that pair. This command does not, because it REFUSES a step carrying a
        // frequency before arming anything. The counters could therefore only ever print
        // zero here, and a field that can only print zero is OBS-62 in a new place: a
        // number that looks like a measurement and is a structural constant.
        //
        // ⚠️ WHAT WOULD PUT THEM HERE: this command learning to prove a thinned out fault,
        // which needs it to perform enough operations for a strike to be certain. The
        // refusal above names the same condition from the other end.

        // 🔴 THE ONLY NUMBER THAT EXPLAINS A STEP WHICH DID NOT FIRE. "The threshold was
        // not reached" says nothing without how far the writing actually got - and on exFAT
        // the medium takes 17408 bytes more per file than the application asked for.
        output.WriteLine($"  \"deviceBytesWritten\": {report.MediumBytesWritten},");

        // 🔴 WHERE EACH SWITCH LANDED - ADR-51, and on both reports in the same edit. The
        // number beside it says how far the writing got in total. This says how far it had
        // got when each step took hold, which is the only place the cost of a switch armed
        // off the serving path can be seen.
        output.WriteLine($"  \"faultFiredAtBytes\": {FiredAt(report.FiredAtBytes)},");

        // 🔴 THE SEED, ON BOTH REPORTS IN THE SAME EDIT - ADR-52. The format makes it
        // mandatory even where nothing is random, and this is the only place a reader
        // holding a report rather than the file can find it.
        output.WriteLine($"  \"scenarioSeed\": {report.Meta?.Seed.ToString(null as IFormatProvider) ?? "null"},");

        // The code the system ACTUALLY delivered. Asking for a specific one was removed
        // from the scenario format because the storage stack collapses sense data, but
        // removing the ability to order a code never removed the duty to report the one
        // that arrived.
        output.WriteLine($"  \"faultDeliveredErrorCode\": {proof.DeliveredErrorCode},");

        // 🔴 WHERE, ALWAYS. ADR-29 chose a default range for silent-corruption because
        // the format has no sectorRange yet, and a stand in that the report does not
        // name would read as a scope somebody chose. The verdict rule that will judge
        // this fault is required to carry the offset and length of the corruption.
        output.WriteLine($"  \"faultRangeOffset\": {proof.ProofOffset},");
        output.WriteLine($"  \"faultRangeLength\": {proof.ProofLength},");
        output.WriteLine($"  \"faultDifferingBytes\": {proof.DifferingBytes},");

        // 🔴 THE ROUTE TRAVELS WITH THE FINDING (architecture 5b). The same content read
        // two ways gave 0 differing bytes and 8, so a report stating the count without
        // stating how it was taken hands the reader a number it cannot weigh.
        output.WriteLine($"  \"faultReadPath\": {Quoted(WireName(proof.ProofReadPath))}");
        output.WriteLine("}");
    }

    /// <summary>The name a read path goes by in the machine report.</summary>
    /// <remarks>
    /// Written out rather than taken from the enum. These are keys of a public contract
    /// and renaming a C# member is not supposed to be able to break somebody's pipeline.
    /// </remarks>
    private static string WireName(ReadPath path) => path switch
    {
        ReadPath.NotNeeded => "not-needed",
        ReadPath.Missing => "missing",
        ReadPath.SystemBuffered => "system-buffered",
        ReadPath.DeviceDirect => "device-direct",
        _ => "unknown",
    };
}
