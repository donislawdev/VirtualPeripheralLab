namespace Vpl.Application.Sessions;

/// <summary>What a manual session says, as keys both surfaces word for themselves.</summary>
/// <remarks>
/// In the past tense where something happened and in the present where something is so. A person reads these
/// lines while another program works on the device, so each says what is true now and nothing about how.
/// </remarks>
public static class SessionMessageKeys
{
    /// <summary>The device is there and nothing is wrong with it. Argument: its drive letter.</summary>
    public const string DeviceReady = "session.ready";

    /// <summary>The same, for a device no program can find by a drive letter.</summary>
    public const string DeviceReadyWithoutLetter = "session.readyWithoutLetter";

    /// <summary>Nothing more can be asked for, so the session ends.</summary>
    public const string InputEnded = "session.inputEnded";

    /// <summary>A fault acts from now on. Argument: the fault with its settings.</summary>
    public const string FaultActs = "session.faultActs";

    /// <summary>A fault that waited for its bytes acts. Arguments: the fault, how much had been written since the device was made ready.</summary>
    public const string FaultActsSinceBytes = "session.faultActsSinceBytes";

    /// <summary>Which file silent-corruption can be seen in, if any. Without it a person reads a file back, finds it whole, and thinks the fault is broken.</summary>
    public const string CorruptionIsAtTheEnd = "session.corruptionIsAtTheEnd";

    /// <summary>The device was pulled out, by the fault whose name is the argument.</summary>
    public const string DeviceIsOut = "session.deviceIsOut";

    /// <summary>A fault waits. Arguments: the fault, how many more bytes have to be written.</summary>
    public const string FaultWaitsForBytes = "session.faultWaitsForBytes";

    /// <summary>A fault waits. Arguments: the fault, how many seconds.</summary>
    public const string FaultWaitsForSeconds = "session.faultWaitsForSeconds";

    /// <summary>The fault before, a protected or a full medium, was taken back so that the new one can wait for its bytes. Argument: the fault before.</summary>
    public const string FaultTakenBackFirst = "session.faultTakenBackFirst";

    /// <summary>A fault could not be switched on, and the reason is the next sentence. Argument: the fault.</summary>
    public const string FaultNotSwitchedOn = "session.faultNotSwitchedOn";

    /// <summary>After a fault that could not be switched on, the one before it does not act either.</summary>
    public const string NothingActs = "session.nothingActs";

    /// <summary>The fault that waited will not start. Argument: the fault.</summary>
    public const string FaultCalledOff = "session.faultCalledOff";

    /// <summary>There was no fault to call off.</summary>
    public const string NothingWaits = "session.nothingWaits";

    /// <summary>The device works properly again.</summary>
    public const string DeviceHealthy = "session.deviceHealthy";

    /// <summary>The device is plugged in again. Argument: its drive letter.</summary>
    public const string DeviceBack = "session.deviceBack";

    /// <summary>The same, for a device that came back without a drive letter.</summary>
    public const string DeviceBackWithoutLetter = "session.deviceBackWithoutLetter";

    /// <summary>Every file programs wrote is still on the device after it was plugged in again. Argument: how many.</summary>
    public const string FilesAllThere = "session.filesAllThere";

    /// <summary>Some are gone. Arguments: how many are gone, how many there should be, the first of the gone ones.</summary>
    public const string FilesGone = "session.filesGone";

    /// <summary>Nobody could tell which files should be on the device, or look for them.</summary>
    public const string FilesNotChecked = "session.filesNotChecked";

    /// <summary>Which programs use the device cannot be said. Argument: what Windows said, or nothing.</summary>
    public const string NotWatched = "session.notWatched";

    /// <summary>Some of what programs did was not heard.</summary>
    public const string WatchedInPart = "session.watchedInPart";

    /// <summary>No program has written to the device or read from it.</summary>
    public const string NobodyUsedIt = "session.nobodyUsedIt";

    /// <summary>Heading over the programs.</summary>
    public const string ProgramsHeading = "session.programsHeading";

    /// <summary>One program. Arguments: its name, bytes written, bytes read, how many times it was refused.</summary>
    public const string ProgramLine = "session.programLine";

    /// <summary>In the place of the name of a program that ended before anybody could ask for it.</summary>
    public const string SomeProgram = "session.someProgram";

    /// <summary>The folder every file of the device is in, which has no name of its own.</summary>
    public const string RootFolder = "session.rootFolder";

