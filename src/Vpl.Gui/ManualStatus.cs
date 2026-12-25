using Vpl.Application.Sessions;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>How the device is doing, as one colour of the mark beside the words.</summary>
public enum DeviceTone
{
    /// <summary>It works properly.</summary>
    Healthy,

    /// <summary>Something is wrong with it, because the person asked for that.</summary>
    Faulty,

    /// <summary>It is being created or released.</summary>
    Changing,
}

/// <summary>What the card at the top of the manual screen says while there is a device.</summary>
/// <param name="Tone">The colour of the mark. The headline says the same in words.</param>
/// <param name="Headline">How the device is.</param>
/// <param name="Note">What that means for the person.</param>
/// <param name="Drive">The drive letter in words, or null while there is no drive.</param>
/// <param name="Waiting">The fault that waits, or null.</param>
/// <param name="IsPulledOut">Whether the button that repairs plugs the device back in.</param>
/// <param name="CanRepair">Whether there is anything to repair and nothing is under way.</param>
/// <param name="CanSwitchOn">Whether another fault can be asked for.</param>
/// <param name="CanRelease">Whether the device can be asked to go.</param>
public sealed record ManualStatus(
    DeviceTone Tone,
    string Headline,
    string Note,
    string? Drive = null,
    string? Waiting = null,
    bool IsPulledOut = false,
    bool CanRepair = false,
    bool CanSwitchOn = false,
    bool CanRelease = false)
{
    /// <summary>Reads the card out of the session.</summary>
    /// <param name="state">What the session last said, or null before the device is ready.</param>
    /// <param name="phase">How far the session is.</param>
    /// <param name="isBusy">Whether something asked for has not been done yet.</param>
    /// <param name="releaseAsked">Whether the device was already asked to go.</param>
    /// <param name="culture">The language of the window.</param>
    public static ManualStatus Of(SessionState? state, RunPhase phase, bool isBusy, bool releaseAsked, string culture)
    {
        if (releaseAsked || phase == RunPhase.ReleasingDevice)
        {
            return new ManualStatus(
                DeviceTone.Changing, Text(ManualStrings.StateReleasing), Text(ManualStrings.StateReleasingNote));
        }

        if (state is null)
        {
            return new ManualStatus(
                DeviceTone.Changing, Text(ManualStrings.StateCreating), Text(ManualStrings.StateCreatingNote), CanRelease: true);
        }

        bool isHealthy = state is { IsPulledOut: false, Acting: null };
        (string headline, string note) = state switch
        {
            { IsPulledOut: true } => (Text(ManualStrings.StateOut), Text(ManualStrings.StateOutNote)),
            { Acting: { } fault } => (
                UiStrings.Render(ManualStrings.StateActing, culture, SessionText.Of(fault)),
                Text(ManualStrings.EffectOf(fault.Name))),
            { Waiting: not null } => (Text(ManualStrings.StateHealthy), Text(ManualStrings.StateWaitingNote)),
            _ => (Text(ManualStrings.StateHealthy), Text(ManualStrings.StateHealthyNote)),
        };

        return new ManualStatus(
            isHealthy ? DeviceTone.Healthy : DeviceTone.Faulty,
            headline,
            note,
            state.IsPulledOut ? null : DriveOf(state.DriveLetter, culture),
            state.Waiting is { } wait ? WaitOf(wait, culture) : null,
            state.IsPulledOut,
            CanRepair: !isBusy && !isHealthy,
            CanSwitchOn: !isBusy && !state.IsPulledOut,
            CanRelease: true);

        string Text(string key) => UiStrings.Render(key, culture);
    }

    private static string DriveOf(char? letter, string culture) => letter is { } known
        ? UiStrings.Render(ManualStrings.DriveIs, culture, known)
        : UiStrings.Render(ManualStrings.DriveWithoutLetter, culture);

    private static string WaitOf(SessionWait wait, string culture) => wait.BytesLeft is { } bytes
        ? UiStrings.Render(ManualStrings.WaitsForBytes, culture, SessionText.Of(wait.Fault), SizeText.Of(bytes, culture))
        : UiStrings.Render(SessionMessageKeys.StatusWaitsForSeconds, culture, SessionText.Of(wait.Fault), SessionText.Of(wait.SecondsLeft ?? 0));
}
