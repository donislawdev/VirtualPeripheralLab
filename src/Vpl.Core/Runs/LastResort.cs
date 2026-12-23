namespace Vpl.Core.Runs;

/// <summary>
/// The release a holder leaves behind for the failure it will not survive.
/// </summary>
/// <remarks>
/// 🔴 THIS EXISTS BECAUSE WHATEVER HOLDS A DEVICE CAN DIE WITHOUT FINISHING. The create
/// screen releases what it holds while it is still on screen, and a command releases at the
/// end of its run, which covers every ordinary way of leaving. Neither covers an exception
/// nothing catches on a thread nobody owns: the process ends, the ordinary path never runs,
/// and a real disk stays attached to somebody's machine with nothing left pointing at it.
/// Inviolable rule 17 is about not touching a physical device. Rule 1 is about not leaving
/// quietly, and this is the second one.
///
/// ⚠️ IN THE CORE SINCE W11 (2026-10-26), AND IN THE INTERFACE BEFORE THAT. The command line
/// had nothing of the kind, and a probe measured what that cost: an exception on any thread
/// other than the main one ended the command with no cleanup at all. One copy for both
/// surfaces rather than a second one written for the command line.
///
/// A STATIC REGISTRATION RATHER THAN A PARAMETER, and the reason is the shape of the
/// hole. The handler that runs on an unhandled exception belongs to the process, which
/// knows nothing about which window is open or which command is running - and it must
/// not, because the core knows nothing about the surfaces and the process handler is the
/// only thing above all of them. So whatever holds a device says so here, and takes it
/// back when it no longer does.
///
/// ⚠️ RELEASE NEVER THROWS, AND THAT IS THE WHOLE CONTRACT. It runs while a failure is
/// already being handled. An exception escaping from here would replace a report about
/// one problem with a crash about another, and the device would still be attached.
///
/// 🔴 A CREATION UNDER WAY IS WAITED FOR - OBS-108. Creating takes up to a minute, and a
/// holder can only register once the storage layer has answered. A process ending in that
/// minute - the session logging off, the interface shutting down, a failure on the interface
/// thread - would otherwise find nothing registered and leave whatever creation built. So a
/// holder says a creation is under way, and a release asked for meanwhile waits for it to
/// answer, bounded by <see cref="CreationPatience"/>.
/// </remarks>
public static class LastResort
{
    private static readonly object Gate = new();

    /// <summary>What to run, or null when nothing is being held.</summary>
    private static Func<IReadOnlyList<string>>? release;

    /// <summary>The creation under way, or null when none is.</summary>
    private static Creation? creation;

