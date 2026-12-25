using Vpl.Application.Devices;
using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>The faults of one manual session: which acts, which waits, and what each request changes.</summary>
/// <remarks>
/// What a request did is judged by asking the device, never by remembering what was asked of it. A fault can take
/// effect between two looks, and one that failed may have ended the one before it.
///
/// One thread uses it, the one that takes the requests.
/// </remarks>
internal sealed class SessionFaults
{
    private readonly SessionVoice voice;
    private readonly HeldDevice held;
    private readonly SessionUse use;
    private readonly TimeProvider time;

    private ControlReading seen = ControlReading.Healthy;
    private FaultByHand? acting;
    private (FaultByHand Fault, long AtBytes)? waitingForBytes;
    private (FaultByHand Fault, long AskedAt)? waitingForSeconds;

    public SessionFaults(SessionVoice voice, HeldDevice held, SessionUse use, TimeProvider time)
    {
        this.voice = voice;
        this.held = held;
        this.use = use;
        this.time = time;
        WrittenWhenReady = held.Guarded.MediumBytesWritten;
        Journal = new SessionJournal(WrittenWhenReady);
        ReadTheLetter();
    }

    /// <summary>How much had been written to the device by the time a person could use it.</summary>
    public long WrittenWhenReady { get; }

    /// <summary>What a saved scenario would hold.</summary>
    public SessionJournal Journal { get; }

    /// <summary>The fault that acts, or null on a device with nothing wrong with it.</summary>
    public FaultByHand? Acting => acting;

    /// <summary>The fault that waits for its moment.</summary>
    public FaultByHand? WhatWaits => waitingForBytes?.Fault ?? waitingForSeconds?.Fault;

    /// <summary>Whether the device is away.</summary>
    public bool IsPulledOut => seen.IsPulledOut;

    /// <summary>The device's letter, or null when it has none or is away.</summary>
    public char? DriveLetter { get; private set; }

    // ----- switching on ------------------------------------------------------------------

    /// <summary>Switches a fault on, now or when its moment comes, in the place of what waited.</summary>
    public void SwitchOn(FaultByHand fault)
    {
        if (fault.Moment.SecondsLater == 0)
        {
            Begin(fault);
            return;
        }

        // Called off now and not when the seconds are over: the bytes it waits for would come while they pass.
        ControlOutcome calledOff = CallOffWhatWaits();

        if (!calledOff.Succeeded)
        {
            CouldNotSwitchOn(fault, calledOff.MessageKey);
            return;
        }

        waitingForSeconds = (fault, time.GetTimestamp());
        Say(SessionMessageKeys.FaultWaitsForSeconds, SessionText.Of(fault), SessionText.Of(fault.Moment.SecondsLater));
    }

    /// <summary>Switches on the fault whose seconds are over.</summary>
    public void StartWhatIsDue()
    {
        if (waitingForSeconds is not { } due || SecondsLeft(due) > 0)
        {
            return;
        }

        waitingForSeconds = null;
        Begin(due.Fault);
    }

    /// <summary>Hands the fault to the device, to act at once or after its bytes.</summary>
    private void Begin(FaultByHand fault)
    {
        ControlOutcome calledOff = CallOffWhatWaits();

        if (!calledOff.Succeeded)
        {
            CouldNotSwitchOn(fault, calledOff.MessageKey);
            return;
        }

        FaultByHand? before = acting;
        long written = held.Guarded.MediumBytesWritten;
        long later = fault.Moment.BytesLater;
        long atBytes = written + later;

        ControlOutcome outcome = held.Control.SwitchOn(
            held.Created.Device,
            new FaultScheduleEntry(
                later == 0 ? 0 : atBytes,
                fault.Kind,
                fault.Parameters,
                fault.Frequency,
                CoordinateDraw.KeyFor(SessionScenario.Seed, Journal.NumberOfTheNext(atBytes))));

        if (!outcome.Succeeded)
        {
            CouldNotSwitchOn(fault, outcome.MessageKey);
            return;
        }

        Journal.AnotherWasAskedFor(written);

        if (later == 0)
        {
            Acts(fault, held.Guarded.FaultFiredAtBytes is [>= 0 and var fired, ..] ? fired : written);
            return;
        }

        waitingForBytes = (fault, atBytes);
        ReadTheState();

        if (before is not null && FaultBehaviour.EndsTheSchedule(before.Kind))
        {
            Say(SessionMessageKeys.FaultTakenBackFirst, SessionText.Of(before));
        }

        Say(SessionMessageKeys.FaultWaitsForBytes, SessionText.Of(fault), SessionText.Of(later));
    }

    private void Acts(FaultByHand fault, long atBytes)
    {
        acting = fault;
        use.SomethingChanges();
        Journal.TookEffect(fault, atBytes);
        ReadTheState();

        if (seen.IsPulledOut)
        {
            Say(SessionMessageKeys.DeviceIsOut, fault.Name);
        }
        else if (fault.Moment.BytesLater > 0)
        {
            Say(SessionMessageKeys.FaultActsSinceBytes, SessionText.Of(fault), SessionText.Of(atBytes - WrittenWhenReady));
        }
        else
        {
            Say(SessionMessageKeys.FaultActs, SessionText.Of(fault));
        }

        if (fault.Kind == FaultKind.SilentCorruption)
        {
            Say(SessionMessageKeys.CorruptionIsAtTheEnd);
        }
    }

