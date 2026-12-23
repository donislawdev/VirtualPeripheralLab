using System.Runtime.Versioning;
using System.Security.Principal;
using Vpl.Core.Runs;

namespace Vpl.Adapters.Observation;

/// <summary>The run lock as a named system mutex, one per machine - runLock in the glossary.</summary>
/// <remarks>
/// 🔴 A MUTEX, BECAUSE A KILLED PROCESS MUST NOT KEEP THE LOCK - ADR-62, A3. The system marks a
/// mutex its owner died holding as abandoned and hands it to the next taker, so a run ended by
/// Task Manager or a power cut costs the next run nothing. A semaphore would stay taken for good.
///
/// 🔴 HELD BY A THREAD OF ITS OWN, BECAUSE A MUTEX BELONGS TO THE THREAD THAT TOOK IT. The window
/// that creates a device takes the lock on a worker and lets it go from the interface thread, or
/// from the last resort while the process ends - and releasing a mutex from any thread but its
/// owner throws. One small thread per held lock takes it, waits to be told, and lets it go.
///
/// In the Global namespace, so a run in another session of the same machine is refused too: the
/// iSCSI port and the trace session are machine wide.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class MachineRunLock : IRunLock
{
    /// <summary>The mutex's name. Fixed, like the trace session it protects.</summary>
    public const string MutexName = @"Global\VirtualPeripheralLab.RunLock";

    private readonly string name;
    private readonly Func<bool> mayCreateADevice;

    /// <summary>The lock every surface takes.</summary>
    public MachineRunLock()
        : this(MutexName, IsAdministrator)
    {
    }

    /// <summary>A lock under another name, for a test that must not meet a real run.</summary>
    /// <param name="name">The mutex's name.</param>
    /// <param name="mayCreateADevice">Whether this process could create a device at all.</param>
    public MachineRunLock(string name, Func<bool> mayCreateADevice)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(mayCreateADevice);

        this.name = name;
        this.mayCreateADevice = mayCreateADevice;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 🔴 ASKED ABOUT RIGHTS FIRST. Creating a name in the Global namespace needs a privilege
    /// administrators have and other accounts do not, so without the rights the system refuses
    /// with "access denied" whether another run is going or not. The executor's own first sentence
    /// already says a device needs administrator rights - the true reason - and a lock answering
    /// "another run holds it" there would replace it with a false one.
    /// </remarks>
    public RunLockTaking TryTake()
    {
        if (!mayCreateADevice())
        {
            return RunLockTaking.NotNeeded();
        }

        return MutexHolder.TryTake(name);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A real taking, let go of at once: a mutex cannot be asked whether it is free without being
    /// waited on. For that moment the lock is held, so a run whose own TryTake falls inside it is
    /// refused - the same as losing to this run a moment later, which is where a run given consent
    /// in advance goes next.
    /// </remarks>
    public RunLockTaking Ask()
    {
        RunLockTaking taking = TryTake();
        taking.Hold?.Dispose();
        return taking;
    }

    private static bool IsAdministrator()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>One held lock: the thread that owns the mutex and the signal that lets it go.</summary>
    private sealed class MutexHolder : IDisposable
    {
        private readonly ManualResetEventSlim letGo = new(false);
        private readonly Thread owner;
        private int disposed;

        private MutexHolder(Thread owner)
        {
            this.owner = owner;
        }

        public static RunLockTaking TryTake(string name)
        {
            using var answered = new ManualResetEventSlim(false);
            RunLockAnswer answer = RunLockAnswer.CouldNotAsk;
            string detail = string.Empty;
            MutexHolder? holder = null;

            var thread = new Thread(() =>
            {
                Mutex? mutex = null;
                bool owned = false;

                try
                {
                    mutex = new Mutex(initiallyOwned: false, name);

                    try
                    {
                        owned = mutex.WaitOne(TimeSpan.Zero);
                    }
                    catch (AbandonedMutexException)
                    {
                        // The run that held it ended without letting go. Ours now, and nothing it
                        // guarded is being used: its trace session is an orphan to clean up.
                        owned = true;
                    }

                    answer = owned ? RunLockAnswer.Taken : RunLockAnswer.HeldByAnotherRun;
                }
                catch (UnauthorizedAccessException)
                {
                    // With administrator rights this means the name exists under a security
                    // descriptor we may not open. Another run's as a rule, though any program may
                    // take a name like this one: it can keep a run from starting, and nothing more.
                    answer = RunLockAnswer.HeldByAnotherRun;
                }
#pragma warning disable CA1031 // everything: a throw leaving this thread would end the process
                catch (Exception failure)
#pragma warning restore CA1031
                {
                    // 🔴 EVERYTHING, AND ONLY HERE. An exception leaving this thread would end the
                    // process, so every other failure - a name taken by an object of another kind,
                    // the system out of handles - becomes an answer with the system's own words.
                    answer = RunLockAnswer.CouldNotAsk;
                    detail = failure.Message;
                }
                finally
                {
                    answered.Set();
                }

                if (owned)
                {
                    holder!.letGo.Wait();
                    mutex!.ReleaseMutex();
                }

                mutex?.Dispose();
            })
            {
                IsBackground = true,
                Name = "vpl run lock",
            };

#pragma warning disable CA2000 // the answer carries it to the run when the lock is taken, and otherwise its thread has ended and it holds nothing
            holder = new MutexHolder(thread);
#pragma warning restore CA2000
            thread.Start();
            answered.Wait();

            return answer switch
            {
                RunLockAnswer.Taken => RunLockTaking.Taken(holder),
                RunLockAnswer.HeldByAnotherRun => RunLockTaking.HeldByAnotherRun(),
                _ => RunLockTaking.CouldNotAsk(detail),
            };
        }

        /// <summary>Lets the lock go and waits until it has gone. A second call does nothing.</summary>
        /// <remarks>
        /// Waited for, so that a run which ends and a run which starts right after it in the same
        /// process - a window creating a second device - never meet a lock that is still being
        /// let go of.
        /// </remarks>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            letGo.Set();

            if (Thread.CurrentThread != owner)
            {
                owner.Join();
            }
        }
    }
}
