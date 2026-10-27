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
/// Inviolable rule 17 is about not touching a physical device; rule 1 is about not leaving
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
/// </remarks>
public static class LastResort
{
    private static readonly object Gate = new();

    /// <summary>What to run, or null when nothing is being held.</summary>
    private static Func<IReadOnlyList<string>>? release;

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
    public static IReadOnlyList<string> Release()
    {
        Func<IReadOnlyList<string>>? action;

        lock (Gate)
        {
            action = release;
            release = null;
        }

        if (action is null)
        {
            return [];
        }

        try
        {
            return action();
        }
        catch (Exception failure)
        {
            return [failure.Message];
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
