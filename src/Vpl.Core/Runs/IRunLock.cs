namespace Vpl.Core.Runs;

/// <summary>The lock that lets one run on a machine hold a device at a time - runLock in the glossary.</summary>
/// <remarks>
/// 🔴 TAKEN BEFORE A DEVICE IS CREATED AND HELD UNTIL EVERYTHING THE RUN STARTED HAS STOPPED -
/// ADR-62, ADR-67 point 4. Every way of creating a device takes it: a scenario run with a
/// profile, the create command and both windows that create one. A second run is refused
/// before it builds anything, instead of colliding on port 3260 halfway through, and the
/// input-output monitor can treat a session under its fixed name as an orphan only because no
/// other run can be holding one.
///
/// Defined by the core and implemented by an adapter, so the use cases that take it can be
/// driven in tests by a lock that answers what it is told.
/// </remarks>
public interface IRunLock
{
    /// <summary>Takes the lock without waiting.</summary>
    RunLockTaking TryTake();

    /// <summary>Asks whether this run could take the lock now, and keeps nothing.</summary>
    /// <remarks>
    /// 🔴 ASKED BEFORE A PERSON IS ASKED - OBS-118. A run shows the command it would start and waits
    /// for consent only on a machine where no other run holds a device. The answer binds nothing:
    /// TryTake before the device is created stays the one that decides, so a run that takes the
    /// lock between the two still refuses this one there, with the same sentence.
    ///
    /// Taken here means the lock was free at the moment of the question. Its hold has already been
    /// let go of and disposing it again does nothing.
    /// </remarks>
    RunLockTaking Ask();
}

/// <summary>What asking for the run lock came to.</summary>
/// <remarks>
/// 🔴 FOUR ANSWERS, BECAUSE "NOT TAKEN" HAS TWO MEANINGS THAT SEND A PERSON TO OPPOSITE PLACES.
/// Another run holding the lock means waiting for it. Failing to ask at all means something about
/// this machine, and the system's own words go with it. Telling a person another run is going when
/// none is would send them looking for a process that does not exist.
/// </remarks>
public sealed record RunLockTaking
{
    private RunLockTaking(RunLockAnswer answer, IDisposable? hold, string detail)
    {
        Answer = answer;
        Hold = hold;
        Detail = detail;
    }

    /// <summary>Which of the four answers it is.</summary>
    public RunLockAnswer Answer { get; }

    /// <summary>What to dispose to let the lock go. Present only when the run may go on.</summary>
    public IDisposable? Hold { get; }

    /// <summary>What the system said when the lock could not be asked for, or empty.</summary>
    public string Detail { get; }

    /// <summary>Whether the run may go on to create a device.</summary>
    public bool MayGoOn => Hold is not null;

    /// <summary>This run holds the lock until it disposes the hold.</summary>
    public static RunLockTaking Taken(IDisposable hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        return new(RunLockAnswer.Taken, hold, string.Empty);
    }

    /// <summary>There is nothing for a lock to guard, so the run goes on without one.</summary>
    /// <remarks>
    /// A process without administrator rights can create neither a device nor a monitor session,
    /// and the executor says so in its own first sentence. Answering "another run holds it" there
    /// would replace a true reason with a false one.
    /// </remarks>
    public static RunLockTaking NotNeeded() => new(RunLockAnswer.NotNeeded, NothingHeld.Instance, string.Empty);

    /// <summary>Another run on this machine holds the lock.</summary>
    public static RunLockTaking HeldByAnotherRun() => new(RunLockAnswer.HeldByAnotherRun, null, string.Empty);

    /// <summary>The lock could not be asked for at all.</summary>
    public static RunLockTaking CouldNotAsk(string detail) =>
        new(RunLockAnswer.CouldNotAsk, null, detail ?? string.Empty);

    private sealed class NothingHeld : IDisposable
    {
        public static readonly NothingHeld Instance = new();

        public void Dispose()
        {
        }
    }
}

/// <summary>The four answers a request for the run lock can get.</summary>
public enum RunLockAnswer
{
    /// <summary>This run holds the lock.</summary>
    Taken = 0,

    /// <summary>Nothing for the lock to guard - the process cannot create a device.</summary>
    NotNeeded = 1,

    /// <summary>Another run on this machine holds the lock.</summary>
    HeldByAnotherRun = 2,

    /// <summary>The system refused the question itself.</summary>
    CouldNotAsk = 3,
}
