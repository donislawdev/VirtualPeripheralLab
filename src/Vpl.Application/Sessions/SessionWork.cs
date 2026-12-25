using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>Carries out the requests of one manual session, on the one thread that touches its device.</summary>
/// <remarks>
/// 🔴 ONE THREAD FOR THE REQUESTS AND FOR WATCHING. Between requests it looks whether a fault that waited took
/// effect, so two changes never run at once and the journal cannot miss which came first.
/// </remarks>
internal sealed class SessionWork
{
    /// <summary>How long a look at the device can be put off by waiting for a request.</summary>
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Ctrl+C ends the input of a console a moment before the request to stop arrives, so the end of the input is
    /// not called that until this has passed.
    /// </summary>
    private static readonly TimeSpan BeforeCallingItTheEnd = TimeSpan.FromMilliseconds(300);

    private readonly SessionVoice voice;
    private readonly SessionUse use;
    private readonly SessionFaults faults;
    private readonly HeldDevice held;
    private readonly DeviceProperties device;
    private readonly ISessionStore store;
    private readonly Action<SessionState>? show;
    private readonly long readWhenReady;
    private readonly FaultCounters countersWhenReady;
    private int requestsDone;
    private IReadOnlyList<SessionStep> saved = [];

    public SessionWork(
        INarrator narrator,
        HeldDevice held,
        IDeviceWatch? watch,
        DeviceProperties device,
        SessionInstruments instruments,
        Action<SessionState>? show)
    {
        this.held = held;
        this.device = device;
        this.show = show;
        store = instruments.Store;
        voice = new SessionVoice(narrator);
        use = new SessionUse(voice, held, watch);
        faults = new SessionFaults(voice, held, use, instruments.Time);
        readWhenReady = held.Readings.MediumBytesRead;
        countersWhenReady = FaultCounters.ReadFrom(held.Guarded);
    }

    /// <summary>Takes requests until the session is over, and answers with the code they earned.</summary>
    public ExitCode Carry(ISessionInbox inbox, CancellationToken stop)
    {
        voice.SayWithLetter(
            SessionMessageKeys.DeviceReady, SessionMessageKeys.DeviceReadyWithoutLetter, faults.DriveLetter);
        use.SayIfNothingIsWatched();
        Show();

        while (NextRequest(inbox, stop) is not { Request: SessionRequest.Release })
        {
            if (stop.IsCancellationRequested)
            {
                break;
            }

            if (inbox.IsOver)
            {
                if (!stop.WaitHandle.WaitOne(BeforeCallingItTheEnd))
                {
                    Say(SessionMessageKeys.InputEnded);
                }

                break;
            }
        }

        if (!stop.IsCancellationRequested)
        {
            use.LookForTheLastTime();
        }

        SayWhatNeverStarted(stop.IsCancellationRequested);
        return voice.Code;
    }

    /// <summary>One turn: waits for a request, looks at the device, and carries the request out.</summary>
    /// <returns>The request, or null when none came.</returns>
    private SessionCommand? NextRequest(ISessionInbox inbox, CancellationToken stop)
    {
        SessionCommand? command = inbox.Next(BetweenLooks, stop);
        faults.Look();
        use.Look();

        if (stop.IsCancellationRequested)
        {
            return command;
        }

        // Before the request, because a person who asks a moment after the time was up saw it pass.
        faults.StartWhatIsDue();

        if (command is not null)
        {
            Do(command);
            requestsDone++;
        }

        Show();
        return command;
    }

    private void Do(SessionCommand command)
    {
        voice.Forget();

        switch (command.Request)
        {
            case SessionRequest.Refused when command.Refusal is { } refusal:
                voice.Fail(ExitCode.Usage, NarratorLine.Of(refusal.MessageKey, [.. refusal.Arguments]));
                break;
            case SessionRequest.SwitchOn when command.Fault is { } fault:
                faults.SwitchOn(fault);
                break;
            case SessionRequest.Cancel:
                faults.CallOff();
                break;
            case SessionRequest.MakeHealthy:
                faults.MakeHealthy();
                break;
            case SessionRequest.Save when command.Path is { } path:
                Save(path);
                break;
            default:
                Tell(command.Request);
                break;
        }
    }

    /// <summary>Carries out a request that changes nothing, because it only asks to be told something.</summary>
    private void Tell(SessionRequest request)
    {
        switch (request)
        {
            case SessionRequest.Status:
                voice.SayTheStatus(State());
                break;
            case SessionRequest.Programs:
                use.CatchUp();
                voice.SayTheUse(State());
                break;
            case SessionRequest.Help:
                voice.SayWhatCanBeAsked(device);
                break;
            case SessionRequest.Nothing or SessionRequest.Release:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), request, "A request nothing here carries out.");
        }
    }

    private void Save(string path)
    {
        if (WouldGoAwayWithTheDevice(path))
        {
            voice.Fail(ExitCode.Io, NarratorLine.Of(SessionMessageKeys.NotSavedOnTheDevice, path));
            return;
        }

        IReadOnlyList<SessionStep> steps = faults.Journal.Steps;
        SaveOutcome outcome = store.Save(
            path, SessionScenario.Compose(device, steps, SessionText.NameFrom(path), SessionText.DescriptionOf(steps)));

        if (!outcome.Saved)
        {
            voice.Fail(ExitCode.Io, NarratorLine.Of(SessionMessageKeys.NotSaved, path, outcome.Detail));
            return;
        }

        saved = [.. steps];

        if (steps.Count == 0)
        {
            Say(SessionMessageKeys.SavedWithoutFaults, outcome.Detail);
        }
        else
        {
            Say(SessionMessageKeys.Saved, SessionText.Of(steps.Count), outcome.Detail);
        }

        if (faults.Journal.EndsWithARepair)
        {
            Say(SessionMessageKeys.SavedWithoutTheRepair);
        }

        if (faults.Journal.LeftOut > 0)
        {
            Say(SessionMessageKeys.SavedWithoutEarlier, SessionText.Of(faults.Journal.LeftOut));
        }
    }

    /// <remarks>The new drive is the first thing a person sees in the dialog, and everything on it is gone after the release.</remarks>
    private bool WouldGoAwayWithTheDevice(string path) =>
        faults.DriveLetter is { } letter
        && Path.GetPathRoot(path)?.Contains($"{letter}:", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>A fault somebody asked for and never got is said, and a command that asked for it did not succeed.</summary>
    private void SayWhatNeverStarted(bool interrupted)
    {
        if (faults.WhatWaits is not { } fault)
        {
            return;
        }

        var line = NarratorLine.Of(SessionMessageKeys.StillWaiting, SessionText.Of(fault));

        if (interrupted)
        {
            voice.Say(line);
        }
        else
        {
            voice.Fail(ExitCode.FaultNotInjected, line);
        }
    }

    private void Say(string key, params object?[] arguments) => voice.Say(NarratorLine.Of(key, arguments));

    private void Show() => show?.Invoke(State());

    private SessionState State()
    {
        long written = held.Guarded.MediumBytesWritten;

        return new SessionState(
            faults.Acting,
            faults.Wait(written),
            faults.IsPulledOut,
            faults.DriveLetter,
            written - faults.WrittenWhenReady,
            held.Readings.MediumBytesRead - readWhenReady,
            FaultCounters.ReadFrom(held.Guarded).Since(countersWhenReady),
            faults.Journal.Steps.Count,
            faults.Journal.LeftOut,
            requestsDone,
            faults.Journal.Steps.Count > 0 && !faults.Journal.Steps.SequenceEqual(saved),
            voice.Trouble,
            use.Now,
            use.News,
            use.Lost);
    }
}
