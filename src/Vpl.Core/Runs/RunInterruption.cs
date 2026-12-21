namespace Vpl.Core.Runs;

/// <summary>Who asked the run to end from outside.</summary>
public enum InterruptionSource
{
    /// <summary>Ctrl+C or Ctrl+Break. Ends with 130.</summary>
    Person,

    /// <summary>The console closing or the system shutting down. Ends with 143.</summary>
    System,
}

/// <summary>Where a run is in the life of its device.</summary>
public enum RunPhase
{
    /// <summary>Nothing exists yet that would have to be undone.</summary>
    BeforeDevice,

    /// <summary>The executor is creating the device and cannot be stopped halfway.</summary>
    CreatingDevice,

    /// <summary>The device exists and the run is using it, or the application is.</summary>
    HoldingDevice,

    /// <summary>The device is being put down.</summary>
    ReleasingDevice,
}

/// <summary>What the surface does about a request to end the run.</summary>
public enum InterruptionResponse
{
    /// <summary>End the process now with the interruption's code. There is nothing to undo.</summary>
    EndNow,

    /// <summary>Let the creation finish, then release and report.</summary>
    FinishCreatingFirst,

    /// <summary>End the application, release the device, report.</summary>
    StopTheRun,

    /// <summary>The release is already running and must not be cut short.</summary>
    KeepReleasing,

    /// <summary>A request in a phase that has already answered one.</summary>
    AlreadyStopping,
}

/// <summary>
/// A request from outside to end the run, and what to do about it given the phase.
/// </summary>
/// <remarks>
/// 🔴 THE DECISION LIVES HERE AND THE SURFACE ONLY CARRIES IT OUT - ADR-57. The command
/// line is where the signal arrives, on a thread of the system's choosing, and it is also
/// the one place no test can reach without a real device. So the part that can be wrong -
/// which phase answers how, and which code the run ends with - is a type with no console in
/// it, and the surface is left with printing a sentence and doing what it is told.
///
/// 🔴 THE FLAG IS STICKY, NOT AN EVENT. The system delivers Ctrl+C to the processes on a
/// console one after another, and the application under test shares the console. Measured
/// with the W11 instrument on the test machine: the child ended from the signal BEFORE the
/// parent's handler had run. A run that only reacted in the moment would see its
/// application finish, release normally and end with an ordinary code - so the code is
/// decided from this flag after the release, whatever phase the request arrived in.
///
/// ⚠️ PHASES ONLY MOVE FORWARD AND ONLY THE RUN MOVES THEM. A request never changes the
/// phase. Entering creation or holding is refused once a request has arrived, which closes
/// the window between "the handler decided there is nothing to undo" and "the run started
/// creating something".
/// </remarks>
public sealed class RunInterruption : IDisposable
{
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stop = new();
    private RunPhase phase = RunPhase.BeforeDevice;
    private RunPhase? requestedDuring;
    private InterruptionSource? source;

    /// <summary>Cancelled on the first request, in any phase.</summary>
    /// <remarks>
    /// What the launcher listens to. It is cancelled outside the lock, because cancelling
    /// runs the launcher's callback - ending a process tree - on the requesting thread, and
    /// that must not hold up the run asking which phase it is in.
    /// </remarks>
    public CancellationToken StopRequested => this.stop.Token;

    /// <summary>The phase the run last entered.</summary>
    public RunPhase Phase
    {
        get
        {
            lock (this.gate)
            {
                return this.phase;
            }
        }
    }

    /// <summary>The phase the first request arrived in, or null when none arrived.</summary>
    /// <remarks>
    /// 🔴 THE SAME RACE AS THE STICKY FLAG, SEEN FROM THE APPLICATION'S SIDE. Measured on the
    /// test machine (W11, console closed): the application died of the signal before our
    /// handler ran, so the launcher saw an ordinary end and the run called the code the
    /// application's own. Unlike the phase, this stays where the request found the run, so
    /// that after the release the surface can tell "it ended while we held the device and
    /// were being stopped" from "the request came once it had already finished".
    /// </remarks>
    public RunPhase? RequestedDuring
    {
        get
        {
            lock (this.gate)
            {
                return this.requestedDuring;
            }
        }
    }