    /// <summary>Says why, and whether the fault before it still acts.</summary>
    private void CouldNotSwitchOn(FaultByHand fault, string? why)
    {
        bool oneActed = acting is not null;
        voice.Fail(
            ExitCode.FaultNotInjected,
            NarratorLine.Of(SessionMessageKeys.FaultNotSwitchedOn, SessionText.Of(fault)),
            NarratorLine.Of(why ?? string.Empty));
        ReadTheState();

        if (acting is null && Journal.Steps.Count > 0)
        {
            Journal.MadeHealthy(held.Guarded.MediumBytesWritten);
        }

        if (oneActed && acting is null)
        {
            Say(SessionMessageKeys.NothingActs);
        }
    }

    /// <summary>Looks whether the fault that waited for its bytes took effect since the last look.</summary>
    public void Look()
    {
        ReadTheState();

        if (waitingForBytes is not { } waited || seen.Waiting is not null)
        {
            return;
        }

        waitingForBytes = null;

        if (seen.Problem is { } problem)
        {
            CouldNotSwitchOn(waited.Fault, problem);
        }
        else
        {
            // The byte it waited for, not the one it was seen at, so that a saved scenario waits for the same one.
            Acts(waited.Fault, waited.AtBytes);
        }
    }

    // ----- taking back -------------------------------------------------------------------

    /// <summary>Calls off the fault that waits, at a person's request.</summary>
    public void CallOff()
    {
        if (WhatWaits is null)
        {
            Say(SessionMessageKeys.NothingWaits);
            return;
        }

        ControlOutcome outcome = CallOffWhatWaits();

        if (!outcome.Succeeded)
        {
            CouldNot(outcome);
        }
    }

    /// <summary>
    /// Calls off the fault that waits and says so. One that took effect since the last look is said to act instead,
    /// because it does.
    /// </summary>
    private ControlOutcome CallOffWhatWaits()
    {
        // Nothing can be asked of a device that is away, and the device itself says so.
        if (WhatWaits is null && !seen.IsPulledOut)
        {
            return ControlOutcome.Success;
        }

        ControlOutcome outcome = held.Control.CallOff(held.Created.Device);

        if (!outcome.Succeeded)
        {
            return outcome;
        }

        if (waitingForBytes is not null && held.Guarded.FaultFiredAtBytes is [>= 0, ..])
        {
            Look();
        }

        SayItWillNotStart();
        return outcome;
    }

    private void SayItWillNotStart()
    {
        if (WhatWaits is { } fault)
        {
            waitingForBytes = null;
            waitingForSeconds = null;
            Say(SessionMessageKeys.FaultCalledOff, SessionText.Of(fault));
        }
    }

    /// <summary>Takes back what the faults did.</summary>
    public void MakeHealthy()
    {
        if (acting is null && !seen.IsPulledOut && WhatWaits is null)
        {
            Say(SessionMessageKeys.AlreadyHealthy);
            return;
        }

        bool wasOut = seen.IsPulledOut;

        if (wasOut)
        {
            use.BeforeTheReturn();
        }

        ControlOutcome outcome = held.Control.MakeHealthy(held.Created.Device);

        if (!wasOut)
        {
            // Once the device is well again and not before, so that nobody waits for the repair itself.
            use.CatchUp();
        }

        SayItWillNotStart();
        ReadTheState();

        if (!outcome.Succeeded)
        {
            CouldNot(outcome);
            return;
        }

        Journal.MadeHealthy(held.Guarded.MediumBytesWritten);
        use.SomethingChanges();

        if (wasOut)
        {
            ReadTheLetter();
            voice.SayWithLetter(SessionMessageKeys.DeviceBack, SessionMessageKeys.DeviceBackWithoutLetter, DriveLetter);
            use.AfterTheReturn();
        }
        else
        {
            Say(SessionMessageKeys.DeviceHealthy);
        }
    }

    private void CouldNot(ControlOutcome outcome) => voice.Fail(
        ExitCode.Runtime, NarratorLine.Of(SessionMessageKeys.RequestFailed), NarratorLine.Of(outcome.MessageKey ?? string.Empty));

    // ----- how the device is -------------------------------------------------------------

    /// <summary>What is left of the wait, or null when nothing waits.</summary>
    public SessionWait? Wait(long written)
    {
        if (waitingForBytes is { } bytes)
        {
            return new SessionWait(bytes.Fault, Math.Max(0, bytes.AtBytes - written), null);
        }

        return waitingForSeconds is { } seconds
            ? new SessionWait(seconds.Fault, null, SecondsLeft(seconds))
            : null;
    }

    private void ReadTheState()
    {
        seen = held.Control.Read(held.Created.Device);

        if (seen.IsPulledOut)
        {
            DriveLetter = null;
        }
        else if (seen.Acting == FaultKind.None)
        {
            acting = null;
        }
    }

    /// <summary>Asked only when it can have changed: Windows takes long over the answer to ask at every look.</summary>
    private void ReadTheLetter() => DriveLetter = held.Readings.AssignedDriveLetter;

    private void Say(string key, params object?[] arguments) => voice.Say(NarratorLine.Of(key, arguments));

    private int SecondsLeft((FaultByHand Fault, long AskedAt) waited) =>
        Math.Max(0, (int)Math.Ceiling(waited.Fault.Moment.SecondsLater - time.GetElapsedTime(waited.AskedAt).TotalSeconds));
}
