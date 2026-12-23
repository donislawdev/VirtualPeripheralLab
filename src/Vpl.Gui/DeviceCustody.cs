using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core.Devices;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>Where the create screen is in the life of the one device it may make.</summary>
public enum CustodyPhase
{
    /// <summary>Holds nothing, and may create.</summary>
    Idle,

    /// <summary>Waiting on the storage layer for a device.</summary>
    Creating,

    /// <summary>A device exists and this window is what will put it down.</summary>
    Holding,

    /// <summary>Waiting on the storage layer to put the device down.</summary>
    Releasing,

    /// <summary>Has let its device go and does not make another.</summary>
    Spent,
}

/// <summary>What a request to close the window should do now.</summary>
public enum CloseAnswer
{
    /// <summary>Nothing is held, so the window may go.</summary>
    LetThrough,

    /// <summary>A wait is under way and the window stays, saying which one.</summary>
    RefuseWhileWorking,

    /// <summary>A device is held, so it is put down first, while there is a screen to report on.</summary>
    ReleaseFirst,
}

/// <summary>What putting the device down found, as keys for whoever shows it.</summary>
/// <param name="Succeeded">Whether the device went away.</param>
/// <param name="FailureKey">The executor's reason when it did not, or null.</param>
/// <param name="FailureDetail">What an exception said when the release threw, or empty.</param>
/// <param name="ResidueKeys">What is still on the machine either way.</param>
public sealed record ReleaseReport(
    bool Succeeded,
    string? FailureKey,
    string FailureDetail,
    IReadOnlyList<string> ResidueKeys)
{
    /// <summary>That the device had to be pulled out and because of which program, or null when it left in order.</summary>
    /// <remarks>A line and not a key, because the program's name goes into the sentence (ADR-68).</remarks>
    public NarratorLine? PulledOut { get; init; }

    /// <summary>The sentences about the release itself, before any residue.</summary>
    /// <remarks>
    /// The executor's reason is left out when the residue already names it - a device
    /// still attached comes back as both, and the window used to say it twice.
    /// </remarks>
    public IReadOnlyList<string> LineKeys
    {
        get
        {
            if (this.Succeeded)
            {
                return [UiStrings.ReleaseSucceeded];
            }

            return this.FailureKey is { } failure && !this.ResidueKeys.Contains(failure)
                ? [UiStrings.ReleaseFailed, failure]
                : [UiStrings.ReleaseFailed];
        }
    }

    /// <summary>Whether there is nothing a person needs to read.</summary>
    /// <remarks>
    /// ⚠️ NEVER TRUE AFTER A SUCCESSFUL CREATION TODAY, and that is measured rather than
    /// feared: the release always leaves the target entry and the running initiator
    /// service behind (W1, W7), so closing a window that held a device takes two clicks.
    /// The rule stays because it is right - a window that stays open to say "all fine"
    /// teaches people to click twice without reading - and it decides on keys, not on
    /// rendered sentences the way the window used to.
    /// </remarks>
    public bool NothingToRead =>
        this.Succeeded && this.ResidueKeys.Count == 0 && this.FailureDetail.Length == 0 && this.PulledOut is null;
}

/// <summary>
/// The create screen's custody of its device: one source of truth for whether it holds
/// one, and for what the buttons, the status line and a close may do about it.
/// </summary>
/// <remarks>
/// 🔴 THIS USED TO BE TWO FIELDS OF THE WINDOW THAT DISAGREED - W12, OBS-77. "Released" and
/// "created" were set on different paths, the first never went back, and a second device
/// made in the same window closed without being released at all. A phantom disk in
/// ordinary use, because the release always leaves something to read and so the window
/// always stayed open long enough for the second press. One phase cannot disagree with
/// itself.
///
/// ONE DEVICE PER WINDOW - the owner's decision, 2026-10-27. After a release, whatever it
/// found, the window is Spent and only shows what it found. A creation that FAILED holds
/// nothing and goes back to Idle, so trying again still works.
///
/// 🔴 HOLDING STARTS THE MOMENT THE EXECUTOR ANSWERS, ON WHATEVER THREAD THAT IS. Creating
/// runs off the interface thread, and between the executor returning and the window's
/// continuation running there used to be a moment with a device attached and no last
/// resort registered. So Hold is called inside the background work, and every member
/// takes the lock.
///
/// ONE RELEASE FOR EVERY CALLER. The close path, the window going away without a close
/// and the last resort after a failure elsewhere all reach the same SingleRelease, so a
/// failure in the middle of an ordinary release waits for it rather than starting a
/// second teardown on an executor that is not built for two at once (OBS-83).
///
/// WHY THIS IS IN THE INTERFACE AND NOT THE CORE. Closing a window is this screen's
/// policy, and the command line has no counterpart: it holds a device in one straight
/// line from creating to releasing. It touches no WPF type, so it runs without a desktop.
/// </remarks>
public sealed class DeviceCustody
{
    private readonly Lock gate = new();
    private readonly Func<NarratorLine, string> render;
    private CustodyPhase phase = CustodyPhase.Idle;
    private SingleRelease? release;

    /// <summary>Starts holding nothing.</summary>
    /// <param name="render">
    /// Turns a line into the sentence a person reads, for the last resort - which runs when
    /// there is no window left to do it.
    /// </param>
    public DeviceCustody(Func<NarratorLine, string> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        this.render = render;
    }

    /// <summary>The phase right now.</summary>
    public CustodyPhase Phase
    {
        get
        {
            lock (this.gate)
            {
                return this.phase;
            }
        }
    }

    /// <summary>Whether a wait is under way, so inputs go inert and the pointer says so.</summary>
    public bool IsWorking => this.Phase is CustodyPhase.Creating or CustodyPhase.Releasing;

