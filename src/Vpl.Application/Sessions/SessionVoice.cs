using Vpl.Application.Narration;
using Vpl.Core;
using Vpl.Core.Devices;
using Vpl.Core.Observation;
using Vpl.Core.Sessions;

namespace Vpl.Application.Sessions;

/// <summary>Says how a manual session goes, and keeps the code its failures earned.</summary>
internal sealed class SessionVoice(INarrator narrator)
{
    /// <summary>The code the session ends with, as far as the requests decide it.</summary>
    /// <remarks>
    /// The first thing that went wrong decides. Only a fault that never acted gives way to what came after it,
    /// because every command puts a request it could not carry out before one that had no effect.
    /// </remarks>
    public ExitCode Code { get; private set; } = ExitCode.Ok;

    /// <summary>What was said about the last thing that failed, until something else is asked for.</summary>
    public IReadOnlyList<NarratorLine> Trouble { get; private set; } = [];

    /// <summary>Something else is asked for, so the trouble before it is over.</summary>
    public void Forget() => Trouble = [];

    /// <summary>Says one line.</summary>
    public void Say(NarratorLine line) => narrator.Say(line);

    /// <summary>Says what went wrong and why, and remembers that it did.</summary>
    public void Fail(ExitCode earned, params NarratorLine[] why)
    {
        Trouble = why;

        foreach (NarratorLine line in why)
        {
            Say(line);
        }

        if (Code is ExitCode.Ok or ExitCode.FaultNotInjected)
        {
            Code = earned;
        }
    }

    /// <summary>One of two sentences about the same thing, by whether there is a letter to name.</summary>
    public void SayWithLetter(string withLetter, string withoutLetter, char? driveLetter) =>
        Say(driveLetter is { } letter ? NarratorLine.Of(withLetter, letter) : NarratorLine.Of(withoutLetter));

    /// <summary>Everything that can be asked of this device, for a person who types.</summary>
    public void SayWhatCanBeAsked(DeviceProperties device)
    {
        Say(NarratorLine.Of(SessionMessageKeys.HelpFaults));

        foreach (string fault in SessionText.FaultsFor(device))
        {
            Say(NarratorLine.Verbatim("  " + fault));
        }

        Say(NarratorLine.Of(
            SessionMessageKeys.HelpMoments,
            SessionText.Of(FaultMoment.LargestSeconds),
            SessionText.Of(FaultMoment.LargestBytes)));
        Say(NarratorLine.Of(SessionMessageKeys.HelpRequests));
    }

    /// <summary>The whole state, for a person who asked for it.</summary>
    public void SayTheStatus(SessionState now)
    {
        Say(HowItIs(now));

        if (now.Waiting is { } wait)
        {
            Say(WhatItWaitsFor(wait));
        }

        Say(NarratorLine.Of(
            SessionMessageKeys.StatusTraffic, SessionText.Of(now.BytesWritten), SessionText.Of(now.BytesRead)));
        Say(NarratorLine.Of(
            SessionMessageKeys.StatusEffects,
            SessionText.Of(now.Counters.RefusedOperations),
            SessionText.Of(now.Counters.DelayedOperations),
            SessionText.Of(now.Counters.AlteredBytes),
            SessionText.Of(now.Counters.UnflushedBytes)));
    }

    /// <summary>Everything known about the programs on the device, for a person who asked for it.</summary>
    public void SayTheUse(SessionState now)
    {
        DeviceUseReading use = now.Use;

        if (!use.IsWatching)
        {
            Say(NarratorLine.Of(SessionMessageKeys.NotWatched, use.Problem));
        }
        else if (use.MissedSome)
        {
            Say(NarratorLine.Of(SessionMessageKeys.WatchedInPart));
        }

        Say(NarratorLine.Of(use.Programs.Count == 0 ? SessionMessageKeys.NobodyUsedIt : SessionMessageKeys.ProgramsHeading));

        foreach (ProgramOnDevice program in use.Programs)
        {
            Say(NarratorLine.Of(
                SessionMessageKeys.ProgramLine,
                SessionText.Program(program.Name),
                SessionText.Of(program.BytesWritten),
                SessionText.Of(program.BytesRead),
                SessionText.Of(program.Failed)));
        }

        if (use.Troubles.Count > 0)
        {
            Say(NarratorLine.Of(SessionMessageKeys.TroublesHeading));
        }

        foreach (DeviceTrouble trouble in use.Troubles)
        {
            Say(NarratorLine.Of(SessionMessageKeys.TroubleLine, SessionText.Of(trouble)));
        }

        if (use.NotListed > 0)
        {
            Say(NarratorLine.Of(SessionMessageKeys.NotAllListed, SessionText.Of(use.NotListed)));
        }

        if (now.LostFiles.Count > 0)
        {
            Say(NarratorLine.Of(SessionMessageKeys.LostHeading, string.Join(", ", now.LostFiles)));
        }
    }

    private static NarratorLine HowItIs(SessionState now)
    {
        if (now.IsPulledOut)
        {
            return NarratorLine.Of(SessionMessageKeys.StatusOut);
        }

        return now.Acting is { } fault
            ? NarratorLine.Of(SessionMessageKeys.StatusActing, SessionText.Of(fault))
            : NarratorLine.Of(SessionMessageKeys.StatusHealthy);
    }

    private static NarratorLine WhatItWaitsFor(SessionWait wait) => wait.BytesLeft is { } bytes
        ? NarratorLine.Of(SessionMessageKeys.StatusWaitsForBytes, SessionText.Of(wait.Fault), SessionText.Of(bytes))
        : NarratorLine.Of(
            SessionMessageKeys.StatusWaitsForSeconds,
            SessionText.Of(wait.Fault),
            SessionText.Of(wait.SecondsLeft.GetValueOrDefault()));
}
