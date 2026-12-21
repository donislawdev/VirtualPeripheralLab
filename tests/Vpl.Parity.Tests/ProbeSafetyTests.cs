using System.Diagnostics;
using Xunit;

namespace Vpl.Parity.Tests;

/// <summary>
/// The probe itself, which starts a real child and has to come back from it.
/// </summary>
/// <remarks>
/// 🔴 THIS SUITE HAD THE DEADLOCK AND A COMMENT SAYING IT DID NOT. The probe drained
/// both channels, which is what the comment claimed protects a caller from a child
/// filling a pipe - and it drained them one after the other, which is the deadlock
/// itself. The pipe buffer is a few kilobytes, so a child writing more than that to the
/// channel read SECOND blocks, never closes the first, and both sides wait forever.
///
/// The external audit called this S-01 and W1 repaired it in the product's own tool
/// runner. It could not have been found here: the audit read src/ and wrote down that
/// it had. That is the whole of OBS-44 in one file.
///
/// ⚠️ WHY IT STAYED HARMLESS UNTIL NOW, and why that is not a reason to leave it. The
/// probe asks the tool about a scenario path that cannot exist, so the answer is one
/// short refusal - far under a pipe buffer. The defect was latent, not absent, and it
/// would have woken up the first time somebody asked the probe a question with a longer
/// answer.
///
/// 🔴 THIS TEST DOES NOT ASK THE TOOL ANYTHING. It hands the probe's capture a child of
/// its own, the command processor printing text, so nothing here runs a scenario or
/// goes near a device. That property is the reason this probe exists separately from
/// the command line suite and it is not weakened by testing it.
/// </remarks>
public sealed class ProbeSafetyTests
{
    /// <summary>How long the raced call may take before it counts as a hang.</summary>
    /// <remarks>
    /// Not a performance budget. The correct code answers in well under a second. This
    /// is the line between slow and never.
    /// </remarks>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>A conservative floor for the pipe buffer, in characters.</summary>
    private const int PipeBufferBytes = 4096;

    /// <summary>Roughly twenty five kilobytes to standard error and nothing to output.</summary>
    private const string ErrorFloodCommand =
        "for /L %i in (1,1,600) do @echo "
        + "0123456789012345678901234567890123456789 1>&2";

    /// <summary>
    /// 🔴 A CHILD THAT FILLS THE ERROR PIPE MUST NOT STOP THE SUITE.
    /// </summary>
    /// <remarks>
    /// Raced against a clock rather than simply called, because the broken shape does
    /// not fail - it never returns. A test run that hangs reports nothing at all, so the
    /// failure has to be turned into a red test before it can be read as one.
    /// </remarks>
    [Fact]
    public async Task AChildFillingTheErrorPipeDoesNotHangTheProbe()
    {
        var startInfo = new ProcessStartInfo(
            Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe");
        startInfo.ArgumentList.Add("/c");
        startInfo.ArgumentList.Add(ErrorFloodCommand);

        Task<(int ExitCode, string Output)> call =
            Task.Run(() => CommandProbe.CaptureFrom(startInfo));

        Task finished = await Task.WhenAny(
            call,
            Task.Delay(Patience, TestContext.Current.CancellationToken));

        Assert.True(
            ReferenceEquals(finished, call),
            "The probe did not come back. The two channels are being read one after the "
            + "other, so a child filling the one read second blocks forever and takes the "
            + "whole test run with it.");

        // Awaited only after the race proved it finished, so this never blocks either.
        (int exitCode, string output) = await call;

        Assert.Equal(0, exitCode);

        // 🔴 THE FLOOD WENT TO THE ERROR CHANNEL, WHICH THIS PROBE DISCARDS, so the
        // proof that the pipe really filled cannot come from the output. It comes from
        // the child having been able to finish at all: a run that returns zero after
        // writing far more than a pipe holds is a run whose error channel was being
        // drained at the same time as its output.
        Assert.True(
            output.Length < PipeBufferBytes,
            "Standard output carried something, and this child writes to standard error "
            + $"only. {output.Length} characters means the flood went to the wrong "
            + "channel and the deadlock was never set up.");
    }
}
