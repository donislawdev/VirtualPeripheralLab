using Vpl.Core.Devices;

namespace Vpl.Core.Runs;

/// <summary>
/// The release of the device a run holds, carried out at most once by whoever asks first.
/// </summary>
/// <remarks>
/// 🔴 THREE CALLERS FOR ONE RELEASE, AND ONLY ONE OF THEM MAY DO IT. The ordinary path
/// releases after the application. A `finally` releases when something threw on the way.
/// LastResort releases when a thread nobody owns failed and the process is about to end.
/// Until W11 each path had exactly one caller, so "once" followed from the shape of the
/// code; with three it has to be a mechanism, because a second teardown would log out of
/// a session that is already gone and hand the refusal to a person as news.
///
/// ⚠️ A CALLER WHO ARRIVES WHILE THE RELEASE IS RUNNING WAITS FOR IT. The case that needs
/// this is a failure on another thread in the middle of the ordinary release: the handler
/// for it ends the process as soon as it returns, so returning early would cut the
/// teardown in half and leave exactly the phantom disk this type exists to prevent.
///
/// ⚠️ A RELEASE THAT THREW IS AN OUTCOME, NEVER A REASON TO TRY AGAIN. A teardown stopped
/// halfway may already have logged the session out, and a second attempt cannot know which
/// of its steps happened. The exception becomes a failure with its own words beside it.
/// </remarks>
public sealed class SingleRelease
{
    private readonly Func<ReleaseOutcome> release;
    private readonly Lock gate = new();
    private ReleaseOutcome? outcome;
    private string failureDetail = string.Empty;

    /// <summary>Wraps the one call that puts the device down.</summary>
    public SingleRelease(Func<ReleaseOutcome> release)
    {
        ArgumentNullException.ThrowIfNull(release);
        this.release = release;
    }

    /// <summary>Whether the release has happened, successfully or not.</summary>
    public bool HasReleased
    {
        get
        {
            lock (this.gate)
            {
                return this.outcome is not null;
            }
        }
    }

    /// <summary>
    /// What the exception said when the release threw, or empty when it did not.
    /// </summary>
    /// <remarks>
    /// Evidence after the sentence, the same arrangement the launcher uses for what the
    /// system said. The outcome carries a key a surface translates; this carries the part
    /// only the failure itself knows.
    /// </remarks>
    public string FailureDetail
    {
        get
        {
            lock (this.gate)
            {
                return this.failureDetail;
            }
        }
    }

    /// <summary>Releases the device, or returns what the release already produced.</summary>
    public ReleaseOutcome Release()
    {
        lock (this.gate)
        {
            if (this.outcome is not null)
            {
                return this.outcome;
            }

            try
            {
                this.outcome = this.release();
            }
#pragma warning disable CA1031 // everything: most callers are already handling a failure, and this one is reported
            catch (Exception failure)
#pragma warning restore CA1031
            {
                // 🔴 THE CATCH IS DELIBERATELY EVERYTHING, for the reason LastResort gives
                // for its own: two of the three callers are already handling a failure, so
                // an exception escaping from here would replace the report about it with a
                // crash about the messenger, and the device would stay attached unnamed.
                this.failureDetail = $"{failure.GetType().FullName}: {failure.Message}";
                this.outcome = ReleaseOutcome.Failed(
                    RunMessageKeys.ReleaseThrew, ExitCode.Runtime, [RunMessageKeys.ReleaseThrew]);
            }

            return this.outcome;
        }
    }
}