    /// <summary>Heading over the errors.</summary>
    public const string TroublesHeading = "session.troublesHeading";

    /// <summary>One error in the list. Argument: the sentence about it.</summary>
    public const string TroubleLine = "session.troubleLine";

    /// <summary>The lists were too long. Argument: how many are missing from them.</summary>
    public const string NotAllListed = "session.notAllListed";

    /// <summary>Argument: the files that were gone when the device was plugged in again.</summary>
    public const string LostHeading = "session.lostHeading";

    /// <summary>The device refused a program. Arguments of this one and the five below: the program, the file, what the error means, its number.</summary>
    public const string CouldNotOpen = "session.couldNotOpen";

    /// <summary>The device refused to give back what is in a file.</summary>
    public const string CouldNotRead = "session.couldNotRead";

    /// <summary>The device refused what a program wrote.</summary>
    public const string CouldNotWrite = "session.couldNotWrite";

    /// <summary>A program asked for everything to be stored for good and was refused.</summary>
    public const string CouldNotFlush = "session.couldNotFlush";

    /// <summary>A program could not rename, resize or otherwise change a file.</summary>
    public const string CouldNotChange = "session.couldNotChange";

    /// <summary>Windows told the program that its data was written, and could not store it afterwards.</summary>
    public const string LostBehindItsBack = "session.lostBehindItsBack";

    /// <summary>There was nothing to repair.</summary>
    public const string AlreadyHealthy = "session.alreadyHealthy";

    /// <summary>What was asked could not be done, and the reason is the next sentence.</summary>
    public const string RequestFailed = "session.requestFailed";

    /// <summary>Argument: the fault that acts.</summary>
    public const string StatusActing = "session.statusActing";

    /// <summary>The device is pulled out.</summary>
    public const string StatusOut = "session.statusOut";

    /// <summary>Nothing is wrong with the device.</summary>
    public const string StatusHealthy = "session.statusHealthy";

    /// <summary>Arguments: the fault that waits, how many bytes are left.</summary>
    public const string StatusWaitsForBytes = "session.statusWaitsForBytes";

    /// <summary>Arguments: the fault that waits, how many seconds are left.</summary>
    public const string StatusWaitsForSeconds = "session.statusWaitsForSeconds";

    /// <summary>Arguments: bytes written and bytes read since the device was made ready.</summary>
    public const string StatusTraffic = "session.statusTraffic";

    /// <summary>Arguments: refused operations, delayed operations, altered bytes, bytes held back.</summary>
    public const string StatusEffects = "session.statusEffects";

    /// <summary>Arguments: how many faults the scenario holds, the file.</summary>
    public const string Saved = "session.saved";

    /// <summary>The scenario holds the device alone. Argument: the file.</summary>
    public const string SavedWithoutFaults = "session.savedWithoutFaults";

    /// <summary>A scenario leaves its last fault on, whatever a person did afterwards.</summary>
    public const string SavedWithoutTheRepair = "session.savedWithoutTheRepair";

    /// <summary>Argument: how many faults came before the last repair and are not in the file.</summary>
    public const string SavedWithoutEarlier = "session.savedWithoutEarlier";

    /// <summary>Arguments: the file, what the system said.</summary>
    public const string NotSaved = "session.notSaved";

    /// <summary>The file would be on the device itself and go away with it. Argument: the file.</summary>
    public const string NotSavedOnTheDevice = "session.notSavedOnTheDevice";

    /// <summary>Heading over the faults with their settings.</summary>
    public const string HelpFaults = "session.helpFaults";

    /// <summary>When a fault starts. Arguments: the longest wait in seconds, the longest in bytes.</summary>
    public const string HelpMoments = "session.helpMoments";

    /// <summary>Everything that can be asked for beside faults.</summary>
    public const string HelpRequests = "session.helpRequests";

    /// <summary>The session ended before the fault that waited could act. Argument: the fault.</summary>
    public const string StillWaiting = "session.stillWaiting";

    /// <summary>The device is gone and the session is over.</summary>
    public const string DeviceReleased = "session.deviceReleased";

    /// <summary>What an error of a device means, in a few words. One for each number of <see cref="Vpl.Core.Observation.DeviceErrors.All"/>.</summary>
    /// <param name="code">The number Windows gives the error.</param>
    public static string DeviceError(int code) => "deviceError." + SessionText.Of(code);
}
