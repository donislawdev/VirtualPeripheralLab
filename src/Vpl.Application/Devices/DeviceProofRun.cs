using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Runs;
using Vpl.Core.Scenarios;

namespace Vpl.Application.Devices;

/// <summary>
/// Creates the device a scenario describes, proves the scenario's fault reaches it, and
/// releases it - the use case behind `vpl device create`.
/// </summary>
/// <remarks>
/// The first command in this product that changes anything outside its own
/// process, so what it does and does NOT do is written out rather than inferred.
///
/// IT WRITES TO THE DEVICE IT CREATES, and that is not optional. Measured: a
/// device that has never been written to appears to Windows as an MBR disk with a
/// partition on it, and only a write clears that. Since 2026-08-23 the device is
/// left with a partition table and, when the scenario names one, a file system -
/// so it is no longer empty of structure either.
///
/// The initialising write goes through the SAME GUARD as any other write rather
/// than happening inside the adapter. Our own bytes are on the same path as
/// everybody else's, so inviolable rule 17 covers the one write that would
/// otherwise be invisible to it.
///
/// It releases what it created before returning. A command that left a device
/// attached would leave one behind on every failure, and this command has no
/// scenario run to hand it to.
///
/// In the application layer since A4a, from the command line, with the same order of every
/// call and every sentence - architecture 1d.
/// </remarks>
public sealed class DeviceProofRun
{
    private readonly INarrator narrator;
    private readonly RunInterruption interruption;
    private readonly Func<ExecutorHandle> executors;
    private readonly FaultProofInstruments instruments;
    private readonly IRunLock runLock;

    public DeviceProofRun(
        INarrator narrator, RunInterruption interruption, Func<ExecutorHandle> executors, IRunLock runLock)
    {
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(interruption);
        ArgumentNullException.ThrowIfNull(executors);
        ArgumentNullException.ThrowIfNull(runLock);

        this.narrator = narrator;
        this.interruption = interruption;
        this.executors = executors;
        this.runLock = runLock;
        this.instruments = new FaultProofInstruments(narrator);
    }

    /// <summary>Creates, proves and releases. Returns the code the command ends with.</summary>
    /// <param name="publishReport">
    /// Called once, at the moment the report is complete and before the sentences that
    /// follow it - the order a person watching a terminal has always seen. Not called when
    /// the command ends before a device exists.
    /// </param>
    public ExitCode Execute(
        DeviceProperties device,
        DocumentNode? document,
        ScenarioMeta? meta,
        Action<CreationReport> publishReport)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(publishReport);

        // Refused before anything is started, and it names every missing property at
        // once rather than one per run.
        if (device.MissingForCreation.Count > 0)
        {
            narrator.Say(NarratorLine.Of(
                DeviceRefusalKeys.PropertiesMissingForCreation,
                string.Join(", ", device.MissingForCreation)));
            return ExitCode.Data;
        }

        // 🔴 REFUSED ONCE A REQUEST TO END HAS ARRIVED - ADR-57. The handler decided there
        // was nothing to undo and is ending the process, so starting to create something
        // now would race it with a device half made.
        if (!interruption.TryEnter(RunPhase.CreatingDevice))
        {
            return interruption.ExitCode.GetValueOrDefault(ExitCode.Interrupted);
        }

        // 🔴 THE RUN LOCK, BEFORE ANYTHING IS BUILT - ADR-67 point 4, the same as a scenario run.
        // Declared before the executor's lifetime, so it is let go of last - after the release.
        RunLockTaking taking = runLock.TryTake();

        if (taking.Hold is not { } lockHeld)
        {
            RunLockRefusal.Say(narrator, taking);
            return ExitCodePrecedence.WithInterruption(ExitCode.Runtime, interruption.ExitCode);
        }

        using IDisposable runLockHeld = lockHeld;

        var runId = new RunId(Guid.NewGuid());
        ExecutorHandle handle = executors();
        using IDisposable lifetime = handle.Lifetime;

        // 🔴 THE RELEASE IS REGISTERED INSIDE THE CREATION, the moment the executor answers -
        // OBS-108, the same as a scenario run.
        CreateOutcome created;
        GuardedDeviceExecutor? guarded = null;
        SingleRelease? release = null;

        using (LastResort.CreationUnderWay(() => interruption.Request(InterruptionSource.System)))
        {
            created = handle.Executor.Create(device);

            if (created.Succeeded)
            {
                // The claim is minted HERE, from what the system reported, and the guard is
                // built around it. Everything below this line is checked against it.
                var claim = new DeviceClaim(runId, created.Device);
                guarded = new GuardedDeviceExecutor(handle.Executor, runId, [claim]);

                // 🔴 FROM HERE THE DEVICE EXISTS, AND IT IS RELEASED ON EVERY WAY OUT - W11. The
                // ordinary path releases inside ProveAndRelease. An exception releases in the
                // `finally` before the entry point reports it. A failure on another thread releases
                // through the last resort. All three go through one SingleRelease, so whichever
                // comes second waits for the first and nothing is torn down twice.
                GuardedDeviceExecutor holding = guarded;
                release = new SingleRelease(() => holding.Release(created.Device));
                SingleRelease single = release;
                LastResort.Register(() => DeviceRelease.SentencesAbout(single, narrator));
            }
        }