    /// <summary>The code the run ends with because of a request, or null when none arrived.</summary>
    /// <remarks>
    /// The first request decides it. A person pressing Ctrl+C and then closing the window
    /// interrupted the run. The close only shortened the time left to clean up.
    /// </remarks>
    public ExitCode? ExitCode
    {
        get
        {
            lock (this.gate)
            {
                return this.source switch
                {
                    InterruptionSource.Person => Core.ExitCode.Interrupted,
                    InterruptionSource.System => Core.ExitCode.Terminated,
                    _ => null,
                };
            }
        }
    }

    /// <summary>Records a request and says what the surface should do about it.</summary>
    /// <param name="from">Who asked.</param>
    /// <param name="announce">
    /// Says the response - the surface's sentence - and is called before anything is stopped.
    /// Null when nobody would read the sentence.
    /// </param>
    /// <remarks>
    /// 🔴 THE SENTENCE BEFORE THE STOP - OBS-111. Cancelling runs the launcher's callback, which
    /// ends the application's process tree on this thread, and the run notices that and says so.
    /// When the surface said its sentence only after this returned, the run's "the application was
    /// ended because the run was stopped" could come first - measured 2026-11-30 on the test
    /// machine, both closes of the run window in that order. So the response is decided, then
    /// announced, and only then acted on. The order is kept here rather than left to each surface,
    /// because a surface that announced first would have to stop second, and one that forgot to
    /// would leave the application running.
    ///
    /// ⚠️ THE STOP DOES NOT DEPEND ON THE SENTENCE. A failing announcement still cancels, and its
    /// exception then reaches the caller - a sentence lost is worth saying, an application left
    /// running because of it is not a trade anybody asked for.
    /// </remarks>
    public InterruptionResponse Request(InterruptionSource from, Action<InterruptionResponse>? announce = null)
    {
        bool first;
        InterruptionResponse response;

        lock (this.gate)
        {
            first = this.source is null;
            this.source ??= from;
            this.requestedDuring ??= this.phase;

            response = this.phase switch
            {
                RunPhase.BeforeDevice => InterruptionResponse.EndNow,
                RunPhase.CreatingDevice when first => InterruptionResponse.FinishCreatingFirst,
                RunPhase.HoldingDevice when first => InterruptionResponse.StopTheRun,
                RunPhase.ReleasingDevice => InterruptionResponse.KeepReleasing,
                _ => InterruptionResponse.AlreadyStopping,
            };
        }

        try
        {
            announce?.Invoke(response);
        }
        finally
        {
            if (first)
            {
                this.stop.Cancel();
            }
        }

        return response;
    }

    /// <summary>Moves the run into a phase, unless a request already asked it to end.</summary>
    /// <returns>
    /// False when the phase was refused. Releasing is never refused - it is the phase a
    /// request is asking for.
    /// </returns>
    public bool TryEnter(RunPhase next)
    {
        lock (this.gate)
        {
            if (next != RunPhase.ReleasingDevice && this.source is not null)
            {
                return false;
            }

            this.phase = next;
            return true;
        }
    }

    /// <summary>The translation key for the sentence that goes with a response.</summary>
    public static string MessageKeyFor(InterruptionResponse response) => response switch
    {
        InterruptionResponse.EndNow => RunMessageKeys.InterruptedBeforeDevice,
        InterruptionResponse.FinishCreatingFirst => RunMessageKeys.InterruptedWhileCreating,
        InterruptionResponse.StopTheRun => RunMessageKeys.InterruptedWhileHolding,
        InterruptionResponse.KeepReleasing => RunMessageKeys.InterruptedWhileReleasing,
        InterruptionResponse.AlreadyStopping => RunMessageKeys.InterruptedAgain,
        _ => throw new ArgumentOutOfRangeException(nameof(response), response, "No sentence for this response."),
    };

    /// <inheritdoc/>
    public void Dispose() => this.stop.Dispose();
}