    /// <summary>Whether another scenario may be loaded.</summary>
    /// <remarks>
    /// Only while holding nothing. The plan on screen is the plan of the device this
    /// window holds, and loading another file used to replace it - and switch the create
    /// button back on beside a device that already existed.
    /// </remarks>
    public bool CanLoad => this.Phase == CustodyPhase.Idle;

    /// <summary>Whether the create button may be pressed for this scenario.</summary>
    /// <remarks>
    /// The same list the command refuses over, read from the same record, and only while
    /// holding nothing - so the button and the executor cannot reach different answers.
    /// </remarks>
    public bool CanCreate(DeviceProperties? device) =>
        this.Phase == CustodyPhase.Idle
        && device is not null
        && device.MissingForCreation.Count == 0;

    /// <summary>The sentence for the status line.</summary>
    /// <param name="scenarioStatusKey">What reading the scenario said, shown while holding nothing.</param>
    public string StatusKey(string scenarioStatusKey) => this.Phase switch
    {
        CustodyPhase.Creating => UiStrings.CreateWorking,
        CustodyPhase.Holding => UiStrings.CreateHolding,
        CustodyPhase.Releasing => UiStrings.ReleaseWorking,
        CustodyPhase.Spent => UiStrings.CreateSpent,
        _ => scenarioStatusKey,
    };

    /// <summary>The wait a refused close names, or null when there is none.</summary>
    public string? WorkingKey => this.Phase switch
    {
        CustodyPhase.Creating => UiStrings.CreateWorking,
        CustodyPhase.Releasing => UiStrings.ReleaseWorking,
        _ => null,
    };

    /// <summary>Starts creating, or refuses when this window may not.</summary>
    public bool TryBeginCreating()
    {
        lock (this.gate)
        {
            if (this.phase != CustodyPhase.Idle)
            {
                return false;
            }

            this.phase = CustodyPhase.Creating;
            return true;
        }
    }

    /// <summary>Takes custody of a device the executor has just made.</summary>
    /// <param name="releaseDevice">The one call that puts it down.</param>
    /// <remarks>
    /// 🔴 UNCONDITIONAL, WHATEVER THE PHASE. A device that exists is held, whatever this
    /// window believed a moment ago - refusing here would leave exactly the disk nobody
    /// takes down. The last resort is registered before this returns.
    /// </remarks>
    public void Hold(Func<ReleaseOutcome> releaseDevice)
    {
        ArgumentNullException.ThrowIfNull(releaseDevice);

        var single = new SingleRelease(releaseDevice);

        lock (this.gate)
        {
            this.release = single;
            this.phase = CustodyPhase.Holding;
        }

        LastResort.Register(() => this.SentencesWithoutAScreen());
    }

    /// <summary>Ends a creation that produced no device, so trying again works.</summary>
    /// <remarks>Only from Creating: a device already held is not let go by a late failure.</remarks>
    public void CreationEnded()
    {
        lock (this.gate)
        {
            if (this.phase == CustodyPhase.Creating)
            {
                this.phase = CustodyPhase.Idle;
            }
        }
    }

    /// <summary>Answers a request to close, and starts releasing when that is the answer.</summary>
    /// <remarks>
    /// ReleaseFirst moves to Releasing before it returns, so a second click during the
    /// release is refused rather than starting another.
    /// </remarks>
    public CloseAnswer AnswerClose()
    {
        lock (this.gate)
        {
            switch (this.phase)
            {
                case CustodyPhase.Creating:
                case CustodyPhase.Releasing:
                    return CloseAnswer.RefuseWhileWorking;
                case CustodyPhase.Holding:
                    this.phase = CustodyPhase.Releasing;
                    return CloseAnswer.ReleaseFirst;
                default:
                    return CloseAnswer.LetThrough;
            }
        }
    }

    /// <summary>
    /// Puts the device down, or waits for whoever already is, and says what that found.
    /// </summary>
    /// <returns>Null when this window never held a device.</returns>
    /// <remarks>
    /// Safe on any thread and never throws - SingleRelease turns a throw into an outcome.
    /// Blocks for as long as the teardown takes, so the window calls it off its own thread
    /// on the ordinary path. Afterwards the window is Spent and the last resort withdrawn,
    /// whatever the release found: a failed release is shown, never tried again.
    /// </remarks>
    public ReleaseReport? Release()
    {
        SingleRelease? single;

        lock (this.gate)
        {
            single = this.release;
        }

        if (single is null)
        {
            return null;
        }

        ReleaseOutcome outcome = single.Release();

        lock (this.gate)
        {
            this.phase = CustodyPhase.Spent;
        }

        LastResort.Forget();

        return new ReleaseReport(
            outcome.Succeeded,
            outcome.MessageKey,
            single.FailureDetail,
            outcome.ResidueMessageKeys)
        {
            PulledOut = outcome.SurpriseRemoval is { } pulled ? DeviceRelease.LineAbout(pulled) : null,
        };
    }

    /// <summary>The release, as sentences, for a failure that left no screen to show it on.</summary>
    private IReadOnlyList<string> SentencesWithoutAScreen()
    {
        if (this.Release() is not { } report)
        {
            return [];
        }

        var sentences = new List<string>();
        sentences.AddRange(report.LineKeys.Select(key => this.render(NarratorLine.Of(key))));

        if (report.PulledOut is { } pulled)
        {
            sentences.Add(this.render(pulled));
        }

        sentences.AddRange(report.ResidueKeys.Select(key => this.render(NarratorLine.Of(key))));

        if (report.FailureDetail.Length > 0)
        {
            sentences.Add(report.FailureDetail);
        }

        return sentences;
    }
}
