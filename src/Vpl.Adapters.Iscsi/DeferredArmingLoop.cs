using Vpl.Core.Devices;

namespace Vpl.Adapters.Iscsi;

/// <summary>
/// The life of the deferred arming thread: wait for a switch, finish it, report what failed.
/// </summary>
/// <remarks>
/// 🔴 A TYPE OF ITS OWN SO THAT THE THREAD BOUNDARY CAN BE TESTED WITHOUT A DEVICE - W11.
/// The loop used to live inside the executor, where reaching it meant creating a real disk
/// (ADR-33). The one decision worth a test is what happens when finishing a switch throws,
/// and that needs only a target and a finishing step that fails.
///
/// 🔴 NOTHING ESCAPES THIS THREAD. An exception leaving it ends the process - measured
/// 2026-10-26: a failure on a thread other than the main one runs no `finally` anywhere,
/// so the device stays attached and the read only attribute may stay on the disk. The
/// system calls behind a switch report the failures they expect and never throw them
/// (WindowsStorage), so what arrives here is by definition a failure nobody predicted.
/// </remarks>
internal static class DeferredArmingLoop
{
    /// <summary>Serves switches until the target says it is going away.</summary>
    /// <param name="target">The target whose switches wait for a system call.</param>
    /// <param name="finish">Makes the system call one waiting switch owes.</param>
    /// <param name="reportProblem">Keeps the reason a switch did not arm.</param>
    public static void Serve(
        VplScsiTarget target,
        Func<VplScsiTarget, InjectOutcome> finish,
        Action<string?> reportProblem)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(finish);
        ArgumentNullException.ThrowIfNull(reportProblem);

        while (target.Schedule.WaitForDeferredArming())
        {
            InjectOutcome outcome;

            // Asked before the call, while the switch still waits: a call that throws may have
            // completed it already, and the sentence has to name the fault that was owed.
            FaultKind owed = target.Schedule.PendingDeferredFault;

            try
            {
                outcome = finish(target);
            }
#pragma warning disable CA1031 // everything, only at this boundary: a throw here would leave the schedule waiting
            catch (Exception)
#pragma warning restore CA1031
            {
                // 🔴 THE CATCH IS DELIBERATELY EVERYTHING, AND ONLY AT THIS BOUNDARY. The
                // switch is finished as a call that failed - ADR-49: half of write-protect
                // under its full name is a different experiment - so the schedule runs on
                // for the steps that asked for nothing that went wrong. Finishing twice is
                // harmless: the target ignores a completion with nothing waiting.
                target.Schedule.CompleteDeferredArming(armed: false);
                outcome = InjectOutcome.NotSupported(AdapterMessageKeys.DeferredArmingFailed(owed));
            }

            if (!outcome.Armed)
            {
                reportProblem(outcome.MessageKey);
            }
        }
    }
}
