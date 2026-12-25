using Vpl.Adapters.Iscsi;
using Vpl.Application.Sessions;
using Vpl.Core.Observation;
using Vpl.Core.Sessions;

namespace Vpl.Cli;

/// <summary>What `vpl device hold` says, kept beside the catalogue it is a part of.</summary>
/// <remarks>
/// Read by somebody who watches another program at the same time, so each sentence says what is true now and,
/// where something has to be done, the word to type.
/// </remarks>
internal static class SessionMessages
{
    /// <summary>Adds these sentences to a catalogue. A key that is there already is a mistake, and ends the program.</summary>
    /// <param name="catalogue">The catalogue.</param>
    public static Dictionary<string, string> AddedTo(Dictionary<string, string> catalogue)
    {
        foreach ((string key, string sentence) in Sentences)
        {
            catalogue.Add(key, sentence);
        }

        return catalogue;
    }

    private static readonly Dictionary<string, string> Sentences = new(StringComparer.Ordinal)
    {
        [SessionMessageKeys.DeviceReady] =
            "The device is ready: drive {0}:. It works properly until you switch a fault on. Type the name of a "
            + "fault, for example write-error, or help to see everything you can type.",
        [SessionMessageKeys.DeviceReadyWithoutLetter] =
            "The device is ready, but it has no drive letter, so most programs cannot save files on it. Type the "
            + "name of a fault, for example write-error, or help to see everything you can type.",
        [SessionMessageKeys.InputEnded] =
            "There are no more commands to read, so the device is released now.",
        [SessionMessageKeys.FaultActs] =
            "{0} is on.",
        [SessionMessageKeys.FaultActsSinceBytes] =
            "{0} is on. It started once {1} bytes had been written since the device was ready.",
        [SessionMessageKeys.CorruptionIsAtTheEnd] =
            "Only the very end of the device gives back other data. On exFAT that is the file that fills the drive "
            + "completely. On FAT32 and NTFS no file lies there.",
        [SessionMessageKeys.DeviceIsOut] =
            "The device is pulled out ({0}), and its drive is gone from Windows. Type healthy to plug it back in.",
        [SessionMessageKeys.FaultWaitsForBytes] =
            "{0} starts after {1} more bytes are written to the device.",
        [SessionMessageKeys.FaultWaitsForSeconds] =
            "{0} starts in {1} seconds.",
        [SessionMessageKeys.FaultTakenBackFirst] =
            "{0} was switched off first, because nothing can be written to the device while it is on.",
        [SessionMessageKeys.FaultNotSwitchedOn] =
            "{0} could not be switched on.",
        [SessionMessageKeys.NothingActs] =
            "The fault that was on before is off now as well.",
        [SessionMessageKeys.FaultCalledOff] =
            "{0} will not start.",
        [SessionMessageKeys.NothingWaits] =
            "No fault is waiting to start, so there is nothing to cancel.",
        [SessionMessageKeys.DeviceHealthy] =
            "The device works properly again. Files that were damaged before stay damaged.",
        [SessionMessageKeys.DeviceBack] =
            "The device is plugged in again: drive {0}:. It works properly.",
        [SessionMessageKeys.DeviceBackWithoutLetter] =
            "The device is plugged in again, but Windows gave it no drive letter.",
        [SessionMessageKeys.FilesAllThere] =
            "Every file that programs wrote in this session is still on the device ({0} in all). Whether the data "
            + "in them is whole was not checked.",
        [SessionMessageKeys.FilesGone] =
            "Files lost: {0} of the {1} that programs wrote in this session are not on the device any more: {2}",
        [SessionMessageKeys.FilesNotChecked] =
            "It could not be checked whether any files were lost. Look at the drive yourself.",
        [SessionMessageKeys.NotWatched] =
            "This session cannot show which programs use the device and which errors they get. Faults work as "
            + "usual. {0}",
        [SessionMessageKeys.WatchedInPart] =
            "Some of what programs did was missed, because too much happened at once. The numbers below may be too "
            + "small.",
        [SessionMessageKeys.NobodyUsedIt] =
            "No program has written to the device or read from it yet.",
        [SessionMessageKeys.ProgramsHeading] =
            "Programs that used the device since it was ready:",
        [SessionMessageKeys.ProgramLine] =
            "  {0}: wrote {1} bytes, read {2} bytes, errors: {3}",
        [SessionMessageKeys.SomeProgram] =
            "An unknown program",
        [SessionMessageKeys.RootFolder] =
            "the root folder of the device",
        [SessionMessageKeys.TroublesHeading] =
            "What went wrong for them:",
        [SessionMessageKeys.TroubleLine] =
            "  {0}",
        [SessionMessageKeys.NotAllListed] =
            "Not listed, because there were too many: {0}.",
        [SessionMessageKeys.LostHeading] =
            "Files that were gone when the device was plugged in again: {0}",
        [SessionMessageKeys.CouldNotOpen] =
            "{0} could not open or create {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotRead] =
            "{0} could not read {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotWrite] =
            "{0} could not write to {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotFlush] =
            "{0} could not finish saving {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotChange] =
            "{0} could not change {1}: {2} (error {3}).",
        [SessionMessageKeys.LostBehindItsBack] =
            "{0} was told that {1} is saved, but Windows could not store it on the device afterwards: {2} (error "
            + "{3}). {0} got no error.",
        [SessionMessageKeys.DeviceError(DeviceErrors.Refused)] = "the device reported an error",
        [SessionMessageKeys.DeviceError(DeviceErrors.Full)] = "the device is full",
        [SessionMessageKeys.DeviceError(DeviceErrors.WriteProtected)] = "the device is write-protected",
        [SessionMessageKeys.DeviceError(DeviceErrors.Gone)] = "the device is gone",
        [SessionMessageKeys.DeviceError(DeviceErrors.NoLongerThere)] = "the device is gone",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotConnected)] = "the device is not connected",
        [SessionMessageKeys.DeviceError(DeviceErrors.FileNoLongerValid)] = "the device went away while the file was open",
        [SessionMessageKeys.DeviceError(DeviceErrors.Changed)] = "the device was changed while the file was open",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotReady)] = "the device is not ready",
        [SessionMessageKeys.AlreadyHealthy] =
            "The device already works properly. No fault is on and none is waiting to start.",
        [SessionMessageKeys.RequestFailed] =
            "This could not be done.",
        [SessionMessageKeys.StatusActing] =
            "On now: {0}.",
        [SessionMessageKeys.StatusOut] =
            "The device is pulled out. Type healthy to plug it back in.",
        [SessionMessageKeys.StatusHealthy] =
            "No fault is on, so the device works properly.",
        [SessionMessageKeys.StatusWaitsForBytes] =
            "Waiting to start: {0}, after {1} more bytes are written.",
        [SessionMessageKeys.StatusWaitsForSeconds] =
            "Waiting to start: {0}, in {1} seconds.",
        [SessionMessageKeys.StatusTraffic] =
            "Since the device was ready, {0} bytes were written to it and {1} bytes were read from it, by Windows "
            + "and by programs together.",
        [SessionMessageKeys.StatusEffects] =
            "What the faults did in that time: {0} operations refused, {1} operations delayed, {2} bytes changed, "
            + "{3} bytes accepted but not stored.",
        [SessionMessageKeys.Saved] =
            "Saved as a scenario: {1}. Faults in it: {0}.",
        [SessionMessageKeys.SavedWithoutFaults] =
            "Saved as a scenario: {0}. It holds the device and no fault, because none has started yet.",
        [SessionMessageKeys.SavedWithoutTheRepair] =
            "The repair is not in the file. In a run the last fault stays on until the program under test ends.",
        [SessionMessageKeys.SavedWithoutEarlier] =
            "Earlier faults left out of the file: {0}. The device was repaired after them, and a scenario cannot "
            + "repair a device halfway through.",
        [SessionMessageKeys.NotSaved] =
            "The scenario was not saved as {0}. {1}",
        [SessionMessageKeys.NotSavedOnTheDevice] =
            "The scenario was not saved as {0}. The file would be on the virtual device and disappear with it. "
            + "Choose another drive.",
        [SessionMessageKeys.HelpFaults] =
            "Type a fault to switch it on. A setting in square brackets can be left out:",
        [SessionMessageKeys.HelpMoments] =
            "A fault starts at once. Add one of these to start it later:\n  seconds=1..{0}\n  bytesWritten=1..{1}",
        [SessionMessageKeys.HelpRequests] =
            "You can also type:\n  healthy      make the device work properly again, and plug it back in if it is "
            + "pulled out\n  cancel       cancel the fault that is waiting to start\n  status       show what is on, "
            + "what is waiting, and how much was written and read\n  programs     show which programs used the "
            + "device and which errors they got\n  save <file>  save the device and the faults as "
            + "a scenario for vpl run\n  release      take the device away and end",
        [SessionMessageKeys.StillWaiting] =
            "{0} never started, because the session ended first.",
        [SessionMessageKeys.DeviceReleased] =
            "The device is released and gone from Windows.",
        [SessionRefusalKeys.UnknownWord] =
            "'{0}' is neither a fault nor a command. Type help to see what you can type.",
        [SessionRefusalKeys.NeedsAFileSystem] =
            "{0} needs a device with a file system, and this one has none.",
        [SessionRefusalKeys.SettingUnknown] =
            "{0} has no setting called '{1}'. Its settings are: {2}.",
        [SessionRefusalKeys.SettingOutOfRange] =
            "{0} has to be a whole number from {1} to {2}.",
        [SessionRefusalKeys.AmountOutOfRange] =
            "{0} has to be from {1} to {2} bytes. Write a whole number, with KB, MB or GB right after it if you "
            + "like, for example 5MB.",
        [SessionRefusalKeys.SettingTwice] =
            "{0} is given twice. Give it once.",
        [SessionRefusalKeys.SettingMissing] =
            "{0} needs {1}. Type for example: {0} {1}=500",
        [SessionRefusalKeys.TwoMoments] =
            "Give {0} or {1}, not both. A fault can wait for one of them only.",
        [SessionRefusalKeys.SettingWithoutValue] =
            "'{0}' is not a setting. Write a setting as a name and a value, for example seconds=10.",
        [SessionRefusalKeys.TakesNothing] =
            "{0} is typed alone, with nothing after it.",
        [SessionRefusalKeys.SaveNeedsAPath] =
            "Type the name of the file after save, for example: save my-scenario.yaml",
        [SessionRefusalKeys.LineTooLong] =
            "This line has more than {0} characters, so it was not read.",
        [AdapterMessageKeys.DeviceIsPulledOut] =
            "The device is pulled out. Type healthy to plug it back in first.",
        [AdapterMessageKeys.DeviceDidNotComeBack] =
            "The device was plugged back in, but Windows did not show its drive again. Type healthy to try once "
            + "more, or release to end.",
        [AdapterMessageKeys.LastChangeStillUnderWay] =
            "Windows is still busy with the previous change to the device. Wait a moment and try again.",
        [AdapterMessageKeys.MediumStayedProtected] =
            "Windows still treats the device as read-only, although the fault is off. Release the device and "
            + "create a new one.",
        [Messages.TimelineLeftToThePerson] =
            "This command uses only the device described in the file. The faults in the file do not start on "
            + "their own here, you switch them on yourself.",
    };
}
