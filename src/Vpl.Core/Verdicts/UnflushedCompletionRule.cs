using System.Globalization;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Runs;

namespace Vpl.Core.Verdicts;

/// <summary>Judges unflushed-completion: the application finished well and left data nobody had asked to keep.</summary>
/// <remarks>
/// 🔴 A HARD RULE, SO EVERY DOUBT GOES THE APPLICATION'S WAY - ADR-71. It is broken only when the monitor saw
/// everything, the application ended by itself with code 0, one of its processes that had already ended
/// left bytes after the last flush, and Windows had not flushed the device by itself. Anything short of
/// that is answered with the reason it could not be said.
///
/// The question is what the application asked for. What the device was still holding is evidence beside
/// it, because the two part company as soon as the file system flushes on its own.
/// </remarks>
internal static class UnflushedCompletionRule
{
    /// <summary>How many file names a verdict carries. The report's own list has the rest.</summary>
    private const int NamesShown = 3;

    public static Verdict Judge(VerdictRule rule, VerdictInput input)
    {
        // A failure of its own is what such an application reported, so nobody was told the work was safe.
        if (!input.Launch.Performed || input.Launch.EndedByInterruption || input.Launch.ApplicationExitCode != 0)
        {
            return Said(rule, VerdictStatus.NotApplicable, VerdictReasons.ApplicationDidNotFinish);
        }

        if (input.Monitor is not { Coverage: MonitorCoverage.Complete } monitor || input.EvidenceClosedAt is not { } closed)
        {
            return Said(rule, VerdictStatus.Blocked, VerdictReasons.MonitorMissedEvents);
        }

        FeedingPeriod[] periods = PeriodsOf(rule, input.Steps, closed);
        UnflushedFile[] left = monitor.Flushing.Unflushed
            .Where(file => periods.Any(period => period.Touches(file.From, file.To)))
            .ToArray();

        if (left.Length == 0)
        {
            return WroteDuring(periods, monitor.Flushing)
                ? Said(rule, VerdictStatus.Passed, VerdictReasons.EverythingFlushed)
                : Said(rule, VerdictStatus.NotApplicable, VerdictReasons.ApplicationWroteNothing);
        }

        long asked = monitor.Flushing.FlushedAt.Count(at => periods.Any(period => period.Holds(at)));
        long received = FlushesReceived(periods, input.ApplicationPeriod);

        if (received > asked)
        {
            return Said(rule, VerdictStatus.NotApplicable, VerdictReasons.FlushedWithoutBeingAsked) with
            {
                Evidence = [Fact("deviceFlushRequests", received), Fact("flushesByApplication", asked)],
            };
        }

        UnflushedFile[] ended = left.Where(file => file.Writer == UnflushedWriter.Ended).ToArray();

        if (ended.Length > 0)
        {
            return Broken(rule, ended, periods);
        }

        return Said(
            rule,
            VerdictStatus.Blocked,
            left.Any(file => file.Writer == UnflushedWriter.StillRunning)
                ? VerdictReasons.ApplicationStillRunning
                : VerdictReasons.WriterUnknown);
    }

    private static Verdict Broken(VerdictRule rule, UnflushedFile[] left, FeedingPeriod[] periods) =>
        Said(rule, VerdictStatus.Failed, VerdictReasons.CompletedWithoutFlush) with
        {
            // In the order the sentence reads them.
            Evidence =
            [
                Fact("filesLeftUnflushed", left.Length),
                Fact("bytesLeftUnflushed", left.Sum(file => file.Bytes)),
                new("largestFiles", string.Join(", ", left.Take(NamesShown).Select(file => file.Path))),
                Fact("deviceUnflushedBytes", periods.Max(period => period.Counters.UnflushedBytes)),
            ],
        };

    /// <summary>When each step that feeds the rule was in force, for the ones that took effect.</summary>
    /// <remarks>
    /// To the next step that switched, whatever it was, because a device carries one fault at a time.
    /// A step whose instant nobody recorded counts from the beginning.
    /// </remarks>
    private static FeedingPeriod[] PeriodsOf(VerdictRule rule, IReadOnlyList<FaultStepEvidence> steps, RunInstant closed)
    {
        FaultStepEvidence[] switched = steps.Where(step => step.FiredAtBytes is not null).ToArray();

        return switched
            .Select((step, index) => (Step: step, Next: switched.ElementAtOrDefault(index + 1)))
            .Where(pair => pair.Step.TookEffect && rule.IsFedBy(pair.Step.FaultName))
            .Select(pair => new FeedingPeriod(
                pair.Step.FiredAt ?? new RunInstant(long.MinValue),
                pair.Next?.FiredAt ?? closed,
                pair.Step.Counters))
            .ToArray();
    }

    private static bool WroteDuring(FeedingPeriod[] periods, FlushEvidence flushing) =>
        flushing is { FirstWriteAt: { } first, LastWriteAt: { } last }
        && periods.Any(period => period.Touches(first, last));

    /// <summary>How many flush requests the device can have received from the application's side of these periods.</summary>
    /// <remarks>
    /// The smaller of two counts that are both too large: a step armed before the application started
    /// counts what came before it, and the application's own period counts what came outside the step.
    /// Too large only ever sends the verdict to "not applicable".
    /// </remarks>
    private static long FlushesReceived(FeedingPeriod[] periods, ApplicationPeriod? application) =>
        Math.Min(
            periods.Sum(period => period.Counters.FlushRequests),
            application?.Counters.FlushRequests ?? long.MaxValue);

    private static Verdict Said(VerdictRule rule, VerdictStatus status, string reason) =>
        new() { RuleName = rule.Name, Status = status, ReasonKey = reason };

    private static VerdictEvidence Fact(string name, long value) =>
        new(name, value.ToString(CultureInfo.InvariantCulture));

    /// <summary>One stretch of the run with the device withholding writes, and what the device did in it.</summary>
    private readonly record struct FeedingPeriod(RunInstant From, RunInstant To, FaultCounters Counters)
    {
        public bool Holds(RunInstant at) => at.Ticks >= From.Ticks && at.Ticks <= To.Ticks;

        public bool Touches(RunInstant first, RunInstant last) => first.Ticks <= To.Ticks && last.Ticks >= From.Ticks;
    }
}