        CreationNarration.Leftovers(created, handle.Readings, narrator);

        if (guarded is null || release is null)
        {
            narrator.Say(NarratorLine.Of(
                created.MessageKey ?? string.Empty,
                string.Join(", ", device.MissingForCreation)));

            CreationNarration.EvidenceOfAFailedCreation(handle.Readings, narrator);
            return ExitCodePrecedence.WithInterruption(created.ExitCode, interruption.ExitCode);
        }

        try
        {
            ExitCode ending = ProveAndRelease(
                handle.Readings, guarded, created, device, document, meta, release, publishReport);
            return ExitCodePrecedence.WithInterruption(ending, interruption.ExitCode);
        }
        finally
        {
            DeviceRelease.ReleaseIfStillHeld(release, interruption, narrator);
        }
    }

    /// <summary>
    /// Proves a fault reaches the device this command made, then releases it.
    /// </summary>
    /// <remarks>
    /// Split off so that the lifetime around it - the single release and the `finally` -
    /// reads as one screen rather than wrapping two hundred lines in a block.
    /// </remarks>
    private ExitCode ProveAndRelease(
        IDeviceReadings readings,
        GuardedDeviceExecutor guarded,
        CreateOutcome created,
        DeviceProperties device,
        DocumentNode? document,
        ScenarioMeta? meta,
        SingleRelease release,
        Action<CreationReport> publishReport)
    {
        // ⚠️ ENTERED EVEN WHEN A REQUEST ARRIVED DURING CREATION, and deliberately. This
        // command has no application to end and holds the device for a few seconds of its
        // own writes, so the proof is allowed to finish and the report shows a whole proof
        // rather than a hole. The request still decides the code and refuses nothing else.
        _ = interruption.TryEnter(RunPhase.HoldingDevice);

        WriteOutcome cleared = LayoutClearing.ClearLayout(guarded, created.Device, device);

        // 🔴 THE FAULT GOES IN AFTER THE PROVING WRITE, and the order IS the evidence.
        // The write above had to succeed; the identical write below has to fail. One
        // address, one operation, two results, and the only thing that changed between
        // them is the injection - so a failure here has no other explanation available.
        //
        // Without the first write, "the write failed" would also be consistent with a
        // device that never came up properly. Positive control before negative control.
        FaultProof proof = instruments.ProveFaultReachesTheDevice(
            guarded, created.Device, device, document, cleared.Succeeded);

        // 🔴 READ BEFORE THE RELEASE, and the order is the whole point. Releasing tears
        // the backing store down, after which this number reads as -1 - which means
        // "nothing was ever written". The one field in the report whose job is to prove
        // the write LANDED would have said the opposite of the truth on every
        // successful run.
        long highestSectorWritten = readings.HighestSectorWritten;

        // Read before the release for the same reason as the line above: releasing
        // tears the device down, and afterwards there is no volume left to ask.
        string? createdFileSystem = readings.CreatedFileSystem;

        // Read before the release for the same reason as the two above: the release
        // tears the partition down and the letter goes with it, so afterwards this
        // answers "no letter" for a device that had one all run.
        char? assignedLetter = readings.AssignedDriveLetter;

        // Not read from the system here, unlike the three above. The executor measured the
        // layout once, while the device was up, and holds that measurement - so the note it
        // may have attached and the fields below are two views of the same reading rather
        // than two readings that could disagree.
        ObservedLayout observed = readings.ObservedLayout;
        bool? layoutAdopted = readings.LayoutAdopted(device);

        // Read before the release like the three above, and for the sharpest version of
        // the same reason: a released device is no longer a disk anything can be asked
        // about, so this would answer false for a medium that was protected all run.
        bool mediumProtected = guarded.MediumReportedProtected;

        // Read before the release for the same reason, and it is the counter the field
        // above cannot do without. The glossary entry for mediumReportedProtected names
        // this as the neighbour that separates its two cases, and until now that
        // neighbour existed on the run report only - so on the one report where the
        // protection is proven, the number telling a protected medium apart from an
        // untouched one was missing.
        long servedOperations = guarded.ServedOperations;

        // Read before the release like every counter beside it. A delay armed on a
        // device nobody drove has held nothing back, and that has to stay legible next
        // to a run where it held plenty.
        long delayedOperations = guarded.DelayedOperations;

        // 🔴 READ BEFORE THE RELEASE, LIKE EVERY COUNTER ABOVE IT - AND UNTIL P6c-2 THIS
        // ONE WAS NOT. It was passed inline to the report below, which happens after the
        // release, and the release tears the target down: the executor answers this from
        // a target it has just dropped, so the field could only ever print zero. The
        // comment three lines up said counters are read before the release while the
        // argument list broke that rule on the same screen. OBS-62.
        long mediumBytesWritten = guarded.MediumBytesWritten;

        // The per switch counts travel the same way and would have arrived empty for the
        // same reason. Read here rather than in the call, which is where the mistake fits.
        IReadOnlyList<long> firedAt = guarded.FaultFiredAtBytes;

        // What stopped a switch that owed a system call. This path writes to the medium
        // itself, so a threshold armed switch can fire and fail here just as it can under
        // an application - and a report that carried the failure on only one of the two
        // commands is the shape ADR-43 had to repair once already.
        string? deferredProblem = guarded.DeferredArmingProblem;

        // The evidence for no-space, read here with everything else - ADR-65 point 8. The
        // executor keeps it after the teardown gives the ballast back, but reading it beside
        // the other numbers keeps the report one moment rather than two.
        long? faultFreeBytes = guarded.FaultFreeBytes;

        _ = interruption.TryEnter(RunPhase.ReleasingDevice);
        ReleaseOutcome released = release.Release();

        publishReport(new CreationReport(
            created, cleared, released, highestSectorWritten, createdFileSystem, assignedLetter,
            observed, layoutAdopted, proof, mediumProtected, servedOperations,
            delayedOperations, mediumBytesWritten, firedAt, meta)
        {
            FaultFreeBytes = faultFreeBytes,
        });

        if (deferredProblem is not null)
        {
            narrator.Say(NarratorLine.Of(deferredProblem));
        }

        foreach (string residue in released.ResidueMessageKeys)
        {
            narrator.Say(NarratorLine.Of(residue));
        }

        // Evidence after the sentence: a release that threw names itself in the residue
        // above, and this is the part only the exception knows.
        if (release.FailureDetail.Length > 0)
        {
            narrator.Say(NarratorLine.Verbatim(release.FailureDetail));
        }

        if (!cleared.Succeeded)
        {
            // The specific reason first, because it is the one that can name a guard
            // refusal rather than an input output failure.
            narrator.Say(NarratorLine.Of(cleared.MessageKey ?? string.Empty));

            // 🔴 THEN THE NUMBER, WHICH WAS MEASURED AND THROWN AWAY UNTIL 2026-09-06.
            // WriteOutcome has carried the delivered code since it was written and the
            // report printed layoutCleared: false and nothing else, so a run that failed
            // here said THAT it failed and never WHY. Diagnosing OBS-49 cost six failed
            // runs of two minutes each for want of this line.
            narrator.Say(NarratorLine.Of(
                ApplicationMessageKeys.LayoutClearFailed, cleared.DeliveredErrorCode));

            return cleared.ExitCode;
        }

        // A release that did not release ends the run as a failure. Reporting success
        // here would be the tool leaving a device behind and saying it did not.
        if (!released.Succeeded)
        {
            return released.ExitCode;
        }

        narrator.Say(NarratorLine.Of(ApplicationMessageKeys.DeviceCreatedAndReleased));

        // 🔴 A FAULT THAT WAS ARMED AND DID NOTHING ENDS THE RUN AS PROVING NOTHING.
        // The device was created and released correctly, so every other check passes -
        // and reporting success here would be the tool saying it injected a fault on
        // the strength of having asked for one. That is the exact failure the walking
        // skeleton was built to make impossible.
        // The verdict lives in the core, where it can be exercised without a device.
        // It answers "asked and not proven", never "armed and not proven" - a run
        // refused before arming has proved just as little.
        ExitCode faultVerdict = proof.Verdict;
        NarrateTheProof(proof, faultFreeBytes);
        return faultVerdict;
    }

    /// <summary>Says what this proof showed, in the words its shape of evidence earns.</summary>
    /// <remarks>
    /// 🔴 THE CHOICE ITSELF LIVES IN THE CORE, and this only says it. It used to be
    /// two conditions here, and on 2026-09-07 a run on the measurement machine printed
    /// about a proven latency that "the same write that succeeded before the injection
    /// was refused after it, with error code 0" - nothing was refused. The condition
    /// asked whether the proof rested on reading the medium back, which separated the two
    /// faults that existed and answered the wrong half for the third.
    ///
    /// Every argument for every shape is passed, because rendering ignores the ones a
    /// given sentence does not name. The alternative is a switch here, which is the copy
    /// of the decision this method exists to remove.
    /// </remarks>
    /// <param name="faultFreeBytes">The free space no-space left, for the one sentence that names it.</param>
    private void NarrateTheProof(FaultProof proof, long? faultFreeBytes)
    {
        if (ProofNarrationKeys.KeyFor(proof) is not { } key)
        {
            return;
        }

        narrator.Say(NarratorLine.Of(key, ProofNarrationKeys.ArgumentsFor(proof, faultFreeBytes)));
    }
}