    /// <summary>How long a release waits for a creation under way to answer.</summary>
    /// <remarks>
    /// Above the longest creation the executor allows itself: the initiator service may take
    /// 20 seconds to start, each initiator command up to 30 and the disk up to 30 to appear,
    /// and formatting comes after that. A creation that has not answered by then is not going
    /// to, and the process ends without the release rather than never.
    /// </remarks>
    public static TimeSpan CreationPatience { get; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Says that the calling thread is creating a device, until the returned scope ends.
    /// </summary>
    /// <param name="stopWhatFollows">
    /// Tells the holder not to go on using the device once it exists, called once before a
    /// release starts waiting - the release then runs on another thread, and the holder going
    /// on to lay out, arm or launch at the same time would use a device being put down. Null
    /// when nothing follows the creation.
    /// </param>
    /// <remarks>
    /// The holder registers its release INSIDE the scope, the moment creation answers, and
    /// that is what a waiting release takes. A scope that ends with nothing registered -
    /// creation failed or threw - lets the waiting release go with nothing to do.
    /// </remarks>
    public static IDisposable CreationUnderWay(Action? stopWhatFollows = null)
    {
        var started = new Creation(Environment.CurrentManagedThreadId, stopWhatFollows);

        lock (Gate)
        {
            creation = started;
        }

        return started;
    }

    /// <summary>
    /// Says what to do if this process ends without the holder getting a chance.
    /// </summary>
    /// <remarks>
    /// The action returns the sentences a person should see - what was released and what
    /// could not be. Returning them rather than printing them keeps this free of any
    /// opinion about where a message goes, which is a decision the surface makes and
    /// this type must not repeat.
    /// </remarks>
    public static void Register(Func<IReadOnlyList<string>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        lock (Gate)
        {
            release = action;
            Monitor.PulseAll(Gate);
        }
    }

    /// <summary>Withdraws the registration, because holding nothing is the normal state.</summary>
    /// <remarks>
    /// A registration left standing after the device is gone would run on the next
    /// failure and report a release nobody needed, which is a false statement about the
    /// machine in the one place a person is least able to check it.
    /// </remarks>
    public static void Forget()
    {
        lock (Gate)
        {
            release = null;
        }
    }

    /// <summary>
    /// Runs the registered release, swallowing anything it throws.
    /// </summary>
    /// <remarks>
    /// 🔴 THE CATCH IS DELIBERATELY EVERYTHING AND IS NOT A HABIT TO COPY. Everywhere
    /// else in this product a narrow catch is the rule. Here the caller is already
    /// reporting a failure it did not expect, so there is no second chance to hand a
    /// person: whatever this throws would end the process with the device still attached
    /// and the reason lost.
    ///
    /// The exception's own sentence travels back rather than being dropped, because "the
    /// release failed" and "the release failed because access was denied" are two
    /// different repairs.
    /// </remarks>
    public static IReadOnlyList<string> Release() => Release(CreationPatience);

    /// <summary>The same, waiting for a creation under way no longer than the given time.</summary>
    /// <remarks>
    /// 🔴 NEVER WAITS ON THE CREATING THREAD ITSELF. A failure nothing caught on that thread
    /// reports from that thread, and the creation it would wait for is the one that just
    /// failed - the wait could only run out.
    ///
    /// The creating thread never waits for the thread calling this: consent is asked before
    /// creation, and what creation says is queued, never handed over synchronously. That is
    /// what lets the interface thread wait here without a deadlock.
    /// </remarks>
    public static IReadOnlyList<string> Release(TimeSpan creationPatience)
    {
        Func<IReadOnlyList<string>>? action;
        Creation? awaited;

        lock (Gate)
        {
            action = release;
            release = null;
            awaited = action is null && creation is { } underWay
                && underWay.ThreadId != Environment.CurrentManagedThreadId
                ? underWay
                : null;
        }

        if (awaited is not null)
        {
            awaited.StopWhatFollows();
            action = AwaitRegistration(awaited, creationPatience);
        }

        if (action is null)
        {
            return [];
        }

        try
        {
            return action();
        }
#pragma warning disable CA1031 // everything: this runs while a failure is being handled, and the message is returned
        catch (Exception failure)
#pragma warning restore CA1031
        {
            return [failure.Message];
        }
    }

    /// <summary>Waits until the creation registers a release or ends, and takes the release.</summary>
    private static Func<IReadOnlyList<string>>? AwaitRegistration(Creation awaited, TimeSpan patience)
    {
        long deadline = Environment.TickCount64 + (long)patience.TotalMilliseconds;

        lock (Gate)
        {
            while (release is null && ReferenceEquals(creation, awaited))
            {
                long left = deadline - Environment.TickCount64;

                if (left <= 0)
                {
                    break;
                }

                Monitor.Wait(Gate, TimeSpan.FromMilliseconds(left));
            }

            Func<IReadOnlyList<string>>? action = release;
            release = null;
            return action;
        }
    }

    /// <summary>One creation under way: the thread doing it, and how to stop what follows it.</summary>
    private sealed class Creation(int threadId, Action? stopWhatFollows) : IDisposable
    {
        public int ThreadId { get; } = threadId;

        /// <summary>Asks the holder to stop after creating, swallowing whatever that throws.</summary>
        /// <remarks>Swallowed for the reason Release gives: it runs while a failure is being handled.</remarks>
        public void StopWhatFollows()
        {
            try
            {
                stopWhatFollows?.Invoke();
            }
#pragma warning disable CA1031 // everything: the release that follows matters more than why this failed
            catch (Exception)
#pragma warning restore CA1031
            {
                // The release that follows is worth more than the reason this failed.
            }
        }

        public void Dispose() => End(this);

        /// <summary>Closes the scope of a creation, and wakes a release that waits for it.</summary>
        private static void End(Creation ended)
        {
            lock (Gate)
            {
                if (ReferenceEquals(creation, ended))
                {
                    creation = null;
                }

                Monitor.PulseAll(Gate);
            }
        }
    }

    /// <summary>Whether anything is registered. For guards, not for callers.</summary>
    public static bool IsHoldingSomething
    {
        get
        {
            lock (Gate)
            {
                return release is not null;
            }
        }
    }
}
